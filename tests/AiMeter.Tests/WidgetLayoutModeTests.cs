using AiMeter.Models;
using AiMeter.ViewModels;
using FluentAssertions;
using Xunit;

namespace AiMeter.Tests;

/// <summary>
/// Covers the pure layout-mode cycle behind <c>ToggleLayout</c>, including the
/// Deskband-skipping behavior on OSes that can't host it.
/// </summary>
public class WidgetLayoutModeTests
{
    [Fact]
    public void NextLayoutMode_cycles_Compact_to_Taskbar()
    {
        WidgetViewModel.NextLayoutMode(WidgetLayoutMode.Compact, deskbandSupported: true)
            .Should().Be(WidgetLayoutMode.Taskbar);
    }

    [Fact]
    public void NextLayoutMode_cycles_Taskbar_to_Deskband_when_supported()
    {
        WidgetViewModel.NextLayoutMode(WidgetLayoutMode.Taskbar, deskbandSupported: true)
            .Should().Be(WidgetLayoutMode.Deskband);
    }

    [Fact]
    public void NextLayoutMode_cycles_Taskbar_to_Compact_when_deskband_unsupported()
    {
        WidgetViewModel.NextLayoutMode(WidgetLayoutMode.Taskbar, deskbandSupported: false)
            .Should().Be(WidgetLayoutMode.Compact);
    }

    [Fact]
    public void NextLayoutMode_cycles_Deskband_to_Compact()
    {
        WidgetViewModel.NextLayoutMode(WidgetLayoutMode.Deskband, deskbandSupported: true)
            .Should().Be(WidgetLayoutMode.Compact);
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(false, true, false)]
    public void IsDeskbandAvailable_gates_on_os_support_and_latch(bool osSupported, bool latched, bool expected)
    {
        WidgetViewModel.IsDeskbandAvailable(osSupported, latched).Should().Be(expected);
    }

    [Fact]
    public void NextLayoutMode_cycles_Taskbar_to_Compact_when_deskband_is_latched()
    {
        var available = WidgetViewModel.IsDeskbandAvailable(osSupported: true, latched: true);

        WidgetViewModel.NextLayoutMode(WidgetLayoutMode.Taskbar, available)
            .Should().Be(WidgetLayoutMode.Compact);
    }
}
