using AgLibrary.Logging;
using AgOpenGPS.Core.Models;
using AgOpenGPS.Forms.Field;
using AgOpenGPS.IO;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AgOpenGPS
{
    /// <summary>
    /// While the program has nothing to steer, the AutoRouter plans the saved fields near the vehicle in the
    /// background. The plans stay in the storage of the AutoRouter page, which shows them at once when it is
    /// opened for such a field; the files of the fields are only read.
    /// </summary>
    public partial class FormGPS
    {
        private const double BackgroundPlanKm = 5.0;
        private const int BackgroundPlanFields = 20;

        private class NearField
        {
            public string Id;       // the same field with the same boundary and implement is planned only once
            public string Name;
            public string Boundary;
        }

        private Timer backgroundPlanTimer;
        private readonly HashSet<string> backgroundPlanned = new HashSet<string>();
        private AutoRouterWorker backgroundWorker;
        private DateTime backgroundNextLook = DateTime.MinValue;
        private bool isAutoRouterOpen, backgroundLooking, backgroundPlansFailed, backgroundJobWas, isOpenFieldLooked;
        private int backgroundIdleSeconds;

        private void AddBackgroundPlans()
        {
            backgroundPlanTimer = new Timer { Interval = 1000 };
            backgroundPlanTimer.Tick += (s, e) => BackgroundPlanTick();
            backgroundPlanTimer.Start();
            FormClosed += (s, e) =>
            {
                backgroundPlanTimer.Dispose();
                StopBackgroundPlans();
                StopTurningPlan();
                StopOtherStart();
            };
        }

        private void AddBackgroundPlanMenu(int index)
        {
            var item = new ToolStripMenuItem
            {
                Text = T("Plan nearby fields in the background", "Računaj polja u blizini u pozadini"),
                Font = menustripLanguage.Font,
                Size = menustripLanguage.Size,
                CheckOnClick = true,
                Checked = Properties.Settings.Default.setAutoRouter_background
            };
            item.Click += (s, e) =>
            {
                Properties.Settings.Default.setAutoRouter_background = item.Checked;
                Properties.Settings.Default.Save();
            };
            fileToolStripMenuItem.DropDownItems.Insert(index, item);
        }

        private bool HasTimeForPlans =>
            Properties.Settings.Default.setAutoRouter_background && !backgroundPlansFailed && !isShuttingDown && !isAutoRouterOpen && turnWorker == null && otherWorker == null
            && !isBtnAutoSteerOn && !recPath.isDrivingRecordedPath && !recPath.isRecordOn;

        private void BackgroundPlanTick()
        {
            TakeMachinePlanWhenChanged();
            MakeOtherStartWhenMissing();
            if (!HasTimeForPlans)
            {
                backgroundIdleSeconds = 0;
                StopBackgroundPlans();
                return;
            }
            if (backgroundJobWas != isJobStarted)
            {
                backgroundJobWas = isJobStarted;
                StopBackgroundPlans();   // the open field goes first
                backgroundNextLook = DateTime.MinValue;
                isOpenFieldLooked = false;
                backgroundIdleSeconds = 0;
            }
            // a field just opened is planned at once, the others when nothing is done for a while
            int wait = isJobStarted && !isOpenFieldLooked ? 2 : 15;
            if (++backgroundIdleSeconds < wait || backgroundWorker != null || backgroundLooking || DateTime.UtcNow < backgroundNextLook) return;
            LookForFieldsToPlan();
        }

        private void StopBackgroundPlans()
        {
            if (backgroundWorker == null) return;
            backgroundWorker.Dispose();
            backgroundWorker = null;
            // the rest goes on when there is time again
            backgroundNextLook = DateTime.MinValue;
        }

        /// <summary>The options of the page may have changed: every field is asked for again (a stored plan costs no time).</summary>
        private void RestartBackgroundPlans()
        {
            backgroundPlanned.Clear();
            otherStartOf = null;
            backgroundIdleSeconds = 0;
            backgroundNextLook = DateTime.MinValue;
        }

        private async void LookForFieldsToPlan()
        {
            backgroundLooking = true;
            isOpenFieldLooked = isJobStarted;
            try
            {
                backgroundNextLook = DateTime.UtcNow.AddMinutes(5);
                string root = RegistrySettings.fieldsDirectory;
                string open = isJobStarted ? currentFieldDirectory : null;
                Wgs84 here = AppModel.CurrentLatLon;
                object values = AutoRouterValues();
                string machine = JsonConvert.SerializeObject(values);
                string wanted = machinePlanWanted;

                List<NearField> fields = await Task.Run(() => NearFields(root, here, open, machine));
                fields.RemoveAll(f => backgroundPlanned.Contains(f.Id));
                if (fields.Count == 0 || !HasTimeForPlans || IsDisposed) return;

                var worker = new AutoRouterWorker(JsonConvert.SerializeObject(new
                {
                    type = "fields",
                    values,
                    fields = fields.Select(f => new { id = f.Id, boundary = f.Boundary, give = wanted != null && f.Name == open })
                }));
                worker.Planned += (id, state, ms) =>
                {
                    backgroundPlanned.Add(id);
                    string name = fields.Find(f => f.Id == id)?.Name;
                    if (state != "stored") Log.EventWriter("AutoRouter in the background: " + name + ", " + state + ", " + ms + " ms");
                };
                worker.PlanReady += (rec, tracks, headland) => { if (backgroundWorker == worker) MachinePlanReady(wanted, rec, tracks, headland); };
                worker.Finished += () => { if (backgroundWorker == worker) CloseFinishedWorker(); };
                worker.Failed += ex =>
                {
                    // e.g. no WebView2 on this computer: not tried again until the next start
                    Log.EventWriter("AutoRouter in the background: " + ex);
                    backgroundPlansFailed = true;
                };
                backgroundWorker = worker;
                worker.Start();
            }
            catch (Exception ex)
            {
                Log.EventWriter("AutoRouter in the background: " + ex);
            }
            finally
            {
                backgroundLooking = false;
            }
        }

        private void CloseFinishedWorker()
        {
            DateTime next = backgroundNextLook;
            StopBackgroundPlans();
            backgroundNextLook = next;
        }

        // Runs on a background thread. The open field first, then the nearest ones
        private static List<NearField> NearFields(string root, Wgs84 here, string open, string machine)
        {
            var near = new List<Tuple<double, SavedFieldOutline>>();
            foreach (SavedFieldOutline f in ReadSavedFields(root, open))
            {
                if (f.RingsWgs.Count != 1) continue;   // the AutoRouter does not plan around inner boundaries
                double km = f.Name == open ? -1 : f.RingsWgs[0].Min(p => p.DistanceInKiloMeters(here));
                if (km <= BackgroundPlanKm) near.Add(Tuple.Create(km, f));
            }

            var list = new List<NearField>();
            foreach (SavedFieldOutline f in near.OrderBy(n => n.Item1).Take(BackgroundPlanFields).Select(n => n.Item2))
            {
                try
                {
                    List<CBoundaryList> bnds = BoundaryFiles.Load(Path.GetDirectoryName(f.FieldFile));
                    if (bnds.Count != 1) continue;
                    string boundary = FenceText(bnds[0].fenceLine);
                    list.Add(new NearField { Name = f.Name, Boundary = boundary, Id = f.Name + "|" + boundary.Length + "|" + boundary.GetHashCode() + "|" + machine });
                }
                catch (IOException)
                {
                    // just being written: next time
                }
            }
            return list;
        }
    }
}
