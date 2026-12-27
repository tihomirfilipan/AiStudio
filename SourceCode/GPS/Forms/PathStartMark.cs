using System;
using AgOpenGPS.AutoPlan;
using OpenTK.Graphics.OpenGL;

namespace AgOpenGPS
{
    /// <summary>
    /// The button that chooses where the path starts (beginning, last stop, nearest point) shows the chosen place on the map:
    /// a green point with an arrow in the direction of driving and a dashed line from the tractor to it.
    /// </summary>
    public partial class FormGPS
    {
        private const int StartMarkTime = 20000;
        private int startMarkSince;
        private bool isStartMarkOn;

        /// <summary>The point the path starts from with the present choice.</summary>
        private bool FindPathStart(out CRecPathPt point, out double heading, out string pass)
        {
            point = null;
            heading = 0;
            pass = "";
            var list = recPath.recList;
            if (list.Count < 5 || recPath.isRecordOn) return false;
            int at = 0;
            if (recPath.resumeState == 1) at = recPath.currentPositonIndex + 5 > list.Count ? 0 : Math.Max(0, recPath.currentPositonIndex);
            else if (recPath.resumeState == 2)
            {
                if (FindPassUnderTractor(out int i, out int k, out _))
                {
                    // from where the tractor stands, the way it faces
                    point = list[k];
                    heading = pivotAxlePos.heading;
                    pass = recPathLabels[i].Text;
                    return true;
                }
                at = recPath.NearestStart(out _);
            }
            else if (bnd.bndList.Count == 1 && !backgroundPlansFailed && !HasNoOtherStart && IsFirstPassTurned(out RunLabel first))
            {
                // the plan is turned round when it starts: from the end where the tractor is
                point = list[first.EndIndex];
                heading = point.heading + Math.PI;
                pass = first.Text;
                return true;
            }
            point = list[at];
            heading = point.heading;
            if (UpdateRecPathLabels()) pass = recPathLabels.Find(l => !l.IsHeadland && l.EndIndex >= at).Text ?? "";
            return true;
        }

        private void ShowPathStart(string change = null)
        {
            string title = recPath.resumeState == 0 ? T("Start: beginning of the path", "Kreće od početka putanje")
                : recPath.resumeState == 1 ? T("Start: where it was stopped", "Kreće od zadnjeg zaustavljanja")
                : T("Start: nearest point", "Kreće od najbliže točke");
            string from = change == null ? "" : title + "\n";
            title = change ?? title;
            isStartMarkOn = FindPathStart(out CRecPathPt p, out _, out string pass);
            if (!isStartMarkOn)
            {
                TimedMessageBox(2500, title, T("No path is loaded.", "Putanja nije učitana."));
                return;
            }
            startMarkSince = Environment.TickCount;
            string text = pass == "" ? "" : T("Pass ", "Traka ") + pass + ", ";
            if (recPath.resumeState == 1 && recPath.currentPositonIndex == 0) text = T("Not stopped yet, from the beginning, ", "Još nije zaustavljano, od početka, ");
            TimedMessageBox(4000, title, from + text + DistanceToTractor(p).ToString("F0") + T(" m from the tractor", " m od traktora"));
        }

        private void DrawPathStart()
        {
            if (!isStartMarkOn) return;
            if (recPath.isDrivingRecordedPath || unchecked(Environment.TickCount - startMarkSince) > StartMarkTime || !FindPathStart(out CRecPathPt p, out double h, out _))
            {
                isStartMarkOn = false;
                return;
            }

            GL.LineWidth(4);
            GL.Color3(1.0f, 0.2f, 0.55f);
            GL.Enable(EnableCap.LineStipple);
            GL.LineStipple(2, 0x0F0F);
            GL.Begin(PrimitiveType.Lines);
            GL.Vertex3(pivotAxlePos.easting, pivotAxlePos.northing, 0);
            GL.Vertex3(p.easting, p.northing, 0);
            GL.End();
            GL.Disable(EnableCap.LineStipple);

            double size = Math.Max(5, camera.camSetDistance * -0.06);
            double e = p.easting + Math.Sin(h) * size, n = p.northing + Math.Cos(h) * size;
            GL.LineWidth(6);
            GL.Color3(0.35f, 1.0f, 0.35f);
            GL.Begin(PrimitiveType.Lines);
            GL.Vertex3(p.easting, p.northing, 0);
            GL.Vertex3(e, n, 0);
            foreach (double side in new[] { 2.5, -2.5 })
            {
                GL.Vertex3(e, n, 0);
                GL.Vertex3(e + Math.Sin(h + side) * size * 0.45, n + Math.Cos(h + side) * size * 0.45, 0);
            }
            GL.End();
            GL.LineWidth(1);

            foreach (float dot in new[] { 30f, 20f })
            {
                GL.PointSize(dot);
                if (dot > 25) GL.Color3(1.0f, 1.0f, 1.0f);
                else GL.Color3(0.1f, 0.75f, 0.2f);
                GL.Begin(PrimitiveType.Points);
                GL.Vertex3(p.easting, p.northing, 0);
                GL.End();
            }
            GL.PointSize(1.0f);
        }
    }
}
