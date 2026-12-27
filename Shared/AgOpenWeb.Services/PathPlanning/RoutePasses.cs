// AgOpenWeb
// Copyright (C) 2024-2026 AgOpenWeb Contributors
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Linq;
using AgOpenWeb.Models.Track;

namespace AgOpenWeb.Services.PathPlanning;

/// <summary>A working run of a planned route, as point indices of the route.</summary>
public readonly record struct RoutePass(int Start, int End, bool IsHeadland);

/// <summary>Where the drive of a plan starts. Replan: the plan has to be made again so that it
/// begins with this pass, in this heading (radians); Done: a point of each pass worked already.</summary>
public sealed record RouteStart(int Pass, int Index, double Heading, bool Replan,
    double MiddleE = 0, double MiddleN = 0, IReadOnlyList<(double E, double N)>? Done = null);

/// <summary>
/// The passes of a planned route: finding them, which are worked, and where a drive starts. The
/// same rules as in the Windows program (FieldPlanner.GetRunLabels, TurnPlan, WorkedPath).
/// </summary>
public sealed class RoutePasses
{
    private const double HeadlandSpeed = 8.0; // the AutoRouter gives headland laps this speed

    private readonly IReadOnlyList<RecPathPoint> _points;

    public RoutePasses(IReadOnlyList<RecPathPoint> points)
    {
        _points = points;
        Runs = Find(points);
        IsPlan = points.Count >= 5 && points.All(p => Math.Abs(p.Speed - Math.Round(p.Speed)) < 1e-6);
    }

    /// <summary>Passes and headland laps in driving order.</summary>
    public IReadOnlyList<RoutePass> Runs { get; }

    /// <summary>Made by the planner: a recorded drive has no whole speeds.</summary>
    public bool IsPlan { get; }

    /// <summary>The run of pass "number" (1 = the first), -1 when there is none.</summary>
    public int RunOf(int number)
    {
        int n = 0;
        for (int i = 0; i < Runs.Count; i++)
            if (!Runs[i].IsHeadland && ++n == number) return i;
        return -1;
    }

    private int NumberOf(int run) => Enumerable.Range(0, run + 1).Count(i => !Runs[i].IsHeadland);

    private static IReadOnlyList<RoutePass> Find(IReadOnlyList<RecPathPoint> pts)
    {
        var runs = new List<RoutePass>();
        for (int i = 0; i < pts.Count;)
        {
            if (!pts[i].AutoBtnState) { i++; continue; }
            int start = i;
            double length = 0;
            for (i++; i < pts.Count && pts[i].AutoBtnState; i++) length += Distance(pts[i - 1], pts[i]);
            int end = i - 1;
            if (end - start < 2 || length < 1) continue;

            double half = 0;
            int middle = start;
            while (middle < end && half < length * 0.5) { middle++; half += Distance(pts[middle - 1], pts[middle]); }
            bool isLoop = length > 50 && Distance(pts[start], pts[end]) < length * 0.05;
            runs.Add(new RoutePass(start, end, isLoop || Math.Abs(pts[middle].Speed - HeadlandSpeed) < 0.05));
        }
        // a single plain recording has nothing to number
        return runs.Count >= 2 ? runs : Array.Empty<RoutePass>();
    }

    /// <summary>
    /// The pass a drive begins with. pass: chosen by its number, 0 = as the start mode says
    /// (0 beginning, 1 last stop, 2 nearest). Null: the route starts as any recorded path.
    /// </summary>
    public RouteStart? StartFor(int pass, int mode, double e, double n, double heading, double toolWidth,
        double turnRadius, Func<double, double, bool> isWorked)
    {
        int run;
        bool turned;
        if (pass > 0)
        {
            run = RunOf(pass);
            if (run < 0) return null;
            turned = IsAtOtherEnd(Runs[run], e, n, heading, toolWidth);
        }
        else if (!IsPlan) return null;
        else if (mode == 2)
        {
            if (!FindUnderTractor(e, n, heading, toolWidth, out run, out turned)) return null;
        }
        else
        {
            run = RunOf(1);
            if (mode != 0 || run < 0) return null;
            // the nearer end of the first pass, however the tractor stands
            turned = Distance(_points[Runs[run].End], e, n) + 2 < Distance(_points[Runs[run].Start], e, n);
            if (!turned) return null;
        }

        var r = Runs[run];
        bool replan = IsPlan && (turned || WorkLeftBefore(run, isWorked)) && (pass > 0 || !IsRestWorked(0, isWorked));
        int index = replan && turned ? r.End : replan ? r.Start : PlaceOn(r, e, n, heading, turnRadius);
        var middle = _points[(r.Start + r.End) / 2];
        double turn = turned ? Math.PI : 0;
        return new RouteStart(NumberOf(run), index, middle.Heading + turn, replan, middle.Easting, middle.Northing,
            replan ? Done(run, isWorked) : null);
    }

    /// <summary>The same plan begun at the other end of its first pass. Null: no plan of the AutoRouter.</summary>
    public RouteStart? OtherStart()
    {
        int run = RunOf(1);
        if (!IsPlan || run < 0) return null;
        var middle = _points[(Runs[run].Start + Runs[run].End) / 2];
        return new RouteStart(1, Runs[run].End, middle.Heading + Math.PI, true, middle.Easting, middle.Northing);
    }

    /// <summary>The run whose line passes this place in this heading, -1 when none does.</summary>
    public int FindRun(double e, double n, double heading)
    {
        for (int i = 0; i < Runs.Count; i++)
            for (int k = Runs[i].Start; k <= Runs[i].End && !Runs[i].IsHeadland; k++)
                if (Distance(_points[k], e, n) <= 1.5 && Math.Cos(_points[k].Heading - heading) >= 0.9) return i;
        return -1;
    }

    /// <summary>Beside the pass and facing along it: a little ahead on it, with room for the curve
    /// over to it. Otherwise its start.</summary>
    public int PlaceOn(RoutePass r, double e, double n, double heading, double turnRadius)
    {
        int near = Nearest(r, e, n);
        if (near <= r.Start || near >= r.End || Math.Cos(_points[near].Heading - heading) <= 0.7) return r.Start;
        double radius = turnRadius * 1.2;
        double room = 6 + Math.Max(8, Math.Min(2 * radius, Math.Sqrt(4 * radius * Distance(_points[near], e, n))));
        int k = near;
        for (double on = 0; k < r.End && on < room; k++) on += Distance(_points[k], _points[k + 1]);
        return k < r.End ? k : r.Start;
    }

    private bool IsAtOtherEnd(RoutePass r, double e, double n, double heading, double toolWidth)
    {
        int near = Nearest(r, e, n);
        double along = Math.Cos(_points[near].Heading - heading);
        if (near > r.Start && near < r.End && Distance(_points[near], e, n) < 2 * Math.Max(3, toolWidth) && Math.Abs(along) > 0.7)
            return along < 0;
        return Distance(_points[r.End], e, n) + 5 < Distance(_points[r.Start], e, n);
    }

    private bool FindUnderTractor(double e, double n, double heading, double toolWidth, out int run, out bool against)
    {
        run = -1;
        against = false;
        double best = Math.Max(1, toolWidth * 0.5);
        for (int i = 0; i < Runs.Count; i++)
        {
            for (int k = Runs[i].Start; k <= Runs[i].End && !Runs[i].IsHeadland; k++)
            {
                double d = Distance(_points[k], e, n), along = Math.Cos(_points[k].Heading - heading);
                if (d >= best || Math.Abs(along) < 0.85) continue;
                best = d;
                run = i;
                against = along < 0;
            }
        }
        return run >= 0;
    }

    private int Nearest(RoutePass r, double e, double n)
    {
        int near = r.Start;
        for (int k = r.Start; k <= r.End; k++)
            if (Distance(_points[k], e, n) < Distance(_points[near], e, n)) near = k;
        return near;
    }

    // ---- worked already ----

    private bool WorkLeftBefore(int run, Func<double, double, bool> isWorked) =>
        Enumerable.Range(0, run).Any(i => !Runs[i].IsHeadland && !IsRunWorked(Runs[i], isWorked));

    private List<(double E, double N)> Done(int run, Func<double, double, bool> isWorked) =>
        Runs.Where((r, i) => i != run && !r.IsHeadland && IsRunWorked(r, isWorked))
            .Select(r => _points[(r.Start + r.End) / 2]).Select(p => (p.Easting, p.Northing)).ToList();

    private bool IsRunWorked(RoutePass r, Func<double, double, bool> isWorked) => IsStretchWorked(r.Start, r.End, isWorked);

    /// <summary>Is all the work from this point of the route on done? False when none is left at all.</summary>
    public bool IsRestWorked(int from, Func<double, double, bool> isWorked)
    {
        bool any = false;
        for (int i = Math.Max(0, from); i < _points.Count; i++)
        {
            if (!_points[i].AutoBtnState) continue;
            int start = i;
            while (i + 1 < _points.Count && _points[i + 1].AutoBtnState) i++;
            if (Length(start, i) < 1) continue;
            any = true;
            if (!IsStretchWorked(start, i, isWorked)) return false;
        }
        return any;
    }

    // worked along its middle line, except for a few metres at its ends
    private bool IsStretchWorked(int start, int end, Func<double, double, bool> isWorked)
    {
        double length = 0, open = 0;
        bool before = isWorked(_points[start].Easting, _points[start].Northing);
        for (int i = start + 1; i <= end; i++)
        {
            bool here = isWorked(_points[i].Easting, _points[i].Northing);
            double d = Distance(_points[i - 1], _points[i]);
            length += d;
            if (!before || !here) open += d;
            before = here;
        }
        return open <= 4 + 0.05 * length && open <= 0.3 * length;
    }

    private double Length(int start, int end)
    {
        double sum = 0;
        for (int i = start + 1; i <= end; i++) sum += Distance(_points[i - 1], _points[i]);
        return sum;
    }

    // ---- the same plan? ----

    private const double Cell = 5;

    /// <summary>Do the two routes have the same passes? At least 95 % of the work of each lies on the line of the other.</summary>
    public static bool IsSameWork(IReadOnlyList<RecPathPoint> a, IReadOnlyList<RecPathPoint> b, double tolerance) =>
        ShareOn(a, b, tolerance) > 0.95 && ShareOn(b, a, tolerance) > 0.95;

    private static double ShareOn(IReadOnlyList<RecPathPoint> a, IReadOnlyList<RecPathPoint> b, double tolerance)
    {
        var cells = new Dictionary<(int, int), List<int>>();
        for (int i = 0; i + 1 < b.Count; i++)
        {
            var key = (CellOf(b[i].Easting), CellOf(b[i].Northing));
            if (!cells.TryGetValue(key, out var list)) cells[key] = list = new List<int>();
            list.Add(i);
        }
        int all = 0, on = 0;
        foreach (var p in a)
        {
            if (!p.AutoBtnState) continue;
            all++;
            int x = CellOf(p.Easting), y = CellOf(p.Northing);
            bool found = false;
            for (int cx = x - 1; cx <= x + 1 && !found; cx++)
                for (int cy = y - 1; cy <= y + 1 && !found; cy++)
                    if (cells.TryGetValue((cx, cy), out var list))
                        found = list.Exists(i => DistanceToPiece(p, b[i], b[i + 1]) < tolerance);
            if (found) on++;
        }
        return all == 0 ? 0 : (double)on / all;
    }

    private static int CellOf(double v) => (int)Math.Floor(v / Cell);

    private static double DistanceToPiece(RecPathPoint p, RecPathPoint a, RecPathPoint b)
    {
        double x = b.Easting - a.Easting, y = b.Northing - a.Northing, l = x * x + y * y;
        double t = l < 1e-9 ? 0 : Math.Clamp(((p.Easting - a.Easting) * x + (p.Northing - a.Northing) * y) / l, 0, 1);
        return Distance(p, a.Easting + t * x, a.Northing + t * y);
    }

    private static double Distance(RecPathPoint a, RecPathPoint b) => Distance(a, b.Easting, b.Northing);

    private static double Distance(RecPathPoint a, double e, double n) => Math.Sqrt((a.Easting - e) * (a.Easting - e) + (a.Northing - n) * (a.Northing - n));
}
