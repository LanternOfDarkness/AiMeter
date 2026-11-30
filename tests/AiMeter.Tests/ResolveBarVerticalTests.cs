using AiMeter.Models;
using AiMeter.ViewModels;
using FluentAssertions;
using Xunit;

namespace AiMeter.Tests;

/// <summary>
/// Covers the pure bar-orientation resolution: the forced settings apply in every mode, and
/// Auto preserves each existing mode/edge combination (Taskbar follows its dock across the
/// strip, Compact/Deskband align the bars with the taskbar axis).
/// </summary>
public class ResolveBarVerticalTests
{
    [Theory]
    [InlineData(WidgetLayoutMode.Compact, TaskbarEdge.Bottom)]
    [InlineData(WidgetLayoutMode.Compact, TaskbarEdge.Top)]
    [InlineData(WidgetLayoutMode.Compact, TaskbarEdge.Left)]
    [InlineData(WidgetLayoutMode.Compact, TaskbarEdge.Right)]
    [InlineData(WidgetLayoutMode.Taskbar, TaskbarEdge.Bottom)]
    [InlineData(WidgetLayoutMode.Taskbar, TaskbarEdge.Top)]
    [InlineData(WidgetLayoutMode.Taskbar, TaskbarEdge.Left)]
    [InlineData(WidgetLayoutMode.Taskbar, TaskbarEdge.Right)]
    [InlineData(WidgetLayoutMode.Deskband, TaskbarEdge.Bottom)]
    [InlineData(WidgetLayoutMode.Deskband, TaskbarEdge.Top)]
    [InlineData(WidgetLayoutMode.Deskband, TaskbarEdge.Left)]
    [InlineData(WidgetLayoutMode.Deskband, TaskbarEdge.Right)]
    public void Horizontal_forces_horizontal_in_every_mode_and_edge(WidgetLayoutMode mode, TaskbarEdge edge)
    {
        WidgetViewModel.ResolveBarVertical(BarOrientation.Horizontal, mode, edge).Should().BeFalse();
    }

    [Theory]
    [InlineData(WidgetLayoutMode.Compact, TaskbarEdge.Bottom)]
    [InlineData(WidgetLayoutMode.Compact, TaskbarEdge.Top)]
    [InlineData(WidgetLayoutMode.Compact, TaskbarEdge.Left)]
    [InlineData(WidgetLayoutMode.Compact, TaskbarEdge.Right)]
    [InlineData(WidgetLayoutMode.Taskbar, TaskbarEdge.Bottom)]
    [InlineData(WidgetLayoutMode.Taskbar, TaskbarEdge.Top)]
    [InlineData(WidgetLayoutMode.Taskbar, TaskbarEdge.Left)]
    [InlineData(WidgetLayoutMode.Taskbar, TaskbarEdge.Right)]
    [InlineData(WidgetLayoutMode.Deskband, TaskbarEdge.Bottom)]
    [InlineData(WidgetLayoutMode.Deskband, TaskbarEdge.Top)]
    [InlineData(WidgetLayoutMode.Deskband, TaskbarEdge.Left)]
    [InlineData(WidgetLayoutMode.Deskband, TaskbarEdge.Right)]
    public void Vertical_forces_vertical_in_every_mode_and_edge(WidgetLayoutMode mode, TaskbarEdge edge)
    {
        WidgetViewModel.ResolveBarVertical(BarOrientation.Vertical, mode, edge).Should().BeTrue();
    }

    [Theory]
    // Taskbar mode keeps today's across-the-strip geometry.
    [InlineData(WidgetLayoutMode.Taskbar, TaskbarEdge.Bottom, true)]
    [InlineData(WidgetLayoutMode.Taskbar, TaskbarEdge.Top, true)]
    [InlineData(WidgetLayoutMode.Taskbar, TaskbarEdge.Left, false)]
    [InlineData(WidgetLayoutMode.Taskbar, TaskbarEdge.Right, false)]
    // Compact and Deskband align the bars with the taskbar axis.
    [InlineData(WidgetLayoutMode.Compact, TaskbarEdge.Bottom, false)]
    [InlineData(WidgetLayoutMode.Compact, TaskbarEdge.Top, false)]
    [InlineData(WidgetLayoutMode.Compact, TaskbarEdge.Left, true)]
    [InlineData(WidgetLayoutMode.Compact, TaskbarEdge.Right, true)]
    [InlineData(WidgetLayoutMode.Deskband, TaskbarEdge.Bottom, false)]
    [InlineData(WidgetLayoutMode.Deskband, TaskbarEdge.Top, false)]
    [InlineData(WidgetLayoutMode.Deskband, TaskbarEdge.Left, true)]
    [InlineData(WidgetLayoutMode.Deskband, TaskbarEdge.Right, true)]
    public void Auto_follows_the_taskbar_per_mode(WidgetLayoutMode mode, TaskbarEdge edge, bool expected)
    {
        WidgetViewModel.ResolveBarVertical(BarOrientation.Auto, mode, edge).Should().Be(expected);
    }
}
