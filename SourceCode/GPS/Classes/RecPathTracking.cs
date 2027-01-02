using System;
using System.Collections.Generic;

namespace AgOpenGPS
{
    /// <summary>Following a planned path (auto field plan, AutoRouter). Pure functions without the main form, so they can be tested.</summary>
    public static class RecPathTracking
    {
        private const double PreviewSeconds = 0.3;      // the wheels need about this long to follow
        private const double TurnFactor = 0.5;          // share of the set look ahead distance used in and after a turn
        private const double MinTurnDistance = 2.2;
        private const double AfterTurn = 20.0;          // the shorter distance is kept this far after a turn
        private const double BeforeTurn = 4.0;
        private const double TurnCurvature = 0.05;      // 1/m, a radius under 20 m is a turn

        /// <summary>Work flag of the path the given distance after point 'from'.</summary>
        public static bool WorkFlagAhead(List<CRecPathPt> path, int from, double distance) => path[IndexAhead(path, from, distance)].autoBtnState;

        /// <summary>Does the section work at this point of the path? It does when at least a fifth of it lies in the working part.</summary>
        /// <param name="left">edges of the section in metres from the middle of the implement, left is negative</param>
        public static bool IsSectionInPart(CRecPathPt p, double left, double right)
        {
            if (p == null) return false;
            return Math.Min(right, p.WorkRight) - Math.Max(left, p.WorkLeft) >= 0.2 * (right - left);
        }

        /// <summary>The last point of the path within the given distance after point 'from'.</summary>
        public static int IndexAhead(List<CRecPathPt> path, int from, double distance)
        {
            int k = from;
            while (k + 1 < path.Count)
            {
                double d = Dist(path, k, k + 1);
                if (d > distance) break;
                distance -= d;
                k++;
            }
            return k;
        }

        /// <summary>
        /// Steering angle in degrees: the curve of the path a little ahead plus the correction of the distance and heading error.
        /// </summary>
        /// <param name="a">the vehicle is between the points a and a + 1</param>
        /// <param name="u">how far between them (0..1)</param>
        /// <param name="offLine">distance right of the path, seen in the direction of travel</param>
        /// <param name="heading">where the nose of the vehicle points (rad), like the headings of the path</param>
        /// <param name="lookAhead">look ahead distance of the steering settings, used as it is on the straight</param>
        public static double SteerAngle(List<CRecPathPt> path, int a, double u, double offLine, double heading,
            double lookAhead, double speedKmh, double wheelbase)
        {
            bool reverse = path[a].speed < 0;
            bool Same(int i) => i >= 0 && i < path.Count && (path[i].speed < 0) == reverse;
            u = Math.Max(0, Math.Min(1, u));

            // the curve of the path where the vehicle is in a moment
            int k = a;
            double left = Math.Abs(speedKmh) / 3.6 * PreviewSeconds + (Same(a + 1) ? u * Dist(path, a, a + 1) : 0);
            while (Same(k + 1) && left > Dist(path, k, k + 1)) { left -= Dist(path, k, k + 1); k++; }
            double curve = Curvature(path, k, Same);
            if (Same(k + 1))
            {
                double d = Dist(path, k, k + 1);
                if (d > 0.05)
                {
                    double f = Math.Min(1, left / d);
                    curve = curve * (1 - f) + Curvature(path, k + 1, Same) * f;
                }
            }

            double reach = IsTurnNear(path, a) ? Math.Max(MinTurnDistance, lookAhead * TurnFactor) : lookAhead;
            double pathHeading = path[a].heading + (Same(a + 1) ? Wrap(path[a + 1].heading - path[a].heading) * u : 0);
            double headingError = Wrap(pathHeading - heading);

            double wanted = curve - 2 * offLine / (reach * reach) + 2 * headingError / reach;
            double angle = Math.Atan(wheelbase * wanted) * 180.0 / Math.PI;
            return reverse ? -angle : angle;
        }

        // change of heading per metre driven, over about a metre round the point
        private static double Curvature(List<CRecPathPt> path, int i, Func<int, bool> same)
        {
            int a = i, b = i;
            double length = 0;
            while (length < 0.8)
            {
                bool grown = false;
                if (same(b + 1)) { length += Dist(path, b, b + 1); b++; grown = true; }
                if (length < 0.8 && same(a - 1)) { length += Dist(path, a - 1, a); a--; grown = true; }
                if (!grown) break;
            }
            return length > 0.3 ? Wrap(path[b].heading - path[a].heading) / length : 0;
        }

        private static bool IsTurnNear(List<CRecPathPt> path, int at)
        {
            bool Bent(int i) => Math.Abs(Wrap(path[i + 1].heading - path[i].heading)) > TurnCurvature * Math.Max(0.3, Dist(path, i, i + 1));
            double way = 0;
            for (int i = at - 1; i >= 0 && way < AfterTurn; i--) { if (Bent(i)) return true; way += Dist(path, i, i + 1); }
            way = 0;
            for (int i = at; i + 1 < path.Count && way < BeforeTurn; i++) { if (Bent(i)) return true; way += Dist(path, i, i + 1); }
            return false;
        }

        private static double Dist(List<CRecPathPt> path, int a, int b)
        {
            double de = path[b].easting - path[a].easting, dn = path[b].northing - path[a].northing;
            return Math.Sqrt(de * de + dn * dn);
        }

        private static double Wrap(double angle) => Math.Atan2(Math.Sin(angle), Math.Cos(angle));
    }
}
