using AgLibrary.Logging;
using AgOpenGPS.AutoPlan;
using AgOpenGPS.Forms.Field;
using AgOpenGPS.IO;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;

namespace AgOpenGPS
{
    /// <summary>
    /// The plan drives every pass in one direction. When the tractor stands at the other end of the pass it should begin with,
    /// the AutoRouter plans the same passes in the same order again, this pass and the ones after it driven the other way round,
    /// with new turns.
    /// </summary>
    public partial class FormGPS
    {
        private AutoRouterWorker turnWorker;
        private System.Windows.Forms.Timer turnTimeout;

        private double DistanceToTractor(CRecPathPt p) =>
            glm.Distance(p.easting, p.northing, pivotAxlePos.easting, pivotAxlePos.northing);

        /// <summary>Is the end of this pass nearer than its start, or the tractor on the pass and facing against it?</summary>
        private bool IsAtOtherEnd(int from, int to)
        {
            var list = recPath.recList;
            int near = from;
            for (int k = from; k <= to; k++) if (DistanceToTractor(list[k]) < DistanceToTractor(list[near])) near = k;
            double along = Math.Cos(list[near].heading - pivotAxlePos.heading);
            // beside the pass
            if (near > from && near < to && DistanceToTractor(list[near]) < 2 * Math.Max(3, tool.width) && Math.Abs(along) > 0.7) return along < 0;
            return DistanceToTractor(list[to]) + 5 < DistanceToTractor(list[from]);
        }

        /// <summary>Play at the beginning of a plan, with the tractor at the other end of the first pass.</summary>
        private bool TurnPlanAtStart()
        {
            if (turnWorker != null) return true;
            if (isPassChosen) return false;
            if (recPath.resumeState == 2)
            {
                // "nearest point" with the tractor standing on a pass: the plan goes on from this pass
                if (!FindPassUnderTractor(out int i, out _, out bool isAgainst)) return false;
                RunLabel here = recPathLabels[i];
                return (isAgainst || IsWorkLeftBefore(i)) && !IsRestOfPathWorked(0) && TurnPlan(here.Text, here.StartIndex, here.EndIndex, isAgainst);
            }
            return recPath.resumeState == 0 && WaitForNearerStart();
        }

        // only a plan, no recorded drive: a plan has whole speeds
        private bool IsPathPlanned() => recPath.recList.TrueForAll(p => Math.Abs(p.speed - Math.Round(p.speed)) < 1e-6);

        private bool IsPassWorked(RunLabel l, List<List<vec3>> patches) =>
            WorkedPath.IsRestWorked(recPath.recList.GetRange(l.StartIndex, l.EndIndex - l.StartIndex + 1), 0, patches);

        private List<List<vec3>> WorkedPatches()
        {
            var patches = new List<List<vec3>>();
            foreach (CPatches section in triStrip) patches.AddRange(section.patchList);
            return patches;
        }

        /// <summary>Is there a pass before this one (index in recPathLabels) in the plan that is not worked yet?</summary>
        private bool IsWorkLeftBefore(int index)
        {
            if (!IsPathPlanned()) return false;
            List<List<vec3>> patches = WorkedPatches();
            for (int i = 0; i < index; i++)
                if (!recPathLabels[i].IsHeadland && recPathLabels[i].EndIndex > recPathLabels[i].StartIndex && !IsPassWorked(recPathLabels[i], patches)) return true;
            return false;
        }

        /// <summary>The pass of the plan the tractor stands on, straight along it.</summary>
        private bool FindPassUnderTractor(out int index, out int point, out bool isAgainst)
        {
            index = point = -1;
            isAgainst = false;
            if (!UpdateRecPathLabels() || !IsPathPlanned()) return false;
            double best = Math.Max(1, tool.width * 0.5);
            for (int i = 0; i < recPathLabels.Count; i++)
            {
                RunLabel l = recPathLabels[i];
                for (int k = l.StartIndex; k <= l.EndIndex && !l.IsHeadland; k++)
                {
                    CRecPathPt p = recPath.recList[k];
                    double d = DistanceToTractor(p), along = Math.Cos(p.heading - pivotAxlePos.heading);
                    if (d >= best || Math.Abs(along) < 0.85) continue;
                    best = d;
                    index = i;
                    point = k;
                    isAgainst = along < 0;
                }
            }
            return index >= 0;
        }

        /// <summary>Is the tractor nearer to the other end of the first pass than to its beginning?</summary>
        private bool IsFirstPassTurned(out RunLabel first)
        {
            first = default;
            if (!UpdateRecPathLabels() || !IsPathPlanned()) return false;
            if (!WorkedPath.FirstPass(recPath.recList, AutoPlanHeadlandSpeed, out int from, out int to)) return false;
            first = recPathLabels.Find(l => !l.IsHeadland && l.EndIndex >= from);
            first.StartIndex = from;
            first.EndIndex = to;
            return DistanceToTractor(recPath.recList[to]) + 2 < DistanceToTractor(recPath.recList[from]);
        }

        /// <summary>
        /// Asks for the plan that starts with this pass (isTurned: driven the other way round), with the passes that are not worked
        /// yet after it and the worked ones last, and drives it. When there is none (another boundary or
        /// other options since then) the pass is driven as it is. False when it is not possible to ask.
        /// </summary>
        private bool TurnPlan(string number, int from, int to, bool isTurned)
        {
            if (bnd.bndList.Count != 1 || backgroundPlansFailed) return false;
            if (recPath.isDrivingRecordedPath) recPath.StopDrivingRecordedPath();
            StopBackgroundPlans();

            List<CRecPathPt> old = recPath.recList.GetRange(0, recPath.recList.Count);
            CRecPathPt middle = old[(from + to) / 2];
            double heading = middle.heading + (isTurned ? Math.PI : 0);
            List<List<vec3>> patches = WorkedPatches();
            var done = recPathLabels.FindAll(l => !l.IsHeadland && l.EndIndex > l.StartIndex && l.StartIndex != from && IsPassWorked(l, patches))
                .ConvertAll(l => new { e = old[(l.StartIndex + l.EndIndex) / 2].easting, n = old[(l.StartIndex + l.EndIndex) / 2].northing });
            string field = currentFieldDirectory;
            Func<bool> isSame = () => isJobStarted && currentFieldDirectory == field && !recPath.isDrivingRecordedPath && !recPath.isRecordOn
                && recPath.recList.Count == old.Count && recPath.recList[0] == old[0];
            Action<string> failed = error =>
            {
                Log.EventWriter("The plan was not turned round: " + error);
                if (!isSame()) return;
                TimedMessageBox(5000, T("The plan could not be turned round", "Plan se ne može okrenuti"),
                    T("It is driven from its start. Make the plan in the AutoRouter again.", "Vozi se s njegovog početka. Ponovno izračunaj plan u AutoRouteru."));
                DriveToPass(number, from, to);
            };
            var worker = new AutoRouterWorker(JsonConvert.SerializeObject(new
            {
                type = "turn",
                values = AutoRouterValues(),
                boundary = FenceText(bnd.bndList[0].fenceLine),
                from = new { e = middle.easting, n = middle.northing, h = heading, done }
            }));
            worker.Turned += (text, error) =>
            {
                if (turnWorker != worker) return;
                // not from within the event of the page that is closed here
                BeginInvoke(new Action(() =>
                {
                    if (turnWorker != worker) return;
                    StopTurningPlan();
                    if (isSame() && !TakeTurnedPlan(old, text, error, middle, heading)) failed(error ?? "other passes");
                }));
            };
            worker.Failed += ex =>
            {
                if (turnWorker != worker) return;
                StopTurningPlan();
                failed(ex.ToString());
            };
            turnWorker = worker;
            turnTimeout = new System.Windows.Forms.Timer { Interval = 60000 };
            turnTimeout.Tick += (s, e) =>
            {
                StopTurningPlan();
                failed("too long");
            };
            turnTimeout.Start();
            TimedMessageBox(2500, T("The plan is made again", "Ponovno računam plan"), T("It starts with pass ", "Kreće od trake ") + number + T(", worked passes are left out.", ", obrađene trake preskače."));
            worker.Start();
            return true;
        }

        private void StopTurningPlan()
        {
            turnTimeout?.Dispose();
            turnTimeout = null;
            turnWorker?.Dispose();
            turnWorker = null;
        }

        /// <summary>The turned plan replaces the old one only when it has the same passes.</summary>
        private bool TakeTurnedPlan(List<CRecPathPt> old, string text, string error, CRecPathPt middle, double heading)
        {
            if (!string.IsNullOrEmpty(error) || string.IsNullOrEmpty(text)) return false;
            List<CRecPathPt> path;
            using (var reader = new StringReader(text)) path = RecPathFiles.Read(reader);
            if (path.Count < 5 || !WorkedPath.IsSameWork(old, path, Math.Max(0.5, tool.width * 0.2))) return false;

            recPath.recList.Clear();
            recPath.recList.AddRange(path);
            recPath.currentPositonIndex = 0;
            if (!UpdateRecPathLabels()) return false;
            foreach (RunLabel l in recPathLabels)
            {
                for (int k = l.StartIndex; k <= l.EndIndex && !l.IsHeadland; k++)
                {
                    if (glm.Distance(path[k].easting, path[k].northing, middle.easting, middle.northing) > 1.5 || Math.Cos(path[k].heading - heading) < 0.9) continue;
                    FileSaveRecPath("RecPath.txt");
                    Log.EventWriter("Plan turned round, it starts with pass " + l.Text);
                    DriveToPass(l.Text, l.StartIndex, l.EndIndex);
                    return true;
                }
            }

            recPath.recList.Clear();
            recPath.recList.AddRange(old);
            UpdateRecPathLabels();
            return false;
        }
    }
}
