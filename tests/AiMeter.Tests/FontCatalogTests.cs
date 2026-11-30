using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows.Media;
using AiMeter.Services;
using FluentAssertions;
using Xunit;

namespace AiMeter.Tests;

internal static class FontTestEnvironment
{
    [ModuleInitializer]
    internal static void Initialize()
    {
        // A real WPF app registers the pack scheme when Application is created; the tests
        // have no Application of their own.
        try
        {
            UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);
        }
        catch (InvalidOperationException)
        {
            // Already registered.
        }
    }
}

public class FontCatalogTests
{
    [Fact]
    public void Resolve_falls_back_to_consolas_for_missing_keys()
    {
        RunSta(() =>
        {
            var catalog = new FontCatalog();

            catalog.Resolve(null).Source.Should().Be("Consolas");
            catalog.Resolve("").Source.Should().Be("Consolas");
            catalog.Resolve("No Such Font 123").Source.Should().Be("Consolas");
            catalog.Resolve("bundled:Unknown").Source.Should().Be("Consolas");
        });
    }

    [Theory]
    [InlineData("bundled:Ubuntu", "ubuntu-regular.ttf")]
    [InlineData("bundled:Ubuntu Mono", "ubuntumono-regular.ttf")]
    public void Bundled_fonts_load_from_the_pack_resource(string key, string fileName)
    {
        RunSta(() =>
        {
            var catalog = new FontCatalog();

            var family = catalog.Resolve(key);

            HasGlyphLoadedFrom(family, fileName).Should().BeTrue(
                $"the # family name in the pack URI must match the TTF's internal family name ({fileName})");
        });
    }

    [Fact]
    public void Installed_lookup_is_case_insensitive()
    {
        RunSta(() =>
        {
            var catalog = new FontCatalog();

            catalog.Resolve("consolas").Source.Should().Be("Consolas");
            catalog.Resolve("CONSOLAS").Source.Should().Be("Consolas");
        });
    }

    [Fact]
    public void Choice_for_an_unknown_system_font_is_marked_missing()
    {
        RunSta(() =>
        {
            var catalog = new FontCatalog();

            var choice = catalog.ChoiceFor("No Such Font 123");

            choice.IsMissing.Should().BeTrue();
            choice.IsBundled.Should().BeFalse();
            choice.Family.Source.Should().Be("Consolas");
            choice.DisplayName.Should().EndWith("(not installed)");
        });
    }

    [Fact]
    public void Choice_for_bundled_keys_returns_the_bundled_entries()
    {
        RunSta(() =>
        {
            var catalog = new FontCatalog();

            catalog.ChoiceFor("bundled:Ubuntu").IsBundled.Should().BeTrue();
            catalog.ChoiceFor("bundled:Ubuntu Mono").IsBundled.Should().BeTrue();
            catalog.BundledFonts.Select(choice => choice.Key)
                .Should().Equal("bundled:Ubuntu", "bundled:Ubuntu Mono");
        });
    }

    private static bool HasGlyphLoadedFrom(FontFamily family, string fileName)
    {
        foreach (var typeface in family.GetTypefaces())
        {
            if (typeface.TryGetGlyphTypeface(out var glyph)
                && glyph.FontUri.ToString().Contains(fileName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static void RunSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        })
        {
            IsBackground = true,
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        thread.Join(TimeSpan.FromSeconds(60)).Should().BeTrue("the WPF font work should finish without hanging");
        error.Should().BeNull();
    }
}
