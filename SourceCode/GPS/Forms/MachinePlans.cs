using AgLibrary.Logging;
using AgOpenGPS.Forms.Field;
using AgOpenGPS.IO;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace AgOpenGPS
{
    /// <summary>
    /// The plans of the AutoRouter are kept in the field, one for every machine (tractor and implement). A field that is opened, or
    /// another machine that is chosen, takes the plan of that machine and nothing is calculated. When there is none yet, it
    /// is worked out once in the background and saved.
    /// </summary>
    public partial class FormGPS
    {
        private string machinePlanLooked;       // field and machine that were looked at last
        private string machinePlanWanted;       // the plan the background has to work out, null for none

        /// <summary>The plan the open field needs with the machine in use, still without content.</summary>
        private MachinePlan PlanOfThisMachine()
        {
            return new MachinePlan
            {
                Machine = RegistrySettings.vehicleProfileName + " - " + RegistrySettings.toolProfileName,
                Values = JsonConvert.SerializeObject(AutoRouterValues()),
                Fence = MachinePlanFiles.FenceKey(FenceText(bnd.bndList[0].fenceLine))
            };
        }

        /// <summary>Once a second: another field or another machine takes its plan.</summary>
        private void TakeMachinePlanWhenChanged()
        {
            if (!isJobStarted)
            {
                machinePlanLooked = machinePlanWanted = null;
                return;
            }
            if (bnd.bndList.Count != 1 || bnd.bndList[0].fenceLine.Count < 3 || isAutoRouterOpen || otherWorker != null || turnWorker != null
                || isBtnAutoSteerOn || recPath.isDrivingRecordedPath || recPath.isRecordOn || isShuttingDown) return;

            string key = currentFieldDirectory + "|" + bnd.bndList[0].fenceLine.Count + "|" + bnd.bndList[0].area.ToString("F1", CultureInfo.InvariantCulture)
                + "|" + RegistrySettings.vehicleProfileName + "|" + RegistrySettings.toolProfileName + "|" + JsonConvert.SerializeObject(AutoRouterValues());
            if (key == machinePlanLooked) return;
            bool isOtherMachine = machinePlanLooked != null && machinePlanLooked.StartsWith(currentFieldDirectory + "|", StringComparison.Ordinal);
            machinePlanLooked = key;
            machinePlanWanted = null;
            try { TakeMachinePlan(isOtherMachine); }
            catch (Exception ex) { Log.EventWriter("Plan of the machine: " + ex); }
        }

        private void TakeMachinePlan(bool isOtherMachine)
        {
            string dir = GetFieldDir();
            string active = MachinePlanFiles.LoadActive(dir);
            bool hasPath = recPath.recList.Count >= 5;
            // never a plan of a machine here: a path recorded by hand and a headland drawn by hand stay
            if (active == null && (hasPath ? !IsPathPlanned() : bnd.bndList[0].hdLine.Count > 0)) return;
            MachinePlan now = PlanOfThisMachine();
            if (now.Id == active) return;

            MachinePlan plan = MachinePlanFiles.Load(dir, now.Machine, now.Values, now.Fence);
            if (plan == null)
            {
                machinePlanWanted = now.Id;
                StopBackgroundPlans();
                RestartBackgroundPlans();
                isOpenFieldLooked = false;   // the open field is planned at once
                if (active == null) return;
                TimedMessageBox(4000, T("No plan for this machine yet", "Za ovaj stroj još nema plana"),
                    Properties.Settings.Default.setAutoRouter_background && !backgroundPlansFailed
                        ? T("It is worked out once and saved in the field.", "Računa se jednom i sprema uz polje.")
                        : T("Open the AutoRouter to make it.", "Otvori AutoRouter da ga izračunaš."));
                return;
            }

            if (active == null && hasPath && !isOtherMachine)
            {
                // a plan saved before the machines had their own: the same work belongs to this machine, begun work is finished
                if (WorkedPath.IsSameWork(recPath.recList, ReadPathText(plan.RecPath), SameWorkTolerance))
                {
                    MachinePlanFiles.SaveActive(dir, plan.Id);
                    return;
                }
                if (WorkedPatches().Count > 0) return;
            }

            KeepPathOf(dir, active);
            if (!ApplyAutoRouterPlan(plan.RecPath, plan.Tracks, plan.Headland, true)) return;
            if (!string.IsNullOrEmpty(plan.OtherStart)) FileIoUtils.SaveSafely(Path.Combine(dir, RecPathFiles.OtherStart), w => w.Write(plan.OtherStart));
            MachinePlanFiles.SaveActive(dir, plan.Id);
            Log.EventWriter("Plan of the machine taken: " + plan.Machine + ", " + plan.Values);
            TimedMessageBox(2500, "AutoRouter", T("Plan for ", "Preuzet je plan za ") + RegistrySettings.toolProfileName);
        }

        private static List<CRecPathPt> ReadPathText(string text)
        {
            using (var reader = new StringReader(text)) return RecPathFiles.Read(reader);
        }

        /// <summary>
        /// Before the recorded path gives way: with the second start it goes back to the plan of its machine. A path that is not
        /// that plan (recorded by hand) stays in the path picker under its own name.
        /// </summary>
        private void KeepPathOf(string dir, string active)
        {
            if (recPath.recList.Count < 5) return;
            MachinePlan old = MachinePlanFiles.LoadById(dir, active);
            if (old != null)
            {
                if (WorkedPath.IsSameWork(recPath.recList, ReadPathText(old.RecPath), SameWorkTolerance))
                {
                    string rec = Path.Combine(dir, "RecPath.txt"), other = Path.Combine(dir, RecPathFiles.OtherStart);
                    if (!File.Exists(rec)) return;
                    old.RecPath = File.ReadAllText(rec);
                    old.OtherStart = File.Exists(other) ? File.ReadAllText(other) : null;
                    MachinePlanFiles.Save(dir, old);
                    return;
                }
            }
            FileSaveRecPath("Path " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture) + ".rec");
        }

        /// <summary>A plan taken over in the window of the AutoRouter belongs to the machine in use.</summary>
        private void SaveMachinePlan(string recPathText, string tracksText, string headlandText)
        {
            try
            {
                MachinePlan plan = PlanOfThisMachine();
                plan.RecPath = recPathText;
                plan.Tracks = tracksText;
                plan.Headland = headlandText;
                MachinePlanFiles.Save(GetFieldDir(true), plan);
                MachinePlanFiles.SaveActive(GetFieldDir(), plan.Id);
                machinePlanWanted = null;
            }
            catch (Exception ex)
            {
                Log.EventWriter("Plan of the machine not saved: " + ex);
            }
        }

        /// <summary>The background has the plan that was missing: saved in the field and taken.</summary>
        private void MachinePlanReady(string wanted, string recPathText, string tracksText, string headlandText)
        {
            if (wanted == null || wanted != machinePlanWanted || !isJobStarted || bnd.bndList.Count != 1) return;
            MachinePlan plan = PlanOfThisMachine();
            if (plan.Id != wanted) return;   // another field or machine meanwhile
            machinePlanWanted = null;
            plan.RecPath = recPathText;
            plan.Tracks = tracksText;
            plan.Headland = headlandText;
            try
            {
                MachinePlanFiles.Save(GetFieldDir(true), plan);
                machinePlanLooked = null;   // taken at the next look
            }
            catch (Exception ex)
            {
                Log.EventWriter("Plan of the machine not saved: " + ex);
            }
        }
    }
}
