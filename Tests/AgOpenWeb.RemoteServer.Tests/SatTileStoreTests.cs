// AgOpenWeb
// Copyright (C) 2024-2026 AgOpenWeb Contributors
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace AgOpenWeb.RemoteServer.Tests;

/// <summary>Satellite tiles kept on the device for work without internet.</summary>
[TestFixture]
[NonParallelizable]
public class SatTileStoreTests
{
    [Test]
    public void ATileIsNamedByItsQuadkey() => Assert.That(SatTileStore.Quadkey(3, 5, 3), Is.EqualTo("213"));

    [Test]
    public void AnAreaIsSavedAtEveryZoom_CoarseFirst()
    {
        var tiles = SatTileStore.TilesOf(new[] { new[] { 45.5, 17.5, 45.502, 17.503 } });
        Assert.That(tiles.Select(t => t.Length), Is.Ordered);
        Assert.That(tiles.Select(t => t.Length).Distinct(), Is.EqualTo(Enumerable.Range(SatTileStore.MinZoom, SatTileStore.MaxZoom - SatTileStore.MinZoom + 1)));
        Assert.That(tiles, Is.Unique);
        Assert.That(tiles, Has.Count.LessThan(80));
    }

    [Test]
    public void AreasThatAreNoneGiveNoTiles() => Assert.That(SatTileStore.TilesOf(new[]
        { new[] { double.NaN, 1, 2, 3 }, new[] { 2.0, 1, 1, 3 }, new[] { 1.0, 2 } }), Is.Empty);

    [Test]
    public void ASavedTileIsReadFromTheDevice()
    {
        var before = SatTileStore.Folder;
        var dir = Path.Combine(Path.GetTempPath(), "sat_" + Guid.NewGuid().ToString("N"));
        try
        {
            SatTileStore.Folder = dir;
            Assert.That(SatTileStore.Has("120220123"), Is.False);
            SatTileStore.Write("120220123", new byte[] { 1, 2, 3 });
            Assert.That(SatTileStore.Read("120220123"), Is.EqualTo(new byte[] { 1, 2, 3 }));
            Assert.That(SatTileStore.Has("120220123"), Is.True);
        }
        finally
        {
            SatTileStore.Folder = before;
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}
