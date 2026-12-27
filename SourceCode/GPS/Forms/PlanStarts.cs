using AgLibrary.Logging;
using AgOpenGPS.Forms.Field;
using AgOpenGPS.IO;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;

namespace AgOpenGPS
{
    /// <summary>
    /// A plan is kept twice: begun at one end of its first pass and begun at the other one, with the same passes in the same
    /// order. The second one is worked out once in the background and saved in the field, so Play takes the one whose
    /// beginning is nearer to the tractor and nothing is calculated then.
    /// </summary>
    public partial class FormGPS
    {
        private AutoRouterWorker otherWorker;
        private System.Windows.Forms.Timer otherTimeout;
        private CRecPathPt otherStartOf;        // the first point of the path that was looked at last
        private bool isOtherStartMissing;       // there is none for that path (made with another implement, other options)
        private bool isPlayWaiting;

        private bool HasNoOtherStart => isOtherStartMissing && recPath.recList.Count > 0 && recPath.recList[0] == otherStartOf;

        private double SameWorkTolerance => Math.Max(0.5, tool.width * 0.2);

        /// <summary>Once a second: a new path gets its second version.</summary>
        private void MakeOtherStartWhenMissing()
        {
            var list = recPath.recList;
            if (!isJobStarted || list.Count < 5 || list[0] == otherStartOf || otherWorker != null || turnWorker != null || isAutoRouterOpen
                || isBtnAutoSteerOn || recPath.isDrivingRecordedPath || recPath.isRecordOn) return;
            LookForOtherStart();
        }

        /// <summary>Finds the second version in the field or starts to work it out.</summary>
        private void LookForOtherStart()
        {
            var list = recPath.recList;
            otherStartOf = list[0];
            isOtherStartMissing = false;
            if (!IsPathPlanned() || bnd.bndList.Count != 1 || backgroundPlansFailed || isShuttingDown
                || !WorkedPath.FirstPass(list, AutoPlanHeadlandSpeed, out int from, out int to))
            {
                isOtherStartMissing = true;
                return;
            }
            if (ReadOtherStart() == null) WorkOutOtherStart(list[(from + to) / 2]);
        }

        /// <summary>The saved second version, null when it does not belong to the present path.</summary>
        private List<CRecPathPt> ReadOtherStart()
        {
            try
            {
                List<CRecPathPt> other = RecPathFiles.Load(GetFieldDir(), RecPathFiles.OtherStart);
                return WorkedPath.IsOtherStart(recPath.recList, other, AutoPlanHeadlandSpeed, SameWorkTolerance) ? other : null;
            }
            catch (Exception ex)
            {
                Log.EventWriter("Other start of the plan: " + ex.Message);
                return null;
            }
        }

        private void WorkOutOtherStart(CRecPathPt middle)
        {
            StopBackgroundPlans();
            StopOtherStart();
            CRecPathPt of = recPath.recList[0];
            string field = currentFieldDirectory;
            Action<string, string> finished = (text, error) =>
            {
                bool isPlay = isPlayWaiting;
                StopOtherStart();
                otherStartOf = of;
                if (!isJobStarted || currentFieldDirectory != field || recPath.recList.Count < 5 || recPath.recList[0] != of) return;
                isOtherStartMissing = !SaveOtherStart(text);
                Log.EventWriter("Other start of the plan: " + (isOtherStartMissing ? "none, " + (error ?? "other passes") : "saved"));
                if (isPlay && !recPath.isDrivingRecordedPath && !recPath.isRecordOn && !isAutoRouterOpen) PlayPath();
            };
            var worker = new AutoRouterWorker(JsonConvert.SerializeObject(new
            {
                type = "turn",
                values = AutoRouterValues(),
                boundary = FenceText(bnd.bndList[0].fenceLine),
                from = new { e = middle.easting, n = middle.northing, h = middle.heading + Math.PI, done = new object[0] }
            }));
            // not from within the event of the page that is closed here
            worker.Turned += (text, error) => BeginInvoke(new Action(() =>
            {
                if (otherWorker == worker) finished(text, error);
            }));
            worker.Failed += ex =>
            {
                if (otherWorker == worker) finished(null, ex.ToString());
            };
            otherWorker = worker;
            otherTimeout = new System.Windows.Forms.Timer { Interval = 300000 };
            otherTimeout.Tick += (s, e) => finished(null, "too long");
            otherTimeout.Start();
            worker.Start();
        }

        private bool SaveOtherStart(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            try
            {
                List<CRecPathPt> other;
                using (var reader = new StringReader(text)) other = RecPathFiles.Read(reader);
                if (!WorkedPath.IsOtherStart(recPath.recList, other, AutoPlanHeadlandSpeed, SameWorkTolerance)) return false;
                RecPathFiles.Save(GetFieldDir(true), other, RecPathFiles.OtherStart);
                return true;
            }
            catch (Exception ex)
            {
                Log.EventWriter("Other start of the plan not saved: " + ex.Message);
                return false;
            }
        }

        /// <summary>A new plan: the second version of the old one goes.</summary>
        private void DeleteOtherStart()
        {
            StopOtherStart();
            otherStartOf = null;
            try { File.Delete(Path.Combine(GetFieldDir(), RecPathFiles.OtherStart)); }
            catch (Exception ex) { Log.EventWriter("Other start of the plan: " + ex.Message); }
        }

        private void StopOtherStart()
        {
            if (otherWorker != null) otherStartOf = null;   // stopped in between: looked at again
            otherTimeout?.Dispose();
            otherTimeout = null;
            otherWorker?.Dispose();
            otherWorker = null;
            isPlayWaiting = false;
        }

        /// <summary>
        /// Play from the beginning of the plan: when the beginning of the second version is nearer, the two change places. True
        /// when it is still being worked out: the drive starts by itself afterwards.
        /// </summary>
        private bool WaitForNearerStart()
        {
            if (!IsFirstPassTurned(out _) || HasNoOtherStart || IsRestOfPathWorked(0)) return false;
            List<CRecPathPt> other = ReadOtherStart();
            if (other != null)
            {
                FileSaveRecPath(RecPathFiles.OtherStart);
                recPath.recList.Clear();
                recPath.recList.AddRange(other);
                recPath.currentPositonIndex = 0;
                otherStartOf = other[0];
                isOtherStartMissing = false;
                FileSaveRecPath("RecPath.txt");
                return false;
            }
            if (otherWorker == null) LookForOtherStart();
            if (otherWorker == null) return false;
            isPlayWaiting = true;
            TimedMessageBox(4000, T("The second start is being worked out", "Računam drugi početak"),
                T("Only once for this plan. The drive starts by itself.", "Samo jednom za ovaj plan. Vožnja kreće sama."));
            return true;
        }

        private void PlayPath()
        {
            autoPathStarting = true;
            try { btnPathGoStop_Click(this, EventArgs.Empty); }
            finally { autoPathStarting = false; }
        }
    }
}
