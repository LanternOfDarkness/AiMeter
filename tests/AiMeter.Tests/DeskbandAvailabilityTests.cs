using AiMeter.Managers;
using AiMeter.Tests.Fakes;
using FluentAssertions;
using Xunit;

namespace AiMeter.Tests;

/// <summary>
/// Covers the single availability source: it must follow OS support, honour the session latch
/// and relay latch changes to its own subscribers.
/// </summary>
public class DeskbandAvailabilityTests
{
    [Fact]
    public void IsAvailable_follows_os_support()
    {
        var settings = new FakeSettingsManager();
        var availability = new DeskbandAvailability(settings);

        availability.IsAvailable.Should().Be(settings.Current.IsDeskbandSupported);
    }

    [Fact]
    public void MarkUnavailable_latches_and_raises_Changed_once()
    {
        var availability = new DeskbandAvailability(new FakeSettingsManager());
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
        var availability = new DeskbandAvailability(new FakeSettingsManager());
        availability.MarkUnavailable();
        var raised = 0;
        availability.Changed += (s, e) => raised++;

        availability.MarkUnavailable();

        raised.Should().Be(0);
    }
}
