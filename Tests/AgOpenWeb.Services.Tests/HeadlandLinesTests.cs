// AgOpenWeb
// Copyright (C) 2024-2026 AgOpenWeb Contributors
// SPDX-License-Identifier: Apache-2.0

using AgOpenWeb.Models.Base;
using AgOpenWeb.Services.PathPlanning;
using NUnit.Framework;
using Line = AgOpenWeb.Models.Track.Track;

namespace AgOpenWeb.Services.Tests;

/// <summary>The headland line that comes into use after the plan, and at the other headland.</summary>
[TestFixture]
public class HeadlandLinesTests
{
    private readonly Line _south = Line.FromABLine("uvratina1", new Vec3(0, 0, 0), new Vec3(200, 0, 0));
    private readonly Line _north = Line.FromABLine("uvratina2", new Vec3(0, 300, 0), new Vec3(200, 300, 0));
    private readonly Line _other = Line.FromABLine("AB", new Vec3(100, 150, 0), new Vec3(100, 250, 0));

    [Test]
    public void TheNearestHeadlandLine_NeverAnotherLine()
    {
        var all = new[] { _other, _south, _north };
        Assert.That(HeadlandLines.Nearest(all, 100, 290), Is.SameAs(_north), "between its two points");
        Assert.That(HeadlandLines.Nearest(all, 100, 20), Is.SameAs(_south));
        Assert.That(HeadlandLines.Nearest(new[] { _other }, 100, 200), Is.Null);
    }

    [Test]
    public void AtTheOtherHeadland_ItsLineComesIntoUse()
    {
        var all = new[] { _other, _south, _north };
        Assert.That(HeadlandLines.Reached(all, _south, 100, 295, 3), Is.SameAs(_north));
        Assert.That(HeadlandLines.Reached(all, _south, 100, 280, 3), Is.Null, "not there yet");
        Assert.That(HeadlandLines.Reached(all, _other, 100, 295, 3), Is.Null, "guided by a line of the operator");
        Assert.That(HeadlandLines.Reached(all, null, 100, 295, 3), Is.Null);
    }
}
