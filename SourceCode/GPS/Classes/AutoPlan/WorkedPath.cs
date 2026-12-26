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
                long key = Key(Floor(path[i].easting), Floor(path[i].northing));
                if (!cells.TryGetValue(key, out List<int> list)) cells[key] = list = new List<int>();
                list.Add(i);
            }
            if (cells.Count == 0) return false;

            var worked = new bool[path.Count];
            foreach (List<vec3> strip in patches)
                for (int i = 1; i + 2 < strip.Count; i++) Mark(path, cells, worked, strip[i], strip[i + 1], strip[i + 2]);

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

        private static int Floor(double v) => (int)Math.Floor(v / Cell);

        private static long Key(int x, int y) => ((long)x << 32) ^ (uint)y;

        private static void Mark(IList<CRecPathPt> path, Dictionary<long, List<int>> cells, bool[] worked, vec3 a, vec3 b, vec3 c)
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

        private static double Side(vec3 a, vec3 b, CRecPathPt p) =>
            ((b.easting - a.easting) * (p.northing - a.northing)) - ((b.northing - a.northing) * (p.easting - a.easting));
    }
}
