using System;
using System.Collections.Generic;

namespace AgOpenGPS
{
    /// <summary>Compares a path with the worked area on the map.</summary>
    public static class WorkedPath
    {
        private const double Cell = 5.0;

        /// <summary>
        /// Is all the work from point "from" of the path on done already? Every working stretch must lie on worked ground with its
        /// middle line, except for a few metres at its ends. False when there is no work left on the path at all.
        /// </summary>
        /// <param name="patches">triangle strips of the worked area; the first entry of each holds its colour</param>
        public static bool IsRestWorked(IList<CRecPathPt> path, int from, IEnumerable<List<vec3>> patches)
        {
            // the working points of the rest of the path, by cells of a grid
            var cells = new Dictionary<long, List<int>>();
            for (int i = Math.Max(0, from); i < path.Count; i++)
            {
                if (!path[i].autoBtnState) continue;
                vec2 p = MiddleOfWork(path[i]);
                long key = Key(Floor(p.easting), Floor(p.northing));
                if (!cells.TryGetValue(key, out List<int> list)) cells[key] = list = new List<int>();
                list.Add(i);
            }
            if (cells.Count == 0) return false;

            var worked = new bool[path.Count];
            var at = new vec2[path.Count];
            for (int i = 0; i < path.Count; i++) at[i] = MiddleOfWork(path[i]);
            foreach (List<vec3> strip in patches)
                for (int i = 1; i + 2 < strip.Count; i++) Mark(at, cells, worked, strip[i], strip[i + 1], strip[i + 2]);

            bool any = false;
            for (int i = Math.Max(0, from); i < path.Count; i++)
            {
                if (!path[i].autoBtnState) continue;
                double length = 0, open = 0;
                for (; i + 1 < path.Count && path[i + 1].autoBtnState; i++)
                {
                    double d = glm.Distance(path[i].easting, path[i].northing, path[i + 1].easting, path[i + 1].northing);
                    length += d;
                    if (!worked[i] || !worked[i + 1]) open += d;
                }
                if (length < 1) continue;
                any = true;
                if (open > 4 + 0.05 * length || open > 0.3 * length) return false;
            }
            return any;
        }

        /// <summary>Do the two paths have the same passes? At least 95 % of the work of each lies on the line of the other.</summary>
        public static bool IsSameWork(IList<CRecPathPt> a, IList<CRecPathPt> b, double tolerance)
        {
            return ShareOn(a, b, tolerance) > 0.95 && ShareOn(b, a, tolerance) > 0.95;
        }

        /// <summary>
        /// The first pass of a plan (no headland lap): its first and last point. A few metres without work in it do not end it.
        /// </summary>
        public static bool FirstPass(IList<CRecPathPt> path, double headlandSpeed, out int from, out int to)
        {
            for (from = 0; from < path.Count; from++)
            {
                if (!IsPass(path[from], headlandSpeed)) continue;
                to = from;
                for (int i = to + 1; i < path.Count; i++)
                {
                    if (glm.Distance(path[to].easting, path[to].northing, path[i].easting, path[i].northing) > 8) break;
                    if (IsPass(path[i], headlandSpeed) && Math.Cos(path[i].heading - path[to].heading) > 0.97) to = i;
                }
                if (glm.Distance(path[from].easting, path[from].northing, path[to].easting, path[to].northing) > 3) return true;
                from = to;
            }
            from = to = -1;
            return false;
        }

        private static bool IsPass(CRecPathPt p, double headlandSpeed) => p.autoBtnState && Math.Abs(p.speed - headlandSpeed) > 0.05;

        /// <summary>Is "b" the plan "a" begun at the other end of the same first pass?</summary>
        public static bool IsOtherStart(IList<CRecPathPt> a, IList<CRecPathPt> b, double headlandSpeed, double tolerance)
        {
            if (!FirstPass(a, headlandSpeed, out int from, out int to) || !FirstPass(b, headlandSpeed, out int from2, out int to2)) return false;
            CRecPathPt middle = a[(from + to) / 2];
            bool isTurned = false;
            for (int i = from2; i < to2 && !isTurned; i++)
                isTurned = Math.Cos(b[i].heading - middle.heading) < -0.9 && DistanceTo(middle, b[i], b[i + 1]) < 1.5;
            return isTurned && IsSameWork(a, b, tolerance);
        }

        private static double ShareOn(IList<CRecPathPt> a, IList<CRecPathPt> b, double tolerance)
        {
            var cells = new Dictionary<long, List<int>>();
            for (int i = 0; i + 1 < b.Count; i++)
            {
                long key = Key(Floor(b[i].easting), Floor(b[i].northing));
                if (!cells.TryGetValue(key, out List<int> list)) cells[key] = list = new List<int>();
                list.Add(i);
            }
            int all = 0, on = 0;
            foreach (CRecPathPt p in a)
            {
                if (!p.autoBtnState) continue;
                all++;
                int x = Floor(p.easting), y = Floor(p.northing);
                bool found = false;
                for (int cx = x - 1; cx <= x + 1 && !found; cx++)
                    for (int cy = y - 1; cy <= y + 1 && !found; cy++)
                        if (cells.TryGetValue(Key(cx, cy), out List<int> list))
                            found = list.Exists(i => DistanceTo(p, b[i], b[i + 1]) < tolerance);
                if (found) on++;
            }
            return all == 0 ? 0 : (double)on / all;
        }

        private static double DistanceTo(CRecPathPt p, CRecPathPt a, CRecPathPt b)
        {
            double x = b.easting - a.easting, y = b.northing - a.northing, l = (x * x) + (y * y);
            double t = l < 1e-9 ? 0 : Math.Max(0, Math.Min(1, (((p.easting - a.easting) * x) + ((p.northing - a.northing) * y)) / l));
            return glm.Distance(p.easting, p.northing, a.easting + (t * x), a.northing + (t * y));
        }

        private static int Floor(double v) => (int)Math.Floor(v / Cell);

        private static long Key(int x, int y) => ((long)x << 32) ^ (uint)y;

        private static void Mark(vec2[] path, Dictionary<long, List<int>> cells, bool[] worked, vec3 a, vec3 b, vec3 c)
        {
            int x0 = Floor(Math.Min(a.easting, Math.Min(b.easting, c.easting))), x1 = Floor(Math.Max(a.easting, Math.Max(b.easting, c.easting)));
            int y0 = Floor(Math.Min(a.northing, Math.Min(b.northing, c.northing))), y1 = Floor(Math.Max(a.northing, Math.Max(b.northing, c.northing)));
            for (int x = x0; x <= x1; x++)
            {
                for (int y = y0; y <= y1; y++)
                {
                    if (!cells.TryGetValue(Key(x, y), out List<int> list)) continue;
                    foreach (int i in list)
                    {
                        if (worked[i]) continue;
                        double u = Side(a, b, path[i]), v = Side(b, c, path[i]), w = Side(c, a, path[i]);
                        worked[i] = (u >= 0 && v >= 0 && w >= 0) || (u <= 0 && v <= 0 && w <= 0);
                    }
                }
            }
        }

        // where only a part of the implement works, the point is taken inside that part and not on its edge
        private static vec2 MiddleOfWork(CRecPathPt p)
        {
            double side = 0;
            if (p.WorkLeft > -CRecPathPt.NoLimit && p.WorkRight < CRecPathPt.NoLimit) side = (p.WorkLeft + p.WorkRight) * 0.5;
            else if (p.WorkLeft > -CRecPathPt.NoLimit) side = p.WorkLeft + 1;
            else if (p.WorkRight < CRecPathPt.NoLimit) side = p.WorkRight - 1;
            return new vec2(p.easting + (Math.Cos(p.heading) * side), p.northing - (Math.Sin(p.heading) * side));
        }

        private static double Side(vec3 a, vec3 b, vec2 p) =>
            ((b.easting - a.easting) * (p.northing - a.northing)) - ((b.northing - a.northing) * (p.easting - a.easting));
    }
}
