using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using AiMeter.Managers;
using AiMeter.Models;
using FluentAssertions;
using Xunit;

namespace AiMeter.Tests;

public sealed class SettingsEditSessionTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"aimeter-settings-{Guid.NewGuid():N}.json");

    private SettingsManager CreateManager() => new(_path);

    public void Dispose()
    {
        if (File.Exists(_path)) File.Delete(_path);
    }

    private AppConfig ReadFile() => JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(_path))!;

    [Fact]
    public void Cancel_restores_the_value_and_leaves_the_file_unchanged()
    {
        var manager = CreateManager();
        manager.Current.WidgetOpacity = 0.5;
        manager.Save();
        var fileBefore = File.ReadAllText(_path);

        manager.BeginEdit();
        manager.Current.WidgetOpacity = 0.2;
        manager.HasPendingChanges.Should().BeTrue();

        manager.CancelEdit();

        manager.Current.WidgetOpacity.Should().Be(0.5);
        manager.IsEditing.Should().BeFalse();
        manager.HasPendingChanges.Should().BeFalse();
        File.ReadAllText(_path).Should().Be(fileBefore);
    }

    [Fact]
    public void Commit_writes_the_new_value_to_disk()
    {
        var manager = CreateManager();
        manager.BeginEdit();
        manager.Current.WidgetOpacity = 0.42;

        manager.CommitEdit();

        manager.IsEditing.Should().BeFalse();
        manager.HasPendingChanges.Should().BeFalse();
        ReadFile().WidgetOpacity.Should().Be(0.42);
    }

    [Fact]
    public void Save_while_editing_writes_committed_user_settings_plus_current_runtime_state()
    {
        var manager = CreateManager();
        manager.Current.WidgetOpacity = 0.9;
        manager.Save();

        manager.BeginEdit();
        manager.Current.WidgetOpacity = 0.1;
        manager.Current.WidgetLeft = 250;

        manager.Save();

        var saved = ReadFile();
        saved.WidgetOpacity.Should().Be(0.9, "a foreign Save during an edit must not persist the preview");
        saved.WidgetLeft.Should().Be(250, "runtime state comes from Current");
        manager.Current.WidgetOpacity.Should().Be(0.1, "Save must not mutate the preview");
        manager.IsEditing.Should().BeTrue();
    }

    [Fact]
    public void BeginEdit_snapshots_dictionaries_as_deep_copies()
    {
        var manager = CreateManager();
        manager.Current.MetricLabels = new Dictionary<string, string> { ["A"] = "Alpha" };

        manager.BeginEdit();
        manager.Current.MetricLabels["A"] = "Changed";
        manager.Current.MetricLabels["B"] = "Beta";

        manager.CancelEdit();

        manager.Current.MetricLabels.Should().Equal(new Dictionary<string, string> { ["A"] = "Alpha" });
    }

    [Fact]
    public void Metric_first_seen_during_the_edit_stays_selected_after_cancel()
    {
        var manager = CreateManager();
        manager.Current.SeenMetrics = new List<string> { "A" };
        manager.Current.SelectedMetrics = new List<string> { "A" };
        manager.Save();

        manager.BeginEdit();

        // ProviderManager auto-selects a metric it sees for the first time during the edit.
        manager.Current.SeenMetrics = new List<string> { "A", "B" };
        manager.Current.SelectedMetrics = new List<string> { "A", "B" };

        manager.CancelEdit();

        manager.Current.SelectedMetrics.Should().Equal("A", "B");
        manager.Current.SeenMetrics.Should().Equal("A", "B");
    }

    [Fact]
    public void Metric_seen_during_the_edit_but_deselected_stays_deselected_after_cancel()
    {
        var manager = CreateManager();
        manager.Current.SeenMetrics = new List<string> { "A" };
        manager.Current.SelectedMetrics = new List<string> { "A" };
        manager.Save();

        manager.BeginEdit();
        manager.Current.SeenMetrics = new List<string> { "A", "B" };
        manager.Current.SelectedMetrics = new List<string> { "A" };

        manager.CancelEdit();

        manager.Current.SelectedMetrics.Should().Equal("A");
    }

    [Fact]
    public void HasPendingChanges_flips_true_on_change_and_back_when_restored()
    {
        var manager = CreateManager();
        var flips = new List<bool>();
        manager.PendingChangesChanged += (_, _) => flips.Add(manager.HasPendingChanges);

        manager.BeginEdit();
        manager.HasPendingChanges.Should().BeFalse();

        manager.Current.WidgetOpacity = 0.5;
        manager.HasPendingChanges.Should().BeTrue();

        manager.Current.WidgetOpacity = 0.9;
        manager.HasPendingChanges.Should().BeFalse();

        flips.Should().Equal(true, false);
    }

    [Fact]
    public void BeginEdit_drops_placeholder_metrics_from_the_snapshot()
    {
        var manager = CreateManager();
        manager.Current.SelectedMetrics = new List<string> { "A", "Claude Error" };
        manager.Save();

        manager.BeginEdit();

        manager.Current.SelectedMetrics.Should().Equal("A");
        manager.HasPendingChanges.Should().BeFalse();
    }

    [Fact]
    public void Persistent_setting_during_an_edit_survives_save_but_the_preview_does_not()
    {
        var manager = CreateManager();
        manager.Current.WidgetOpacity = 0.9;
        manager.Current.WidgetVisible = true;
        manager.Save();

        manager.BeginEdit();
        manager.Current.WidgetOpacity = 0.3;
        manager.ApplyPersistentSetting(c => c.WidgetVisible = false);
        manager.Save();

        var reloaded = CreateManager();
        reloaded.Current.WidgetVisible.Should().BeFalse();
        reloaded.Current.WidgetOpacity.Should().Be(0.9);
    }

    [Fact]
    public void Session_commands_are_no_ops_outside_an_edit()
    {
        var manager = CreateManager();

        manager.CommitEdit();
        manager.CancelEdit();

        manager.IsEditing.Should().BeFalse();
        manager.HasPendingChanges.Should().BeFalse();
        File.Exists(_path).Should().BeFalse();
    }
}
