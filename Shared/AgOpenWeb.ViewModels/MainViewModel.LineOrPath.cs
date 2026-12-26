// AgOpenWeb
// Copyright (C) 2024-2026 AgOpenWeb Contributors
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Generic;
using System.Linq;
using AgOpenWeb.Models;
using AgOpenWeb.Models.Track;

namespace AgOpenWeb.ViewModels;

/// <summary>
/// The tractor is guided by a line or by a path, never by both: choosing one switches the other off.
/// </summary>
public partial class MainViewModel
{
    private string _lastLine = "";

    // A guidance line was chosen: the path is no longer in use (its file stays).
    private void SwitchPathOff()
    {
        if (State.RecordedPath.RecordedPoints.Count == 0 || IsRecordingPath || HasUnsavedRecordedPath) return;
        if (State.RecordedPath.IsDrivingRecordedPath) StopDrivingRecordedPath();
        State.RecordedPath.RecordedPoints = new List<RecPathPoint>();
        State.RecordedPath.CurrentPositionIndex = 0;
        _mapService.SetRecordedPaths(System.Array.Empty<Track>());
        _mapService.SetYouTurnPath(null);
        RecordedPathInfo = "No path loaded";
    }

    // A path was chosen: the guidance line is no longer in use (it stays saved).
    private void SwitchLineOff()
    {
        if (SelectedTrack == null) return;
        _lastLine = SelectedTrack.Name;
        StopAutoSteerForPlayback("path chosen");
        if (IsYouTurnEnabled) IsYouTurnEnabled = false;
        IsAutoTrackEnabled = false;
        SelectedTrack = null;
    }

    /// <summary>The path of the field instead of the guidance line.</summary>
    public void UsePath()
    {
        if (!IsFieldOpen) return;
        SwitchLineOff();
        LoadRecPathForPlayback();
        if (State.RecordedPath.RecordedPoints.Count < 2) ReportFailure("No path loaded");
    }

    /// <summary>The guidance line used last instead of the path; without one, the first that is no headland lap.</summary>
    public void UseLine()
    {
        var lines = SavedTracks.Where(t => t.IsVisible && t.IsGuidanceTrack).ToList();
        var line = lines.FirstOrDefault(t => t.Name == _lastLine) ?? lines.FirstOrDefault(t => !IsHeadlandLineName(t.Name)) ?? lines.FirstOrDefault();
        if (line == null) { ReportFailure("No visible tracks"); return; }
        SelectedTrack = line;
        StatusMessage = $"Active track: {line.Name}";
    }
}
