using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AiMeter.Managers;
using AiMeter.Providers;
using AiMeter.Services;
using AiMeter.Tests.Fakes;
using AiMeter.ViewModels;
using FluentAssertions;
using Xunit;

namespace AiMeter.Tests;

public sealed class FontSettingsTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"aimeter-font-settings-{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        if (File.Exists(_path)) File.Delete(_path);
    }

    private static SettingsViewModel BuildSettingsVm(FakeSettingsManager settings, ProviderManager manager)
    {
        var services = new FakeServiceProvider()
            .With(typeof(IClaudeSession), new FakeClaudeSession())
            .With(typeof(IOpenCodeSession), new FakeOpenCodeSession())
            .With(typeof(IMistralSession), new FakeMistralSession());
        var updates = new UpdateViewModel(new FakeUpdateManager(), new FakeUiDispatcher(),
            new FakeProcessLauncher());
        return new SettingsViewModel(settings, manager, new FakeFontCatalog(), new FakeStartupManager(),
            services, updates, new DeskbandAvailability(settings));
    }

    [Fact]
    public void Selected_font_round_trips_through_the_config()
    {
        var settings = new FakeSettingsManager();
        var manager = new ProviderManager(Array.Empty<IProvider>(), settings);
        var vm = BuildSettingsVm(settings, manager);
        vm.BeginEditSession();

        vm.SelectedFont.Key.Should().Be("Consolas");

        vm.SelectedFont = vm.FontChoices.Single(choice => choice.Key == "bundled:Ubuntu");

        settings.Current.WidgetFontFamily.Should().Be("bundled:Ubuntu");
        vm.SelectedFont.Key.Should().Be("bundled:Ubuntu");
    }

    [Fact]
    public void A_missing_stored_font_is_listed_as_not_installed()
    {
        var settings = new FakeSettingsManager();
        settings.Current.WidgetFontFamily = "No Such Font 123";
        var manager = new ProviderManager(Array.Empty<IProvider>(), settings);
        var vm = BuildSettingsVm(settings, manager);
        vm.BeginEditSession();

        vm.SelectedFont.IsMissing.Should().BeTrue();
        vm.FontChoices.Should().Contain(choice => choice.IsMissing && choice.Key == "No Such Font 123");
        settings.Current.WidgetFontFamily.Should().Be("No Such Font 123");
    }

    [Fact]
    public void Settings_json_without_the_font_field_loads_consolas()
    {
        File.WriteAllText(_path, "{ \"widgetOpacity\": 0.5 }");

        var settings = new SettingsManager(_path);
        settings.Load();

        settings.Current.WidgetFontFamily.Should().Be("Consolas");
    }

    [Theory]
    [InlineData(8)]
    [InlineData(11)]
    [InlineData(18)]
    public void Compact_row_height_keeps_the_historical_consolas_value(double size)
    {
        RunSta(() =>
        {
            var (vm, settings) = BuildWidgetVm();

            settings.Current.WidgetFontSize = size;
            settings.Current.WidgetFontFamily = "Consolas";

            vm.CompactRowHeight.Should().Be(Math.Ceiling(size * 1.5) + 4);
        });
    }

    [Fact]
    public void Compact_row_height_follows_the_ubuntu_face()
    {
        RunSta(() =>
        {
            var (vm, settings) = BuildWidgetVm();

            settings.Current.WidgetFontSize = 11;
            settings.Current.WidgetFontFamily = "bundled:Ubuntu";

            vm.WidgetFont.Source.Should().EndWith("#Ubuntu");
            vm.CompactRowHeight.Should().BeGreaterThanOrEqualTo(Math.Ceiling(11 * 1.5) + 4);
        });
    }

    [Fact]
    public void Changing_the_font_family_relays_the_font_and_row_heights()
    {
        RunSta(() =>
        {
            var (vm, settings) = BuildWidgetVm();
            var changed = new List<string?>();
            vm.PropertyChanged += (s, e) => changed.Add(e.PropertyName);

            settings.Current.WidgetFontFamily = "bundled:Ubuntu";

            changed.Should().Contain(nameof(WidgetViewModel.WidgetFont));
            changed.Should().Contain(nameof(WidgetViewModel.CompactRowHeight));
            changed.Should().Contain(nameof(WidgetViewModel.CompactColumnMaxHeight));
            changed.Should().Contain(nameof(WidgetViewModel.DeskbandColumnMaxHeight));
        });
    }

    private static (WidgetViewModel Vm, FakeSettingsManager Settings) BuildWidgetVm()
    {
        var settings = new FakeSettingsManager();
        var manager = new ProviderManager(Array.Empty<IProvider>(), settings);
        var vm = new WidgetViewModel(manager, settings, new FontCatalog(), null!,
            new DeskbandAvailability(settings));
        return (vm, settings);
    }

    private static void RunSta(Action action)
    {
        Exception? error = null;
        FontTestEnvironment.RunOnUiThread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });

        error.Should().BeNull();
    }
}
