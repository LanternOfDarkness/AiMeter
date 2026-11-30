using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using AiMeter.Services;
using Microsoft.Extensions.Logging;
using FluentAssertions;
using Xunit;

namespace AiMeter.Tests;

internal static class FontTestEnvironment
{
    private static readonly Lazy<Dispatcher> UiDispatcher = new(StartApplication);

    // WPF only resolves pack:// font URIs once an Application exists; the tests have none.
    internal static void RunOnUiThread(Action action)
    {
        var operation = UiDispatcher.Value.InvokeAsync(action);
        operation.Task.Wait(TimeSpan.FromSeconds(60))
            .Should().BeTrue("the WPF font work should finish without hanging");
    }

    private static Dispatcher StartApplication()
    {
        if (Application.Current != null)
        {
            return Application.Current.Dispatcher;
        }

        Dispatcher? dispatcher = null;
        using var ready = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            dispatcher = Dispatcher.CurrentDispatcher;
            ready.Set();
            Dispatcher.Run();
        })
        {
            IsBackground = true,
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();

        return dispatcher!;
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
    public void Resolve_returns_the_shared_fallback_for_consolas()
    {
        RunSta(() =>
        {
            var catalog = new FontCatalog();

            var consolas = catalog.Resolve("consolas");

            consolas.Source.Should().Be("Consolas");
            consolas.Should().BeSameAs(catalog.Resolve("CONSOLAS"));
            consolas.Should().BeSameAs(catalog.Resolve("No Such Font 123"));
        });
    }

    [Fact]
    public void Resolve_logs_one_warning_per_missing_font()
    {
        RunSta(() =>
        {
            var logger = new RecordingLogger();
            var catalog = new FontCatalog(logger);

            catalog.Resolve("No Such Font 123");
            catalog.Resolve("no such font 123");

            logger.Warnings.Should().ContainSingle().Which
                .Should().Be("Stored font 'No Such Font 123' is not installed; falling back to Consolas.");
        });
    }

    private sealed class RecordingLogger : ILogger<FontCatalog>
    {
        public List<string> Warnings { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
            {
                Warnings.Add(formatter(state, exception));
            }
        }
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
