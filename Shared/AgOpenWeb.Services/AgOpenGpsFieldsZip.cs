// AgOpenWeb
// Copyright (C) 2024-2026 AgOpenWeb Contributors
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace AgOpenWeb.Services;

/// <summary>
/// Copies fields out of a zip of an AgOpenGPS Fields folder (or of one field) into this app's
/// Fields folder. A field that is here already stays as it is. The files are imported when the
/// field is opened (FieldService.LoadField).
/// </summary>
public static class AgOpenGpsFieldsZip
{
    private const long MaxFieldBytes = 200L * 1024 * 1024;

    // What the import reads. Work done (Sections.txt) stays behind: the largest file, not used here.
    private static readonly HashSet<string> Wanted = new(StringComparer.OrdinalIgnoreCase)
    {
        "Field.txt", "Boundary.txt", "Headland.txt", "Headlines.txt", "TrackLines.txt", "ABLines.txt",
        "Flags.txt", "RecPath.txt", "BackPic.txt", "BackPic.png",
    };

    public static (int Added, int Kept) Extract(Stream zip, string fieldsRoot)
    {
        using var archive = new ZipArchive(zip, ZipArchiveMode.Read);
        int added = 0, kept = 0;
        foreach (var folder in archive.Entries.GroupBy(e => FolderOf(e.FullName)))
        {
            if (!folder.Any(e => e.Name.Equals("Field.txt", StringComparison.OrdinalIgnoreCase))) continue;
            var name = SafeName(folder.Key.Split('/')[^1]);
            if (name.Length == 0) continue;
            var target = Path.Combine(fieldsRoot, name);
            if (Directory.Exists(target)) { kept++; continue; }

            var files = folder.Where(e => Wanted.Contains(e.Name) || e.Name.EndsWith(".rec", StringComparison.OrdinalIgnoreCase)).ToList();
            if (files.Sum(e => e.Length) > MaxFieldBytes) continue;
            // Under another name until complete: a field half copied is not listed as one.
            var partly = target + ".part";
            if (Directory.Exists(partly)) Directory.Delete(partly, true);
            Directory.CreateDirectory(partly);
            foreach (var file in files)
                file.ExtractToFile(Path.Combine(partly, SafeName(file.Name)), overwrite: true);
            Directory.Move(partly, target);
            added++;
        }
        return (added, kept);
    }

    private static string FolderOf(string entry)
    {
        var path = entry.Replace('\\', '/');
        int slash = path.LastIndexOf('/');
        return slash < 0 ? "" : path[..slash];
    }

    private static string SafeName(string name)
    {
        var bad = Path.GetInvalidFileNameChars().Concat("/\\:*?\"<>|").ToHashSet();
        return new string(name.Where(c => !bad.Contains(c)).ToArray()).Trim().TrimStart('.').Trim();
    }
}
