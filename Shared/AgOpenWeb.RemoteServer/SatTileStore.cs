// AgOpenWeb
// Copyright (C) 2024-2026 AgOpenWeb Contributors
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AgOpenWeb.RemoteServer;

/// <summary>
/// Satellite tiles kept on the device, so the map also shows where there is no internet: every tile
/// that was seen once, and those of an area saved ahead.
/// </summary>
public static class SatTileStore
{
    public const int MinZoom = 12, MaxZoom = 18, MaxTiles = 40000;
    private const int Parallel = 6;

    /// <summary>The folder of the tiles; null keeps none.</summary>
    public static string? Folder { get; set; }

    // An empty file: there is no tile here.
    private static string? PathOf(string quadkey) =>
        Folder is null || quadkey.Length < 8 ? null : Path.Combine(Folder, quadkey[..8], quadkey + ".jpg");

    internal static byte[]? Read(string quadkey)
    {
        try { return PathOf(quadkey) is { } p && File.Exists(p) ? File.ReadAllBytes(p) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    internal static void Write(string quadkey, byte[] tile)
    {
        if (PathOf(quadkey) is not { } path) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var part = path + "." + Guid.NewGuid().ToString("N");
            File.WriteAllBytes(part, tile);
            File.Move(part, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // full disk: the tile is only shown
    }

    internal static bool Has(string quadkey) => PathOf(quadkey) is { } p && File.Exists(p);

    internal static string Quadkey(int x, int y, int z)
    {
        var key = new char[z];
        for (int i = z; i > 0; i--) key[z - i] = (char)('0' + ((x >> (i - 1)) & 1) + 2 * ((y >> (i - 1)) & 1));
        return new string(key);
    }

    /// <summary>The tiles of areas (south, west, north, east in degrees), coarse ones first.</summary>
    internal static List<string> TilesOf(IEnumerable<double[]> areas)
    {
        var tiles = new HashSet<string>();
        var boxes = areas.Where(a => a.Length == 4 && a.All(double.IsFinite) && a[0] < a[2] && a[1] < a[3]
            && a[0] > -85 && a[2] < 85 && a[1] >= -180 && a[3] < 180).ToList();
        var ordered = new List<string>();
        for (int z = MinZoom; z <= MaxZoom; z++)
        {
            foreach (var a in boxes)
            {
                int x1 = X(a[1], z), x2 = X(a[3], z), y1 = Y(a[2], z), y2 = Y(a[0], z);
                for (int x = x1; x <= x2; x++)
                    for (int y = y1; y <= y2; y++)
                    {
                        if (ordered.Count >= MaxTiles) return ordered;
                        var key = Quadkey(x, y, z);
                        if (tiles.Add(key)) ordered.Add(key);
                    }
            }
        }
        return ordered;
    }

    private static int X(double lon, int z) => (int)Math.Floor((lon + 180) / 360 * (1 << z));
    private static int Y(double lat, int z)
    {
        double r = lat * Math.PI / 180;
        return (int)Math.Floor((1 - Math.Log(Math.Tan(r) + 1 / Math.Cos(r)) / Math.PI) / 2 * (1 << z));
    }

    // ---- saving an area ahead ----
    private static readonly object _gate = new();
    private static CancellationTokenSource? _run;
    private static int _total, _done, _failed;

    /// <summary>How far the saving is.</summary>
    public static (bool Running, int Total, int Done, int Failed) Progress
    {
        get { lock (_gate) return (_run != null, _total, Volatile.Read(ref _done), Volatile.Read(ref _failed)); }
    }

    public static void Stop() { lock (_gate) _run?.Cancel(); }

    /// <summary>Save the tiles of the areas that are not here yet; false while another saving runs.</summary>
    internal static bool Start(IEnumerable<double[]> areas, Func<string, Task<bool>> fetch)
    {
        lock (_gate)
        {
            if (_run != null || Folder is null) return false;
            var run = _run = new CancellationTokenSource();
            var tiles = TilesOf(areas).Where(t => !Has(t)).ToList();
            _total = tiles.Count; _done = 0; _failed = 0;
            _ = Task.Run(async () =>
            {
                try
                {
                    await System.Threading.Tasks.Parallel.ForEachAsync(tiles,
                        new ParallelOptions { MaxDegreeOfParallelism = Parallel, CancellationToken = run.Token }, async (tile, _) =>
                    {
                        if (!await fetch(tile).ConfigureAwait(false) && Interlocked.Increment(ref _failed) >= 60 && Volatile.Read(ref _done) < 60)
                            run.Cancel(); // no internet: do not ask for thousands of tiles in vain
                        Interlocked.Increment(ref _done);
                    }).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { }
                finally { lock (_gate) _run = null; run.Dispose(); }
            });
            return true;
        }
    }
}
