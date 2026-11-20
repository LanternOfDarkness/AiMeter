using System;
using System.Windows;
using AiMeter.Managers;
using AiMeter.Models;

namespace AiMeter.Tests.Fakes;

public sealed class FakeTaskbarEdgeService : ITaskbarEdgeService
{
    public TaskbarEdge PrimaryEdge { get; set; } = TaskbarEdge.Bottom;

    public (TaskbarEdge Edge, double Thickness) DetectForMonitor(Rect monitor, Rect work)
        => (PrimaryEdge, 40);

    public event EventHandler? Changed;

    public void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
