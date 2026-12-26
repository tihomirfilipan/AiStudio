// AgOpenWeb
// Copyright (C) 2024-2026 AgOpenWeb Contributors
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Globalization;
using System.IO;
using System.Text.Json;
using AgOpenWeb.Services.Interfaces;

namespace AgOpenWeb.Services;

/// <summary>
/// The work being done: fertilising, spraying or tillage, with the product and the rate. The page
/// keeps its choices here as JSON; read from them are "name" and "note" (kept with the job, unless
/// "save" is false) and "color" (#rrggbb, the colour of the coverage).
/// </summary>
public sealed class WorkOperation
{
    private const int MaxLength = 20000;
    private readonly string _file;
    private readonly IJobService _jobs;
    private readonly ICoverageMapService _coverage;
    private string _note = "";

    public WorkOperation(string file, IJobService jobs, ICoverageMapService coverage)
    {
        _file = file;
        _jobs = jobs;
        _coverage = coverage;
        try { if (File.Exists(file)) Take(File.ReadAllText(file)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { } // none chosen
        _jobs.ActiveJobChanged += (_, job) => { if (job is { WorkType.Length: 0 }) KeepWithJob(); };
    }

    /// <summary>The choices of the page, "{}" when none were made.</summary>
    public string Json { get; private set; } = "{}";

    /// <summary>Takes new choices, keeps them and writes them to the open job.</summary>
    public bool Set(string json)
    {
        if (json.Length > MaxLength) return false;
        try { Take(json); }
        catch (JsonException) { return false; }
        try { File.WriteAllText(_file, json); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        KeepWithJob();
        return true;
    }

    private void Take(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException("no object");
        Json = json;
        var color = Text("color");
        _coverage.OperationColor = color.Length == 7 && color[0] == '#'
            && uint.TryParse(color.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb) ? rgb : null;
    }

    private void KeepWithJob()
    {
        using var doc = JsonDocument.Parse(Json);
        if (doc.RootElement.TryGetProperty("save", out var save) && save.ValueKind == JsonValueKind.False) return;
        string name = Text("name"), note = Text("note");
        if (name.Length == 0) return;
        _jobs.RecordWork(name, note, _note);
        _note = note;
    }

    private string Text(string key)
    {
        using var doc = JsonDocument.Parse(Json);
        return doc.RootElement.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    }
}
