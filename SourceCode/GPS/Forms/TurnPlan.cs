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
            if (isPassChosen || recPath.resumeState != 0 || !IsFirstPassTurned(out RunLabel first)) return false;
            if (IsRestOfPathWorked(0)) return false;
            return TurnPlan(first.Text, first.StartIndex, first.EndIndex);
        }

        private bool IsFirstPassTurned(out RunLabel first)
        {
            first = default;
            // only a plan, no recorded drive: a plan has whole speeds
            if (!UpdateRecPathLabels() || !recPath.recList.TrueForAll(p => Math.Abs(p.speed - Math.Round(p.speed)) < 1e-6)) return false;
            first = recPathLabels.Find(l => !l.IsHeadland);
            return first.EndIndex > first.StartIndex && IsAtOtherEnd(first.StartIndex, first.EndIndex);
        }

        /// <summary>
        /// Asks for the plan with this pass driven the other way round and drives it. When there is none (another boundary or
        /// other options since then) the pass is driven as it is. False when it is not possible to ask.
        /// </summary>
        private bool TurnPlan(string number, int from, int to)
        {
            if (bnd.bndList.Count != 1 || backgroundPlansFailed) return false;
            if (recPath.isDrivingRecordedPath) recPath.StopDrivingRecordedPath();
            StopBackgroundPlans();

            List<CRecPathPt> old = recPath.recList.GetRange(0, recPath.recList.Count);
            CRecPathPt middle = old[(from + to) / 2];
            double heading = middle.heading + Math.PI;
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
                from = new { e = middle.easting, n = middle.northing, h = heading }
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
            TimedMessageBox(2500, T("The plan is turned round", "Okrećem plan"), T("The start is at this end of the field.", "Početak je na ovom kraju polja."));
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
