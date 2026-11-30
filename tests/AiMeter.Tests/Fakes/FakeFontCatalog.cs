using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using AiMeter.Services;

namespace AiMeter.Tests.Fakes;

/// <summary>
/// Font catalogue without touching the system font folder or WPF pack resources, so the
/// settings tests stay fast and order-independent.
/// </summary>
public sealed class FakeFontCatalog : IFontCatalog
{
    private static readonly FontFamily Consolas = new("Consolas");

    public IReadOnlyList<FontChoice> BundledFonts { get; } = new[]
    {
        new FontChoice("bundled:Ubuntu", "Ubuntu", new FontFamily("Ubuntu"), IsBundled: true),
    };

    public IReadOnlyList<FontChoice> InstalledFonts { get; } = new[]
    {
        new FontChoice("Consolas", "Consolas", Consolas, IsBundled: false),
        new FontChoice("Segoe UI", "Segoe UI", new FontFamily("Segoe UI"), IsBundled: false),
    };

    private IEnumerable<FontChoice> All => BundledFonts.Concat(InstalledFonts);

    public FontFamily Resolve(string? key) =>
        All.FirstOrDefault(choice => string.Equals(choice.Key, key, StringComparison.OrdinalIgnoreCase))?.Family
        ?? Consolas;

    public FontChoice ChoiceFor(string? key)
    {
        var match = All.FirstOrDefault(choice =>
            string.Equals(choice.Key, key, StringComparison.OrdinalIgnoreCase));
        if (match is not null)
        {
            return match;
        }

        var missingKey = key ?? string.Empty;
        return new FontChoice(missingKey, missingKey + " (not installed)", Consolas,
            IsBundled: false, IsMissing: true);
    }
}
