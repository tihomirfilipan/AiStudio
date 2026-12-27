// AgOpenWeb
// Copyright (C) 2024-2026 AgOpenWeb Contributors
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Linq;
using AgOpenWeb.Models.Track;
using AgOpenWeb.Services.PathPlanning;
using NUnit.Framework;

namespace AgOpenWeb.Services.Tests;

/// <summary>The numbered passes of the AutoRouter's plan and where a drive of it begins.</summary>
[TestFixture]
public class RoutePassesTests
{
    // Four passes of 100 m to and fro, 3 m apart, with turns between them.
    private static List<RecPathPoint> Plan(int passes = 4)
    {
        var points = new List<RecPathPoint>();
        for (int p = 0; p < passes; p++)
        {
            bool up = p % 2 == 0;
            for (int i = 0; i <= 100; i++)
                points.Add(new RecPathPoint { Easting = p * 3, Northing = up ? i : 100 - i, Heading = up ? 0 : Math.PI, Speed = 10, AutoBtnState = true });
            for (int i = 1; i < 6; i++)
                points.Add(new RecPathPoint { Easting = p * 3 + i * 0.5, Northing = up ? 105 : -5, Heading = Math.PI / 2, Speed = 4 });
        }
        return points;
    }

    [Test]
    public void The_working_runs_are_the_passes_in_driving_order()
    {
        var passes = new RoutePasses(Plan());

        Assert.That(passes.Runs, Has.Count.EqualTo(4));
        Assert.That(passes.Runs.All(r => !r.IsHeadland));
        Assert.That(passes.RunOf(3), Is.EqualTo(2));
        Assert.That(passes.RunOf(9), Is.EqualTo(-1));
    }

    [Test]
    public void Beside_the_pass_and_along_it_the_drive_starts_a_little_ahead()
    {
        var plan = Plan();
        var passes = new RoutePasses(plan);

        int at = passes.PlaceOn(passes.Runs[0], 1, 40, 0, 6);

        Assert.That(plan[at].Northing, Is.InRange(48, 70));
    }

    [Test]
    public void At_the_other_end_of_the_chosen_pass_the_plan_is_made_again_from_there()
    {
        var plan = Plan();
        var start = new RoutePasses(plan).StartFor(2, 0, 3, 5, 0, 3, 6, (_, _) => false);

        Assert.That(start, Is.Not.Null);
        Assert.That(start!.Pass, Is.EqualTo(2));
        Assert.That(start.Replan);
        Assert.That(plan[start.Index].Northing, Is.LessThan(5));          // the end that is near
        Assert.That(Math.Cos(start.Heading), Is.GreaterThan(0.99));       // the way the tractor stands
    }

    [Test]
    public void The_beginning_is_the_nearer_end_of_the_first_pass()
    {
        var passes = new RoutePasses(Plan());

        Assert.That(passes.StartFor(0, 0, 5, 20, Math.PI, 3, 6, (_, _) => false), Is.Null); // as it is
        Assert.That(passes.StartFor(0, 0, 5, 80, 0, 3, 6, (_, _) => false)!.Replan);
        var other = passes.OtherStart()!;
        Assert.That(other.Pass, Is.EqualTo(1));
        Assert.That(Math.Cos(other.Heading), Is.LessThan(-0.99));
    }

    [Test]
    public void The_new_plan_leaves_out_what_is_worked()
    {
        var start = new RoutePasses(Plan()).StartFor(3, 0, 6, 0, 0, 3, 6, (e, _) => e < 1.5);

        Assert.That(start!.Done, Is.Not.Null);
        Assert.That(start.Done!.Count(), Is.EqualTo(1));
    }

    [Test]
    public void A_plan_that_goes_the_other_way_round_is_the_same_work()
    {
        var plan = Plan();
        var turned = Enumerable.Reverse(plan).ToList();

        Assert.That(RoutePasses.IsSameWork(plan, turned, 0.5));
        Assert.That(RoutePasses.IsSameWork(plan, Plan(3), 0.5), Is.False);
    }

    [Test]
    public void The_rest_is_worked_only_when_no_pass_is_left()
    {
        var plan = Plan();
        var passes = new RoutePasses(plan);

        Assert.That(passes.IsRestWorked(0, (_, _) => true));
        Assert.That(passes.IsRestWorked(0, (e, _) => e < 7), Is.False);
    }
}
