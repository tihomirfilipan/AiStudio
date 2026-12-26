// AgOpenWeb
// Copyright (C) 2024-2026 AgOpenWeb Contributors
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace AgOpenWeb.Services.Tests;

/// <summary>The fields on the map shown while no field is open.</summary>
[TestFixture]
public class FieldOutlinesTests
{
    private static FieldOutlines.Outline Square(string name, double lat, double lon, double side, int day) => new(name,
        new List<double[]> { new[] { lat, lon }, new[] { lat + side, lon }, new[] { lat + side, lon + side }, new[] { lat, lon + side } },
        new DateTime(2026, 1, day));

    [Test]
    public void OneParcelInTwoFoldersIsShownOnce_TheOneSavedLast()
    {
        var shown = FieldOutlines.WithoutDoubles(new[]
        {
            Square("Old", 45.5, 17.5, 0.001, 1), Square("New", 45.500001, 17.500001, 0.001, 2),
            Square("Neighbour", 45.5011, 17.5, 0.001, 1), Square("Part", 45.5002, 17.5002, 0.0006, 1),
        });
        Assert.That(shown.Select(o => o.Name), Is.EqualTo(new[] { "Neighbour", "New", "Part" }));
    }
}
