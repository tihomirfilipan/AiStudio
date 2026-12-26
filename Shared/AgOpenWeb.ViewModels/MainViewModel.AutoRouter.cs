// AgOpenWeb
// Copyright (C) 2024-2026 AgOpenWeb Contributors
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AgOpenWeb.Models.Track;
using AgOpenWeb.Services;
using AgOpenWeb.Services.GeoJson;
using AgOpenWeb.Services.PathPlanning;
using Microsoft.Extensions.Logging;

namespace AgOpenWeb.ViewModels;

/// <summary>
/// The AutoRouter (wwwroot/autorouter/AutoRouter.html): its plan becomes the recorded path in use
/// and its headland lines the tracks uvratina1, uvratina2 ... Also what a plan needs while it is
/// driven: the forward / reverse hint, and the simulator driving it by itself.
/// </summary>
public partial class MainViewModel
{
    public const string AutoRouterPathName = "AutoRouter";
    private const int MaxPlanLength = 32 * 1024 * 1024;

    private StringBuilder? _planParts;
    private RouteProgress? _routeProgress;
    private bool _simulatorDrivesRoute;

    /// <summary>The plan comes in parts, as one command holds 1 MB at most.</summary>
    public void ReceiveAutoRouterPlan(string command, string arg)
    {
        switch (command)
        {
            case "autorouter.begin":
                _planParts = new StringBuilder();
                return;
            case "autorouter.part":
                if (_planParts == null) return;
                if (_planParts.Length + arg.Length > MaxPlanLength) { _planParts = null; return; }
                _planParts.Append(arg);
                return;
            case "autorouter.apply":
                var text = _planParts?.ToString();
                _planParts = null;
                if (string.IsNullOrEmpty(text)) { ReportFailure("The plan did not arrive whole, send it again"); return; }
                ApplyAutoRouterPlan(text, arg);
                return;
            case "autorouter.turn":
                var turned = _planParts?.ToString();
                _planParts = null;
                ApplyTurnedPlan(turned ?? "", arg);
                return;
        }
    }

    // fieldName: the field the plan was made for; another one may have been opened meanwhile
    private void ApplyAutoRouterPlan(string json, string fieldName)
    {
        var field = _fieldService.ActiveField;
        if (field == null || field.Name != fieldName) { ReportFailure("The plan is for another field"); return; }
        if (RefusedWhilePlaying()) return;

        // Read with the readers of the AgOpenGPS files; the field is not touched before all is fine.
        var dir = Path.Combine(Path.GetTempPath(), "AutoRouter_" + Guid.NewGuid().ToString("N"));
        try
        {
            using var plan = JsonDocument.Parse(json);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, RecPathFileService.FileName), plan.RootElement.GetProperty("recPath").GetString());
            var points = RecPathFileService.LoadRecPathPoints(dir);
            if (points == null || points.Count < 5) throw new InvalidDataException("no path");
            var tracksText = plan.RootElement.TryGetProperty("tracks", out var t) ? t.GetString() : null;
            var tracks = new System.Collections.Generic.List<Track>();
            if (!string.IsNullOrEmpty(tracksText))
            {
                File.WriteAllText(Path.Combine(dir, "TrackLines.txt"), tracksText);
                tracks = TrackFilesService.Load(dir);
            }

            GeoJsonFieldService.SaveCurrentRecordedPath(field.DirectoryPath, points);
            GeoJsonFieldService.SaveRecordedPath(field.DirectoryPath, AutoRouterPathName, points);

            // Headland lines of an earlier plan are replaced, all other tracks stay.
            foreach (var old in SavedTracks.Where(s => IsHeadlandLineName(s.Name)).ToList())
                SavedTracks.Remove(old);
            foreach (var track in tracks) { track.IsActive = false; AddSavedTrack(track); }
            SaveTracksToFile();

            // The plan switches the sections: the headland must not switch them off.
            ConfigStore.Tool.IsHeadlandSectionControl = false;

            State.RecordedPath.ResumeState = 0;
            ResumeModeLabel = "Start";
            SwitchLineOff();
            LoadRecPathForPlayback();
            StatusMessage = "AutoRouter plan ready";
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[AutoRouter] plan not taken over");
            ReportFailure("The plan could not be taken over: " + ex.Message);
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
            catch (IOException ex) { _logger.LogDebug(ex, "[AutoRouter] temporary folder"); }
        }
    }

    private static bool IsHeadlandLineName(string? name) => name != null && Regex.IsMatch(name, @"^uvratina\d+$");

    private static string DriveHintNow(RouteProgress p)
    {
        var left = p.DistanceToTurnround(15);
        if (!p.IsReverse && left == null) return "";
        var hint = p.IsReverse ? "rev" : "fwd";
        return left is { } m ? FormattableString.Invariant($"{hint}:{Math.Round(m):0}") : hint;
    }

    // The simulator has no driver: it starts by itself, keeps the speed of the plan and changes
    // direction. On a tractor AutoSteer stays the operator's button.
    private void StartSimulatorOnRoute()
    {
        _simulatorDrivesRoute = IsSimulatorEnabled;
        if (!_simulatorDrivesRoute) return;
        if (SimulatorSpeedKph <= 0) SimulatorSpeedKph = 8;
        if (!IsAutoSteerEngaged) ToggleAutoSteerCommand?.Execute(null);
    }

    private void DriveSimulatorOnRoute(double planSpeed)
    {
        // A stop by hand stays a stop.
        if (!_simulatorDrivesRoute || !IsSimulatorEnabled || SimulatorSpeedKph == 0 || planSpeed == 0) return;
        if (Math.Abs(SimulatorSpeedKph - planSpeed) > 0.01) SimulatorSpeedKph = planSpeed;
    }

    private void StopSimulatorOnRoute()
    {
        if (_simulatorDrivesRoute && IsSimulatorEnabled) SimulatorSpeedKph = 0;
        _simulatorDrivesRoute = false;
    }
}
