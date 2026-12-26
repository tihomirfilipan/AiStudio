// AgOpenWeb
// Copyright (C) 2024-2026 AgOpenWeb Contributors
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using AgOpenWeb.Models.Base;

namespace AgOpenWeb.Services.PathPlanning;

/// <summary>
/// Where the tractor is on a route, for routes a planner made: they cross themselves, run twice
/// along the same headland and reverse in tight turns, so the nearest point of the whole route is
/// often a wrong one. The place only moves forward, a short way at a time, and never past a change
/// of direction before the tractor got there. Headings are the tractor's (radians), also while
/// reversing.
/// </summary>
public sealed class RouteProgress
{
    private const double Window = 20;      // m of route searched ahead
    private const double LegEndReach = 0.3; // m before a change of direction that count as there
    private const double Rejoin = 5;       // m off the route: look for the pass driven now

    private readonly IReadOnlyList<Vec3> _path;
    private readonly IReadOnlyList<bool>? _reverse;

    public RouteProgress(IReadOnlyList<Vec3> path, IReadOnlyList<bool>? reverse, int startIndex)
    {
        _path = path;
        _reverse = reverse;
        Index = Math.Clamp(startIndex, 0, Math.Max(0, path.Count - 1));
        SetLeg();
    }

    /// <summary>The nearest point of the part being driven.</summary>
    public int Index { get; private set; }

    /// <summary>The last point before the tractor changes direction (or the route's last).</summary>
    public int LegEnd { get; private set; }

    private int _legStart;

    public bool IsReverse => IsReverseAt(Index);

    public bool IsAtEnd { get; private set; }

    public bool IsReverseAt(int i) => _reverse != null && i < _reverse.Count && _reverse[i];

    /// <summary>Metres along the route to the next change of direction; null when none follows.</summary>
    public double? DistanceToTurnround(double limit)
    {
        if (LegEnd >= _path.Count - 1) return null;
        double sum = 0;
        for (int i = Index; i < LegEnd && sum <= limit; i++) sum += Distance(i, i + 1);
        return sum <= limit ? sum : null;
    }

    public void Advance(double e, double n, double headingRad)
    {
        if (_path.Count < 2) { IsAtEnd = true; return; }

        double best = Search(e, n, Math.Max(_legStart, Index - 5), out int nearest);
        if (best > Rejoin * Rejoin && FindPassDriven(e, n, headingRad) is { } pass)
        {
            Index = pass;
            SetLeg();
            return;
        }
        Index = nearest;

        if (LegEnd - Index > 6 || !IsPast(LegEnd, e, n, LegEnd < _path.Count - 1 ? LegEndReach : 0)) return;
        if (LegEnd >= _path.Count - 1) { IsAtEnd = true; return; }
        Index = LegEnd + 1;
        SetLeg();
    }

    // The direction of travel at a point of the leg, a unit vector.
    internal (double E, double N) Travel(int i)
    {
        double h = _path[i].Heading, s = IsReverseAt(i) ? -1 : 1;
        return (s * Math.Sin(h), s * Math.Cos(h));
    }

    private bool IsPast(int i, double e, double n, double reach)
    {
        var (te, tn) = Travel(i);
        return (e - _path[i].Easting) * te + (n - _path[i].Northing) * tn > -reach;
    }

    private double Search(double e, double n, int from, out int nearest)
    {
        double best = double.MaxValue, along = 0;
        nearest = Index;
        for (int i = from; i <= LegEnd && along <= Window; i++)
        {
            double d = SquareTo(i, e, n);
            if (d < best) { best = d; nearest = i; }
            if (i >= Index && i < LegEnd) along += Distance(i, i + 1);
        }
        return best;
    }

    // The driver went another way (a turn by hand): the first later part of the route that runs
    // under the tractor in the direction it is heading.
    private int? FindPassDriven(double e, double n, double headingRad)
    {
        for (int i = Index + 1; i < _path.Count - 1; i++)
            if (!IsReverseAt(i) && SquareTo(i, e, n) < 1.0 && Math.Cos(_path[i].Heading - headingRad) > 0.94)
                return i;
        return null;
    }

    private void SetLeg()
    {
        bool reverse = IsReverseAt(Index);
        _legStart = Index;
        while (_legStart > 0 && IsReverseAt(_legStart - 1) == reverse) _legStart--;
        LegEnd = Index;
        while (LegEnd < _path.Count - 1 && IsReverseAt(LegEnd + 1) == reverse) LegEnd++;
    }

    private double SquareTo(int i, double e, double n)
    {
        double dx = _path[i].Easting - e, dy = _path[i].Northing - n;
        return dx * dx + dy * dy;
    }

    internal double Distance(int a, int b)
    {
        double dx = _path[b].Easting - _path[a].Easting, dy = _path[b].Northing - _path[a].Northing;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}

/// <summary>Pure Pursuit along a route with <see cref="RouteProgress"/>, forward and in reverse.</summary>
public sealed class PlannedRouteFollower
{
    private const double LookAhead = 3.0;

    private readonly IReadOnlyList<Vec3> _path;
    private readonly RouteProgress _progress;

    public PlannedRouteFollower(IReadOnlyList<Vec3> path, IReadOnlyList<bool>? reverse, int startIndex)
    {
        _path = path;
        _progress = new RouteProgress(path, reverse, startIndex);
    }

    /// <summary>The steer; null at the route's end.</summary>
    public RecordedPathFollower.Steer? Follow(double e, double n, double headingRad, double wheelbase, double maxSteerDegrees)
    {
        _progress.Advance(e, n, headingRad);
        if (_progress.IsAtEnd) return null;

        var (goalE, goalN) = Goal(e, n);
        double gx = goalE - e, gy = goalN - n, lookSq = gx * gx + gy * gy;
        double max = maxSteerDegrees * Math.PI / 180.0, steer = 0;
        if (lookSq > 0.01)
        {
            double cosH = Math.Cos(headingRad), sinH = Math.Sin(headingRad);
            double right = gx * cosH - gy * sinH;
            // The goal lies behind the tractor while it reverses. The arc through it is the same
            // one, so the steer is too.
            double forward = (gx * sinH + gy * cosH) * (_progress.IsReverse ? -1 : 1);
            steer = forward > 0.1 ? Math.Atan2(2.0 * Math.Max(wheelbase, 2.0) * right, lookSq) : (right > 0 ? max : -max);
            steer = Math.Clamp(steer, -max, max);
        }

        // + when the tractor is right of the line, seen in the tractor's heading.
        var p = _path[_progress.Index];
        double xte = (e - p.Easting) * Math.Cos(p.Heading) - (n - p.Northing) * Math.Sin(p.Heading);
        return new RecordedPathFollower.Steer(steer * 180.0 / Math.PI, xte, goalE, goalN);
    }

    // The first point ahead on this leg that is LookAhead away; past the leg's end, straight on.
    private (double E, double N) Goal(double e, double n)
    {
        int end = _progress.LegEnd;
        for (int i = _progress.Index; i <= end; i++)
        {
            double dx = _path[i].Easting - e, dy = _path[i].Northing - n;
            if (i > _progress.Index && dx * dx + dy * dy >= LookAhead * LookAhead) return (_path[i].Easting, _path[i].Northing);
        }
        var last = _path[end];
        var (te, tn) = _progress.Travel(end);
        double left = (last.Easting - e) * te + (last.Northing - n) * tn;
        double on = Math.Max(1.0, LookAhead - left);
        return (last.Easting + te * on, last.Northing + tn * on);
    }
}
