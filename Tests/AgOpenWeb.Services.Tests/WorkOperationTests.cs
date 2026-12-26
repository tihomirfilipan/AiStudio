// AgOpenWeb
// Copyright (C) 2024-2026 AgOpenWeb Contributors
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using AgOpenWeb.Services.Interfaces;
using NSubstitute;
using NUnit.Framework;

namespace AgOpenWeb.Services.Tests;

/// <summary>The work being done: kept over a restart, with the job, and the colour of the coverage.</summary>
[TestFixture]
public class WorkOperationTests
{
    private const string Spraying = "{\"name\":\"Prskanje - Soja\",\"note\":\"Corum, 2 l/ha\",\"color\":\"#c850dc\",\"save\":true}";
    private string _root = null!;
    private JobService _jobs = null!;
    private ICoverageMapService _coverage = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "operation_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_root, "Fields", "F"));
        _jobs = new JobService(() => Path.Combine(_root, "Fields"));
        _coverage = Substitute.For<ICoverageMapService>();
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_root, true);

    private WorkOperation Create() => new(Path.Combine(_root, "operation.json"), _jobs, _coverage);

    [Test]
    public void ItIsKeptWithTheOpenJob_NotesTypedByHandStay()
    {
        var operation = Create();
        var job = _jobs.CreateJob("F", "", "");
        Assert.That(operation.Set(Spraying), Is.True);
        Assert.That(_jobs.GetJob("F", job.TaskName)!.WorkType, Is.EqualTo("Prskanje - Soja"));
        Assert.That(_jobs.GetJob("F", job.TaskName)!.Notes, Is.EqualTo("Corum, 2 l/ha"));

        operation.Set(Spraying.Replace("2 l/ha", "3 l/ha"));
        Assert.That(_jobs.GetJob("F", job.TaskName)!.Notes, Is.EqualTo("Corum, 3 l/ha"));

        var typed = _jobs.CreateJob("F", "", "by hand");
        Assert.That(_jobs.GetJob("F", typed.TaskName)!.WorkType, Is.EqualTo("Prskanje - Soja"), "a new job takes it over");
        Assert.That(_jobs.GetJob("F", typed.TaskName)!.Notes, Is.EqualTo("by hand"));
    }

    [Test]
    public void NotSavedWithTheJobWhenSwitchedOff()
    {
        var operation = Create();
        var job = _jobs.CreateJob("F", "", "");
        operation.Set(Spraying.Replace("true", "false"));
        Assert.That(_jobs.GetJob("F", job.TaskName)!.WorkType, Is.Empty);
    }

    [Test]
    public void ItIsThereAfterARestart_WithItsColour()
    {
        Create().Set(Spraying);
        _coverage.OperationColor = null;
        Assert.That(Create().Json, Is.EqualTo(Spraying));
        Assert.That(_coverage.OperationColor, Is.EqualTo(0xc850dcu));
    }

    [TestCase("[]")]
    [TestCase("{")]
    public void WhatIsNoOperationIsRefused(string json) => Assert.That(Create().Set(json), Is.False);
}
