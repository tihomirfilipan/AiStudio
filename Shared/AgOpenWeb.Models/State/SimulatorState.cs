// AgOpenWeb
// Copyright (C) 2024-2026 AgOpenWeb Contributors
// SPDX-License-Identifier: Apache-2.0

namespace AgOpenWeb.Models.State;

/// <summary>
/// Simulator-panel mirror for the web-UI projector (Phase 6). These values are owned
/// by the MainViewModel (the IsSimulatorEnabled / SimulatorSteerAngle / SimulatorSpeedKph
/// / SimulatorTimes setters); they are mirrored here in lockstep so the View-free
/// projector can read the simulator readouts without reaching into the ViewModel.
/// (Projection pattern: the VM pushes, state mirrors, the projector reads.)
/// </summary>
public sealed class SimulatorState
{
    /// <summary>Simulator is the active GPS source.</summary>
    public bool IsEnabled { get; set; }

    /// <summary>Steering angle in degrees (slider value, −40..40, 0.5° steps).</summary>
    public double SteerAngle { get; set; }

    /// <summary>The set speed in kph.</summary>
    public double SpeedKph { get; set; }

    /// <summary>How many times faster the simulated time runs: 1, 10 or 50 (for testing large fields).</summary>
    public int Times { get; set; } = 1;

    /// <summary>The operator's bench test: the simulator moves the real steering
    /// (MainViewModel.IsSimulatorDrivingSteering). Off, the steer module is not asked to steer
    /// and the wheels that follow AutoSteer are the simulator's.</summary>
    public bool SteersModule { get; set; }
}
