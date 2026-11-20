using System;
using AiMeter.Models;
using AiMeter.Windowing;
using FluentAssertions;
using Xunit;

namespace AiMeter.Tests;

public partial class ScreenMathTests
{
    // A 1920x1080 work area with origin at (0,0) in the common (100% DPI) case.
    private const double Left = 0;
    private const double Top = 0;
    private const double Width = 1920;
    private const double Height = 1080;

    [Fact]
    public void ClampToBounds_leaves_a_fully_on_screen_position_unchanged()
    {
        var (left, top) = ScreenMath.ClampToBounds(100, 100, 200, 200, Left, Top, Width, Height);

        left.Should().Be(100);
        top.Should().Be(100);
    }

    [Fact]
    public void ClampToBounds_pulls_a_window_back_that_exceeds_the_right_edge()
    {
        var (left, top) = ScreenMath.ClampToBounds(1900, 400, 200, 200, Left, Top, Width, Height);

        left.Should().Be(Width - 200, "the window's right edge must not leave the work area");
        top.Should().Be(400);
    }

    [Fact]
    public void ClampToBounds_pulls_a_window_back_that_exceeds_the_bottom_edge()
    {
        var (left, top) = ScreenMath.ClampToBounds(400, 1000, 200, 200, Left, Top, Width, Height);

        left.Should().Be(400);
        top.Should().Be(Height - 200, "the window's bottom edge must not leave the work area");
    }

    [Fact]
    public void ClampToBounds_pulls_a_window_back_above_and_left_of_the_work_area()
    {
        var (left, top) = ScreenMath.ClampToBounds(-50, -50, 200, 200, Left, Top, Width, Height);

        left.Should().Be(Left);
        top.Should().Be(Top);
    }

    [Fact]
    public void ClampToBounds_pins_top_left_to_origin_when_window_is_larger_than_the_work_area()
    {
        var (left, top) = ScreenMath.ClampToBounds(50, 50, 3000, 3000, Left, Top, Width, Height);

        left.Should().Be(Left, "keep the top-left corner visible when the widget can't fully fit");
        top.Should().Be(Top);
    }

    [Fact]
    public void ClampToBounds_clamps_relative_to_a_secondary_monitor_whose_origin_is_not_zero()
    {
        // Secondary monitor to the right of the primary, e.g. origin (1920, 0).
        var (left, top) = ScreenMath.ClampToBounds(3700, 1000, 200, 200, 1920, 0, 1920, 1080);

        left.Should().Be(1920 + 1920 - 200, "clamp against the window's own monitor, not the primary");
        top.Should().Be(1080 - 200);
    }
}
public partial class ScreenMathTests
{
    [Fact]
    public void DetectTaskbarEdge_finds_a_bottom_taskbar()
    {
        var (edge, thickness) = ScreenMath.DetectTaskbarEdge(
            Left, Top, Width, Height, Left, Top, Width, Height - 40);

        edge.Should().Be(TaskbarEdge.Bottom);
        thickness.Should().Be(40);
    }

    [Fact]
    public void DetectTaskbarEdge_finds_a_top_taskbar()
    {
        var (edge, thickness) = ScreenMath.DetectTaskbarEdge(
            Left, Top, Width, Height, Left, Top + 30, Width, Height - 30);

        edge.Should().Be(TaskbarEdge.Top);
        thickness.Should().Be(30);
    }

    [Fact]
    public void DetectTaskbarEdge_finds_a_left_taskbar()
    {
        var (edge, thickness) = ScreenMath.DetectTaskbarEdge(
            Left, Top, Width, Height, Left + 60, Top, Width - 60, Height);

        edge.Should().Be(TaskbarEdge.Left);
        thickness.Should().Be(60);
    }

    [Fact]
    public void DetectTaskbarEdge_finds_a_right_taskbar()
    {
        var (edge, thickness) = ScreenMath.DetectTaskbarEdge(
            Left, Top, Width, Height, Left, Top, Width - 60, Height);

        edge.Should().Be(TaskbarEdge.Right);
        thickness.Should().Be(60);
    }

    [Fact]
    public void DetectTaskbarEdge_falls_back_to_bottom_when_the_taskbar_auto_hides()
    {
        var (edge, thickness) = ScreenMath.DetectTaskbarEdge(
            Left, Top, Width, Height, Left, Top, Width, Height);

        edge.Should().Be(TaskbarEdge.Bottom);
        thickness.Should().Be(ScreenMath.DefaultTaskbarThickness);
    }

    [Fact]
    public void DetectTaskbarEdge_ignores_sub_pixel_insets()
    {
        var (edge, thickness) = ScreenMath.DetectTaskbarEdge(
            Left, Top, Width, Height, Left + 0.25, Top, Width - 0.25, Height);

        edge.Should().Be(TaskbarEdge.Bottom);
        thickness.Should().Be(ScreenMath.DefaultTaskbarThickness);
    }

    [Fact]
    public void DetectTaskbarEdge_prefers_the_largest_inset_when_several_sides_are_inset()
    {
        var (edge, thickness) = ScreenMath.DetectTaskbarEdge(
            Left, Top, Width, Height, Left + 60, Top, Width - 60, Height - 40);

        edge.Should().Be(TaskbarEdge.Left, "the 60px left inset beats the 40px bottom inset");
        thickness.Should().Be(60);
    }

    [Fact]
    public void DetectTaskbarEdge_resolves_a_left_and_bottom_tie_to_bottom()
    {
        var (edge, thickness) = ScreenMath.DetectTaskbarEdge(
            Left, Top, Width, Height, Left + 40, Top, Width - 40, Height - 40);

        edge.Should().Be(TaskbarEdge.Bottom, "ties prefer bottom, then left, right and top");
        thickness.Should().Be(40);
    }

    [Fact]
    public void DetectTaskbarEdge_handles_a_monitor_with_a_negative_origin()
    {
        var (edge, thickness) = ScreenMath.DetectTaskbarEdge(
            -1920, Top, Width, Height, -1870, Top, Width - 50, Height);

        edge.Should().Be(TaskbarEdge.Left);
        thickness.Should().Be(50);
    }

    [Fact]
    public void DetectTaskbarEdge_finds_a_right_inset_only()
    {
        var (edge, thickness) = ScreenMath.DetectTaskbarEdge(
            Left, Top, Width, Height, Left, Top, Width - 50, Height);

        edge.Should().Be(TaskbarEdge.Right);
        thickness.Should().Be(50);
    }

    [Theory]
    [InlineData(TaskbarEdge.Bottom, 40, 40)]
    [InlineData(TaskbarEdge.Bottom, 10, 24)]
    [InlineData(TaskbarEdge.Top, 30, 30)]
    [InlineData(TaskbarEdge.Left, 300, 120)]
    [InlineData(TaskbarEdge.Left, 10, 48)]
    [InlineData(TaskbarEdge.Right, 60, 60)]
    public void ClampDockThickness_restricts_the_thickness_per_edge(
        TaskbarEdge edge, double thickness, double expected)
    {
        ScreenMath.ClampDockThickness(edge, thickness).Should().Be(expected);
    }

    [Fact]
    public void DockPosition_pins_a_bottom_taskbar_window_and_clamps_it_along_the_edge()
    {
        var (left, top) = ScreenMath.DockPosition(
            TaskbarEdge.Bottom, Left, Top, Width, Height, 200, 200, 5000);

        top.Should().Be(Height - 200);
        left.Should().Be(Width - 200, "the offset clamps so the window stays on screen");
    }

    [Fact]
    public void DockPosition_pins_a_top_taskbar_window_and_clamps_it_along_the_edge()
    {
        var (left, top) = ScreenMath.DockPosition(
            TaskbarEdge.Top, Left, Top, Width, Height, 200, 200, -50);

        top.Should().Be(Top);
        left.Should().Be(Left);
    }

    [Fact]
    public void DockPosition_pins_a_left_taskbar_window_and_clamps_it_along_the_edge()
    {
        var (left, top) = ScreenMath.DockPosition(
            TaskbarEdge.Left, Left, Top, Width, Height, 60, 200, 5000);

        left.Should().Be(Left);
        top.Should().Be(Height - 200);
    }

    [Fact]
    public void DockPosition_pins_a_right_taskbar_window_and_clamps_it_along_the_edge()
    {
        var (left, top) = ScreenMath.DockPosition(
            TaskbarEdge.Right, Left, Top, Width, Height, 60, 200, 400);

        left.Should().Be(Width - 60);
        top.Should().Be(400);
    }

    [Fact]
    public void DockPosition_clamps_the_offset_to_the_origin_when_the_window_is_larger_than_the_monitor()
    {
        var horizontal = ScreenMath.DockPosition(
            TaskbarEdge.Bottom, Left, Top, Width, Height, 3000, 3000, 400);
        var vertical = ScreenMath.DockPosition(
            TaskbarEdge.Left, Left, Top, Width, Height, 3000, 3000, 400);

        horizontal.Left.Should().Be(Left, "the along-edge offset clamps to the monitor origin");
        horizontal.Top.Should().Be(Height - 3000, "the window is pinned across the bottom edge and overflows upward");
        vertical.Left.Should().Be(Left);
        vertical.Top.Should().Be(Top, "the along-edge offset clamps to the monitor origin");
    }
}
