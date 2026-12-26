// AgOpenWeb
// Copyright (C) 2024-2026 AgOpenWeb Contributors
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AgOpenWeb.Models;
using AgOpenWeb.Services.YouTurn.Planner;

namespace AgOpenWeb.Services;

/// <summary>
/// The outer boundaries of all saved fields in latitude and longitude, for the map shown while no
/// field is open. Reading changes nothing in the field folders.
/// </summary>
public sealed class FieldOutlines
{
    /// <summary>One saved field: its folder name and its outer boundary as latitude, longitude pairs.</summary>
    public sealed record Outline(string Name, IReadOnlyList<double[]> Ring, DateTime SavedAt);

    private readonly Func<string, Field> _read;
    private readonly ConcurrentDictionary<string, (long Stamp, Outline? Outline)> _known = new();

    public FieldOutlines(Func<string, Field> read) => _read = read;

    /// <summary>All fields of the folder with a boundary, each parcel once.</summary>
    public IReadOnlyList<Outline> Read(string root)
    {
        if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return Array.Empty<Outline>();
        var dirs = Directory.GetDirectories(root);
        var all = new Outline?[dirs.Length];
        Parallel.For(0, dirs.Length, PlannerThreads.Options, i => all[i] = OutlineOf(dirs[i]));
        return WithoutDoubles(all.OfType<Outline>());
    }

    // A field is read again only when one of its files was saved since.
    private Outline? OutlineOf(string dir)
    {
        try
        {
            long stamp = Directory.GetFiles(dir).Where(IsShape).Select(f => File.GetLastWriteTimeUtc(f).Ticks).DefaultIfEmpty(0).Max();
            if (_known.TryGetValue(dir, out var known) && known.Stamp == stamp) return known.Outline;
            Outline? outline = null;
            if (stamp > 0)
            {
                var field = _read(dir);
                var points = field.Boundary?.OuterBoundary?.Points;
                if (points is { Count: >= 3 } && (field.Origin.Latitude != 0 || field.Origin.Longitude != 0))
                {
                    var plane = new LocalPlane(new Wgs84(field.Origin.Latitude, field.Origin.Longitude), new SharedFieldProperties());
                    var ring = points.Select(p => plane.ConvertGeoCoordToWgs84(new GeoCoord(p.Northing, p.Easting)))
                        .Select(w => new[] { Math.Round(w.Latitude, 7), Math.Round(w.Longitude, 7) }).ToList();
                    outline = new Outline(Path.GetFileName(dir), ring, new DateTime(stamp, DateTimeKind.Utc));
                }
            }
            _known[dir] = (stamp, outline);
            return outline;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null; // a folder that is not a readable field is left out of the map
        }
    }

    private static readonly HashSet<string> ShapeFiles = new(StringComparer.OrdinalIgnoreCase) { "field.geojson", "Boundary.txt", "Field.txt" };

    private static bool IsShape(string file) => ShapeFiles.Contains(Path.GetFileName(file));

    /// <summary>The same parcel is often saved in two folders with slightly different boundaries
    /// (a copy, another name): the one saved last is shown.</summary>
    internal static IReadOnlyList<Outline> WithoutDoubles(IEnumerable<Outline> all)
    {
        var kept = new List<(Outline Outline, double Lat, double Lon, double Area)>();
        foreach (var o in all.OrderByDescending(x => x.SavedAt).ThenBy(x => x.Name, StringComparer.Ordinal))
        {
            var (lat, lon, area) = Centre(o.Ring);
            if (area < 1) continue;
            double perLon = 111320 * Math.Cos(lat * Math.PI / 180);
            bool isDouble = kept.Any(k => Math.Pow((k.Lat - lat) * 111132, 2) + Math.Pow((k.Lon - lon) * perLon, 2) < 64
                && k.Area > 0.88 * area && area > 0.88 * k.Area);
            if (!isDouble) kept.Add((o, lat, lon, area));
        }
        return kept.Select(k => k.Outline).OrderBy(o => o.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    // centre of the area, and the area in m2
    private static (double Lat, double Lon, double Area) Centre(IReadOnlyList<double[]> ring)
    {
        double lat0 = ring[0][0], lon0 = ring[0][1], perLon = 111320 * Math.Cos(lat0 * Math.PI / 180), a2 = 0, se = 0, sn = 0;
        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
        {
            double e1 = (ring[j][1] - lon0) * perLon, n1 = (ring[j][0] - lat0) * 111132;
            double e2 = (ring[i][1] - lon0) * perLon, n2 = (ring[i][0] - lat0) * 111132;
            double c = e1 * n2 - e2 * n1;
            a2 += c; se += (e1 + e2) * c; sn += (n1 + n2) * c;
        }
        double area = Math.Abs(a2) / 2;
        return area < 1 ? (lat0, lon0, 0) : (lat0 + sn / (3 * a2) / 111132, lon0 + se / (3 * a2) / perLon, area);
    }
}
