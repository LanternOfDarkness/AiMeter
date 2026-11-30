using AiMeter.Managers;
using AiMeter.Models;
using FluentAssertions;
using Xunit;

namespace AiMeter.Tests;

public class WidgetPresentationTests
{
    [Theory]
    [InlineData(WidgetLayoutMode.Compact)]
    [InlineData(WidgetLayoutMode.Taskbar)]
    public void Visible_non_deskband_shows_only_the_floating_widget(WidgetLayoutMode mode)
    {
        WidgetPresentation.ShouldShowFloating(mode, widgetVisible: true).Should().BeTrue();
        WidgetPresentation.ShouldAttachDeskband(mode, widgetVisible: true).Should().BeFalse();
    }

    [Fact]
    public void Visible_deskband_attaches_only_the_deskband()
    {
        WidgetPresentation.ShouldShowFloating(WidgetLayoutMode.Deskband, widgetVisible: true).Should().BeFalse();
        WidgetPresentation.ShouldAttachDeskband(WidgetLayoutMode.Deskband, widgetVisible: true).Should().BeTrue();
    }

    [Theory]
    [InlineData(WidgetLayoutMode.Compact)]
    [InlineData(WidgetLayoutMode.Taskbar)]
    [InlineData(WidgetLayoutMode.Deskband)]
    public void Hidden_shows_neither_representation(WidgetLayoutMode mode)
    {
        WidgetPresentation.ShouldShowFloating(mode, widgetVisible: false).Should().BeFalse();
        WidgetPresentation.ShouldAttachDeskband(mode, widgetVisible: false).Should().BeFalse();
    }
}
