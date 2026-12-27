// AgOpenWeb
// Copyright (C) 2024-2026 AgOpenWeb Contributors
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using AgOpenWeb.Models.Track;
using AgOpenWeb.Services;
using AgOpenWeb.Services.PathPlanning;
using Microsoft.Extensions.Logging;

namespace AgOpenWeb.ViewModels;

/// <summary>
/// The numbered passes of the plan (RoutePasses): which there are, driving from a chosen one, and
/// taking over the plan the AutoRouter made again to begin with it.
/// </summary>
public partial class MainViewModel
{
    private (System.Collections.Generic.List<RecPathPoint>? List, int Count, RoutePasses Passes)? _planPasses;
    private bool _workDriven;

    /// <summary>The passes of the recorded path in use.</summary>
    public RoutePasses PlanPasses
    {
        get
        {
            var points = State.RecordedPath.RecordedPoints;
            if (_planPasses is { } known && ReferenceEquals(known.List, points) && known.Count == points.Count) return known.Passes;
            var passes = new RoutePasses(points.ToArray());
            _planPasses = (points, points.Count, passes);
            return passes;
        }
    }

    /// <summary>The place on the plan: where it is driven, or where it would start.</summary>
    public int PlanIndex => State.RecordedPath switch
    {
        { IsFollowingRecPath: true } r => r.CurrentPositionIndex,
        { IsFollowingDubinsToPath: true } r => r.StartPathIndex,
        _ => 0,
    };

    private RouteStart? PlanStart(int pass) => PlanPasses.StartFor(pass, State.RecordedPath.ResumeState,
        State.Vehicle.Easting, State.Vehicle.Northing, State.Vehicle.Heading * Math.PI / 180.0,
        ConfigStore.ActualToolWidth, ConfigStore.Guidance.UTurnRadius, _coverageMapService.IsPointCovered);

    /// <summary>For the web client, before Drive (pass 0) or a pass chosen by its number: the pass
    /// and point the drive starts at, and whether the AutoRouter has to make the plan again. Pass -1:
    /// the plan begun at the other end of its first pass, which the client keeps ready.</summary>
    public string DescribePlanStart(int pass)
    {
        var points = State.RecordedPath.RecordedPoints;
        if (points.Count < 5) return "{}";
        var start = pass < 0 ? PlanPasses.OtherStart() : PlanStart(pass);
        int index = Math.Clamp(start?.Index ?? GetResumeStartIndex(), 0, points.Count - 1);
        var at = points[index];
        int number = start?.Pass ?? 0;
        if (start == null)
        {
            var runs = PlanPasses.Runs;
            for (int i = 0, k = 0; i < runs.Count && number == 0; i++)
            {
                if (runs[i].IsHeadland) continue;
                k++;
                if (runs[i].End >= index) number = k;
            }
        }
        return JsonSerializer.Serialize(new
        {
            pass = number,
            byPass = start != null,
            replan = start?.Replan ?? false,
            // Drive with every pass worked: not started. A pass chosen by its number is driven anyway.
            finished = pass == 0 && (IsPlanFinished(0) || (start == null && IsPlanFinished(index))),
            e = at.Easting,
            n = at.Northing,
            h = start?.Replan == true ? start.Heading : at.Heading,
            from = start == null ? null : new
            {
                e = start.MiddleE,
                n = start.MiddleN,
                h = start.Heading,
                done = (start.Done ?? Array.Empty<(double, double)>()).Select(d => new { e = d.Item1, n = d.Item2 }),
            },
        });
    }

    /// <summary>Drives the plan as it is from this pass on.</summary>
    public void DriveFromPass(int pass)
    {
        var passes = PlanPasses;
        int run = passes.RunOf(pass);
        if (run >= 0) DriveFromPoint(passes.PlaceOn(passes.Runs[run], State.Vehicle.Easting, State.Vehicle.Northing,
            State.Vehicle.Heading * Math.PI / 180.0, ConfigStore.Guidance.UTurnRadius));
    }

    private void DriveFromPoint(int index)
    {
        if (State.RecordedPath.IsDrivingRecordedPath) StopDrivingRecordedPath();
        if (!StartDrivingRecordedPath(index)) ReportFailure("Cannot start playback (need at least 5 points)");
    }

    // The plan made again, {recPath, pass, e, n, h}: taken only when it has the same passes.
    private void ApplyTurnedPlan(string json, string fieldName)
    {
        var field = _fieldService.ActiveField;
        if (field == null || field.Name != fieldName) { ReportFailure("The plan is for another field"); return; }
        if (RefusedWhilePlaying()) return;
        var dir = Path.Combine(Path.GetTempPath(), "AutoRouter_" + Guid.NewGuid().ToString("N"));
        int pass = 0;
        try
        {
            using var plan = JsonDocument.Parse(json);
            var root = plan.RootElement;
            pass = root.GetProperty("pass").GetInt32();
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, RecPathFileService.FileName), root.GetProperty("recPath").GetString());
            var points = RecPathFileService.LoadRecPathPoints(dir);
            var old = State.RecordedPath.RecordedPoints;
            if (points == null || points.Count < 5 || !RoutePasses.IsSameWork(old, points, Math.Max(0.5, ConfigStore.ActualToolWidth * 0.2)))
                throw new InvalidDataException("other passes");
            var passes = new RoutePasses(points);
            double heading = root.GetProperty("h").GetDouble();
            int run = passes.FindRun(root.GetProperty("e").GetDouble(), root.GetProperty("n").GetDouble(), heading);
            if (run < 0) throw new InvalidDataException("the pass is not in it");

            Services.GeoJson.GeoJsonFieldService.SaveCurrentRecordedPath(field.DirectoryPath, points);
            State.RecordedPath.RecordedPoints = points;
            State.RecordedPath.CurrentPositionIndex = 0;
            UpdateRecordedPathDisplayOnMap();
            DriveFromPoint(passes.PlaceOn(passes.Runs[run], State.Vehicle.Easting, State.Vehicle.Northing,
                State.Vehicle.Heading * Math.PI / 180.0, ConfigStore.Guidance.UTurnRadius));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[AutoRouter] plan not turned round");
            ReportFailure("The plan could not be made again, it is driven as it is");
            if (pass > 0) DriveFromPass(pass);
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
            catch (IOException ex) { _logger.LogDebug(ex, "[AutoRouter] temporary folder"); }
        }
    }

    // Drive with nothing left to work: not started. A pass chosen by its number is driven anyway.
    private bool IsPlanFinished(int from) => PlanPasses.IsPlan && PlanPasses.Runs.Count > 0
        && PlanPasses.IsRestWorked(from, _coverageMapService.IsPointCovered);

    // At the end of a pass: nothing left on the rest of the plan ends the drive.
    private bool EndsWithAllWorked(int index, bool working)
    {
        bool passEnded = _workDriven && !working;
        _workDriven = working;
        if (!passEnded || !IsPlanFinished(index)) return false;
        StopDrivingRecordedPath();
        ReportFailure("All passes are worked, the drive is finished");
        GoOnWithHeadland();
        return true;
    }
}
