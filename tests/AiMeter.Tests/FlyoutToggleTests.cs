using System;
using AiMeter.Windowing;
using FluentAssertions;
using Xunit;

namespace AiMeter.Tests;

public class FlyoutToggleTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Opens_when_the_flyout_was_never_hidden()
    {
        FlyoutToggle.ShouldOpen(null, Now).Should().BeTrue();
    }

    [Fact]
    public void Suppresses_a_click_inside_the_default_guard()
    {
        FlyoutToggle.ShouldOpen(Now.AddMilliseconds(-299), Now).Should().BeFalse();
    }

    [Fact]
    public void Opens_once_the_default_guard_has_elapsed()
    {
        FlyoutToggle.ShouldOpen(Now.AddMilliseconds(-300), Now).Should().BeTrue();
    }

    [Fact]
    public void Opens_after_the_guard_when_the_hide_was_long_ago()
    {
        FlyoutToggle.ShouldOpen(Now.AddMinutes(-5), Now).Should().BeTrue();
    }

    [Fact]
    public void Honors_a_custom_guard()
    {
        var lastHidden = Now.AddMilliseconds(-600);

        FlyoutToggle.ShouldOpen(lastHidden, Now, TimeSpan.FromSeconds(1)).Should().BeFalse();
        FlyoutToggle.ShouldOpen(lastHidden, Now, TimeSpan.FromMilliseconds(500)).Should().BeTrue();
    }
}
