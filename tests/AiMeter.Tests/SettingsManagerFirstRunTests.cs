using System;
using System.IO;
using AiMeter.Managers;
using FluentAssertions;
using Xunit;

namespace AiMeter.Tests;

public sealed class SettingsManagerFirstRunTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"aimeter-settings-{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        if (File.Exists(_path)) File.Delete(_path);
    }

    [Fact]
    public void Missing_file_marks_onboarding_incomplete_and_writes_nothing()
    {
        var manager = new SettingsManager(_path);

        manager.Current.OnboardingCompleted.Should().BeFalse();
        File.Exists(_path).Should().BeFalse("the wizard persists the first settings file on Finish");
    }

    [Fact]
    public void Existing_file_without_the_key_counts_as_completed()
    {
        File.WriteAllText(_path, "{}");

        var manager = new SettingsManager(_path);

        manager.Current.OnboardingCompleted.Should().BeTrue("a settings file from an older version must not trigger the wizard");
    }

    [Fact]
    public void Existing_file_with_false_stays_incomplete()
    {
        File.WriteAllText(_path, "{\"OnboardingCompleted\": false}");

        var manager = new SettingsManager(_path);

        manager.Current.OnboardingCompleted.Should().BeFalse();
    }
}
