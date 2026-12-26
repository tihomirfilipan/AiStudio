// AgOpenWeb
// Copyright (C) 2024-2026 AgOpenWeb Contributors
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AgOpenWeb.Models.Base;
using AgOpenWeb.Services.PathPlanning;
using NUnit.Framework;

namespace AgOpenWeb.Services.Tests;

/// <summary>
/// A planner's route: it reverses in its turns and runs side by side with itself. A bicycle model
/// whose driver obeys the forward / reverse hint drives it.
/// </summary>
[TestFixture]
public class PlannedRouteTests
{
    private const double Wheelbase = 2.6, MaxSteer = 40, Step = 0.25; // 9 km/h at 10 Hz

    // 40 m north, reverse 12 m back on a left lock, then north again 1 m further left.
    private static (List<Vec3> Path, List<bool> Reverse) ReversingRoute()
    {
        var path = new List<Vec3>();
        var reverse = new List<bool>();
        void Add(double e, double n, double h, bool rev) { path.Add(new Vec3(e, n, h)); reverse.Add(rev); }
        for (double y = 0; y <= 40; y += 1) Add(0, y, 0, false);
        const double r = 8;
        for (double a = 0; a <= 1.2; a += 0.12) Add(-r + r * Math.Cos(a), 40 - r * Math.Sin(a), a, true);
        double e = path[^1].Easting, n = path[^1].Northing;
        for (double s = 0; s <= 30; s += 1) Add(e + s * Math.Sin(1.2), n + s * Math.Cos(1.2), 1.2, false);
        return (path, reverse);
    }

    private static (double WorstOff, int LastIndex, int Changes, int Steps) Drive(IReadOnlyList<Vec3> path, IReadOnlyList<bool> reverse)
    {
        var f = new PlannedRouteFollower(path, reverse, 0);
        var progress = new RouteProgress(path, reverse, 0);
        double e = path[0].Easting, n = path[0].Northing, h = path[0].Heading, worst = 0;
        int changes = 0, steps = 0;
        bool was = false;
        while (steps++ < path.Count * 20 && f.Follow(e, n, h, Wheelbase, MaxSteer) is { } s)
        {
            progress.Advance(e, n, h);
            if (progress.IsReverse != was) { was = !was; changes++; }
            double step = progress.IsReverse ? -Step : Step;
            h += step * Math.Tan(s.SteerAngleDegrees * Math.PI / 180) / Wheelbase;
            e += step * Math.Sin(h); n += step * Math.Cos(h);
            int from = Math.Max(0, progress.Index - 6), to = Math.Min(path.Count - 1, progress.Index + 6);
            double off = double.MaxValue;
            for (int i = from; i < to; i++) off = Math.Min(off, OffSegment(path[i], path[i + 1], e, n));
            worst = Math.Max(worst, off);
        }
        return (worst, progress.Index, changes, steps);
    }

    private static double OffSegment(Vec3 a, Vec3 b, double e, double n)
    {
        double dx = b.Easting - a.Easting, dy = b.Northing - a.Northing, len = dx * dx + dy * dy;
        double t = len < 1e-9 ? 0 : Math.Clamp(((e - a.Easting) * dx + (n - a.Northing) * dy) / len, 0, 1);
        return Math.Sqrt(Math.Pow(a.Easting + t * dx - e, 2) + Math.Pow(a.Northing + t * dy - n, 2));
    }

    [Test]
    public void A_route_with_reversing_is_driven_to_its_end()
    {
        var (path, reverse) = ReversingRoute();
        var run = Drive(path, reverse);
        Assert.That(run.Changes, Is.EqualTo(2), "into reverse once and out of it once");
        Assert.That(run.LastIndex, Is.GreaterThan(path.Count - 4));
        Assert.That(run.WorstOff, Is.LessThan(1.0));
    }

    [Test]
    public void The_place_on_the_route_does_not_jump_to_a_pass_beside_it()
    {
        // Two passes 0.5 m apart, joined far away: beside the second one, the first is still driven.
        var path = new List<Vec3>();
        for (double y = 0; y <= 100; y += 1) path.Add(new Vec3(0, y, 0));
        for (double y = 100; y >= 0; y -= 1) path.Add(new Vec3(0.5, y, Math.PI));
        var progress = new RouteProgress(path, null, 0);
        for (double y = 0; y < 60; y += 0.25) progress.Advance(0.45, y, 0);
        Assert.That(progress.Index, Is.InRange(58, 61));
    }

    [Test]
    public void After_a_turn_by_hand_the_pass_under_the_tractor_is_taken()
    {
        var path = new List<Vec3>();
        for (double y = 0; y <= 200; y += 1) path.Add(new Vec3(0, y, 0));
        for (double y = 200; y >= 0; y -= 1) path.Add(new Vec3(12, y, Math.PI));
        var progress = new RouteProgress(path, null, 0);
        for (double y = 0; y < 100; y += 0.5) progress.Advance(0, y, 0);
        progress.Advance(12, 80, Math.PI);
        Assert.That(path[progress.Index].Easting, Is.EqualTo(12));
        Assert.That(path[progress.Index].Northing, Is.EqualTo(80).Within(1.5));
    }

    // Plans made by the AutoRouter for real fields, not in the repository: PLAN_DIR names the folder.
    [Test]
    public void Plans_in_PLAN_DIR_are_driven_to_their_end()
    {
        var dir = Environment.GetEnvironmentVariable("PLAN_DIR");
        if (string.IsNullOrEmpty(dir)) Assert.Ignore("no PLAN_DIR");
        Assert.Multiple(() =>
        {
            foreach (var file in Directory.GetFiles(dir!, "*.txt").Order())
            {
                var points = RecPathFileService.LoadRecPathPointsFromFile(file)!;
                var run = Drive(points.Select(p => new Vec3(p.Easting, p.Northing, p.Heading)).ToList(), points.Select(p => p.Speed < 0).ToList());
                TestContext.Out.WriteLine(FormattableString.Invariant($"{Path.GetFileName(file)} points {points.Count} reached {run.LastIndex} worst {run.WorstOff:0.00} m, changes {run.Changes}"));
                Assert.That(run.LastIndex, Is.GreaterThan(points.Count - 5), file);
            }
        });
    }
}
