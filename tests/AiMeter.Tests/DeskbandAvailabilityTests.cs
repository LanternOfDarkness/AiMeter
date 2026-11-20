using System;
using AiMeter.Managers;
using AiMeter.Models;
using AiMeter.Tests.Fakes;
using FluentAssertions;
using Xunit;

namespace AiMeter.Tests;

/// <summary>
/// Covers the single availability source: it must follow the primary taskbar edge, honour the
/// session latch and relay edge-service changes to its own subscribers.
/// </summary>
public class DeskbandAvailabilityTests
{
    [Fact]
    public void IsAvailable_follows_the_primary_edge()
    {
        var edgeService = new FakeTaskbarEdgeService { PrimaryEdge = TaskbarEdge.Bottom };
        var settings = new FakeSettingsManager();
        var availability = new DeskbandAvailability(edgeService, settings);

        availability.IsAvailable.Should().Be(settings.Current.IsDeskbandSupported);

        edgeService.PrimaryEdge = TaskbarEdge.Left;

        availability.IsAvailable.Should().BeFalse();
    }

    [Fact]
    public void MarkUnavailable_latches_and_raises_Changed_once()
    {
        var edgeService = new FakeTaskbarEdgeService { PrimaryEdge = TaskbarEdge.Bottom };
        var availability = new DeskbandAvailability(edgeService, new FakeSettingsManager());
        var raised = 0;
        availability.Changed += (s, e) => raised++;

        availability.MarkUnavailable();

        availability.IsLatched.Should().BeTrue();
        availability.IsAvailable.Should().BeFalse();
        raised.Should().Be(1);
    }

    [Fact]
    public void MarkUnavailable_is_idempotent_and_does_not_raise_again()
    {
        var availability = new DeskbandAvailability(new FakeTaskbarEdgeService(), new FakeSettingsManager());
        availability.MarkUnavailable();
        var raised = 0;
        availability.Changed += (s, e) => raised++;

        availability.MarkUnavailable();

        raised.Should().Be(0);
    }

    [Fact]
    public void Edge_service_Changed_is_relayed()
    {
        var edgeService = new FakeTaskbarEdgeService();
        var availability = new DeskbandAvailability(edgeService, new FakeSettingsManager());
        var raised = 0;
        availability.Changed += (s, e) => raised++;

        edgeService.RaiseChanged();

        raised.Should().Be(1);
    }
}
