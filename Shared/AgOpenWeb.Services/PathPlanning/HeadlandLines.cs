// AgOpenWeb
// Copyright (C) 2024-2026 AgOpenWeb Contributors
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using AgOpenWeb.Models.Base;

namespace AgOpenWeb.Services.PathPlanning;

using Track = AgOpenWeb.Models.Track.Track;

/// <summary>
/// The headland lines of an AutoRouter plan ("uvratina1", "uvratina2", ...): the one to work next.
/// </summary>
public static class HeadlandLines
{
    public static bool IsName(string? name) => name != null && Regex.IsMatch(name, @"^uvratina\d+$");

    /// <summary>The headland line nearest to the tractor, null when the field has none.</summary>
    public static Track? Nearest(IEnumerable<Track> lines, double e, double n)
        => lines.Where(t => IsName(t.Name) && t.Points.Count > 1).MinBy(t => Distance(t, e, n));

    /// <summary>The line to change to when the tractor came to another headland: near its line and well
    /// away from the one in use. Null = stay.</summary>
    public static Track? Reached(IEnumerable<Track> lines, Track? inUse, double e, double n, double toolWidth)
    {
        if (inUse == null || !IsName(inUse.Name) || inUse.Points.Count < 2) return null;
        var other = Nearest(lines.Where(t => !ReferenceEquals(t, inUse)), e, n);
        if (other == null) return null;
        double width = Math.Max(1, toolWidth), near = Distance(other, e, n);
        return near < 3 * width && Distance(inUse, e, n) > near + 4 * width ? other : null;
    }

    private static double Distance(Track line, double e, double n)
    {
        double best = double.MaxValue;
        for (int i = 1; i < line.Points.Count; i++)
        {
            Vec3 a = line.Points[i - 1], b = line.Points[i];
            double de = b.Easting - a.Easting, dn = b.Northing - a.Northing, len = de * de + dn * dn;
            double t = len > 0 ? Math.Clamp(((e - a.Easting) * de + (n - a.Northing) * dn) / len, 0, 1) : 0;
            best = Math.Min(best, Math.Sqrt(Math.Pow(a.Easting + t * de - e, 2) + Math.Pow(a.Northing + t * dn - n, 2)));
        }
        return best;
    }
}
