using AiMeter.Models;
using AiMeter.ViewModels;
using FluentAssertions;
using Xunit;

namespace AiMeter.Tests;

/// <summary>
/// Covers the pure saved-position decision behind <c>PersistPosition</c>: which config field
/// each layout mode and taskbar edge writes, and which fields it leaves untouched.
/// </summary>
public class WidgetPositionPersistenceTests
{
    [Fact]
    public void Taskbar_with_left_edge_saves_only_the_dock_offset()
    {
        var (widgetLeft, widgetTop, taskbarDockTop) =
            WidgetViewModel.ResolvePersistedPosition(WidgetLayoutMode.Taskbar, TaskbarEdge.Left, 120, 340);

        widgetLeft.Should().BeNull();
        widgetTop.Should().BeNull();
        taskbarDockTop.Should().Be(340);
    }

    [Fact]
    public void Taskbar_with_right_edge_saves_only_the_dock_offset()
    {
        var (widgetLeft, widgetTop, taskbarDockTop) =
            WidgetViewModel.ResolvePersistedPosition(WidgetLayoutMode.Taskbar, TaskbarEdge.Right, 120, 340);

        widgetLeft.Should().BeNull();
        widgetTop.Should().BeNull();
        taskbarDockTop.Should().Be(340);
    }

    [Fact]
    public void Taskbar_with_bottom_edge_saves_only_the_left_coordinate()
    {
        var (widgetLeft, widgetTop, taskbarDockTop) =
            WidgetViewModel.ResolvePersistedPosition(WidgetLayoutMode.Taskbar, TaskbarEdge.Bottom, 120, 340);

        widgetLeft.Should().Be(120);
        widgetTop.Should().BeNull();
        taskbarDockTop.Should().BeNull();
    }

    [Fact]
    public void Taskbar_with_top_edge_saves_only_the_left_coordinate()
    {
        var (widgetLeft, widgetTop, taskbarDockTop) =
            WidgetViewModel.ResolvePersistedPosition(WidgetLayoutMode.Taskbar, TaskbarEdge.Top, 120, 340);

        widgetLeft.Should().Be(120);
        widgetTop.Should().BeNull();
        taskbarDockTop.Should().BeNull();
    }

    [Fact]
    public void Compact_saves_both_window_coordinates()
    {
        var (widgetLeft, widgetTop, taskbarDockTop) =
            WidgetViewModel.ResolvePersistedPosition(WidgetLayoutMode.Compact, TaskbarEdge.Bottom, 120, 340);

        widgetLeft.Should().Be(120);
        widgetTop.Should().Be(340);
        taskbarDockTop.Should().BeNull();
    }

    [Fact]
    public void Deskband_saves_both_window_coordinates()
    {
        var (widgetLeft, widgetTop, taskbarDockTop) =
            WidgetViewModel.ResolvePersistedPosition(WidgetLayoutMode.Deskband, TaskbarEdge.Left, 120, 340);

        widgetLeft.Should().Be(120);
        widgetTop.Should().Be(340);
        taskbarDockTop.Should().BeNull();
    }
}
