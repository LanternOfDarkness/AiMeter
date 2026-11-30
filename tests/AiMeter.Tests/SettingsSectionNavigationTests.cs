using System.Collections.Generic;
using System.Linq;
using AiMeter.Managers;
using AiMeter.Providers;
using AiMeter.Services;
using AiMeter.Tests.Fakes;
using AiMeter.ViewModels;
using FluentAssertions;
using Xunit;

namespace AiMeter.Tests;

public sealed class SettingsSectionNavigationTests
{
    private static SettingsViewModel BuildVm()
    {
        var settings = new FakeSettingsManager();
        var manager = new ProviderManager(new IProvider[] { new FakeProvider() }, settings);
        var updates = new UpdateViewModel(new FakeUpdateManager(), new FakeUiDispatcher(), new FakeProcessLauncher());
        var services = new FakeServiceProvider()
            .With(typeof(IClaudeSession), new FakeClaudeSession())
            .With(typeof(IOpenCodeSession), new FakeOpenCodeSession())
            .With(typeof(IMistralSession), new FakeMistralSession());
        return new SettingsViewModel(settings, manager, new FakeFontCatalog(), new FakeStartupManager(), services, updates,
            new DeskbandAvailability(settings));
    }

    private static IReadOnlyList<string> VisibleIds(SettingsViewModel vm) =>
        vm.SectionsView.Cast<SettingsViewModel.SectionInfo>().Select(s => s.Id).ToList();

    [Fact]
    public void Sections_are_the_twelve_plan_sections_in_index_order()
    {
        var vm = BuildVm();

        vm.Sections.Select(s => s.Id).Should().Equal(
            "appearance", "text", "layout", "compact", "metrics", "behavior",
            "colors", "alerts", "updates", "accounts", "diagnostics", "danger");
        vm.Sections.Select(s => s.Title).Should().OnlyHaveUniqueItems();
        vm.SelectedSection.Should().BeSameAs(vm.Sections[0]);
    }

    [Fact]
    public void Searching_uninstall_matches_only_the_danger_section()
    {
        var vm = BuildVm();

        vm.SearchText = "uninstall";

        VisibleIds(vm).Should().Equal("danger");
    }

    [Fact]
    public void Sections_describe_their_visible_text_for_the_index()
    {
        var vm = BuildVm();

        vm.Sections.Should().OnlyContain(s =>
            s.Title.Length > 0 && s.Hint.Length > 0 && s.Icon.Length > 0 && s.SearchText.StartsWith(s.Title));
    }

    [Fact]
    public void Searching_opacity_matches_only_appearance()
    {
        var vm = BuildVm();

        vm.SearchText = "opacity";

        VisibleIds(vm).Should().Equal("appearance");
    }

    [Fact]
    public void Searching_quota_matches_alerts_and_the_colors_pace_option()
    {
        var vm = BuildVm();

        vm.SearchText = "quota";

        VisibleIds(vm).Should().Equal("colors", "alerts");
    }

    [Fact]
    public void Searching_ignores_case()
    {
        var vm = BuildVm();

        vm.SearchText = "OPACITY";
        VisibleIds(vm).Should().Equal("appearance");

        vm.SearchText = "StArTuP";
        VisibleIds(vm).Should().Equal("behavior");
    }

    [Fact]
    public void Cleared_search_shows_every_section_again()
    {
        var vm = BuildVm();
        vm.SearchText = "opacity";

        vm.SearchText = "";

        VisibleIds(vm).Should().Equal(vm.Sections.Select(s => s.Id));
    }

    [Fact]
    public void No_match_empties_the_view_and_clears_the_selection()
    {
        var vm = BuildVm();

        vm.SearchText = "zzz";

        VisibleIds(vm).Should().BeEmpty();
        vm.SelectedSection.Should().BeNull();
    }

    [Fact]
    public void SelectedSection_raises_once_per_real_change()
    {
        var vm = BuildVm();
        var raises = 0;
        vm.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName == nameof(SettingsViewModel.SelectedSection)) raises++;
        };

        vm.SelectedSection = vm.Sections[3];
        raises.Should().Be(1);

        vm.SelectedSection = vm.Sections[3];
        raises.Should().Be(1);

        vm.SelectedSection = vm.Sections[5];
        raises.Should().Be(2);
    }

    [Fact]
    public void Filtering_out_the_selection_falls_back_to_the_first_visible_section()
    {
        var vm = BuildVm();
        vm.SelectedSection = vm.Sections.Single(s => s.Id == "colors");

        vm.SearchText = "opacity";

        vm.SelectedSection!.Id.Should().Be("appearance");
    }

    [Fact]
    public void A_still_visible_selection_survives_the_filter()
    {
        var vm = BuildVm();
        vm.SelectedSection = vm.Sections.Single(s => s.Id == "alerts");

        vm.SearchText = "quota";

        vm.SelectedSection!.Id.Should().Be("alerts");
    }

    [Fact]
    public void SearchText_raises_its_own_property_changed_once_per_change()
    {
        var vm = BuildVm();
        var raises = 0;
        vm.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName == nameof(SettingsViewModel.SearchText)) raises++;
        };

        vm.SearchText = "quota";
        raises.Should().Be(1);

        vm.SearchText = "quota";
        raises.Should().Be(1);
    }
}
