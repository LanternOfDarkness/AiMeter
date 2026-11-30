using Microsoft.Extensions.Logging;
using System.Windows.Media;
namespace AiMeter.Services;

public sealed record FontChoice(
    string Key,
    string DisplayName,
    FontFamily Family,
    bool IsBundled,
    bool IsMissing = false)
{
    public string GroupName => IsBundled ? "Included with AiMeter" : "Installed fonts";
}

public interface IFontCatalog
{
    IReadOnlyList<FontChoice> BundledFonts { get; }
    IReadOnlyList<FontChoice> InstalledFonts { get; }
    FontFamily Resolve(string? key);
    FontChoice ChoiceFor(string? key);
}

public sealed class FontCatalog : IFontCatalog
{

    private readonly ILogger<FontCatalog>? _logger;
    private readonly HashSet<string> _warnedKeys = new(StringComparer.OrdinalIgnoreCase);

    public FontCatalog(ILogger<FontCatalog>? logger = null)
    {
        _logger = logger;
    }

    private const string BundledPrefix = "bundled:";

    private static readonly FontFamily Fallback = new("Consolas");

    private static readonly string[] SymbolFontPrefixes =
    {
        "Wingdings",
        "Webdings",
        "Marlett",
        "Segoe MDL2",
        "Segoe Fluent Icons",
        "Symbol",
        "Bookshelf Symbol",
    };

    private static readonly IReadOnlyList<FontChoice> Bundled = new[]
    {
        new FontChoice(
            "bundled:Ubuntu",
            "Ubuntu",
            new FontFamily(new Uri("pack://application:,,,/AiMeter;component/"), "./Fonts/#Ubuntu"),
            IsBundled: true),
        new FontChoice(
            "bundled:Ubuntu Mono",
            "Ubuntu Mono",
            new FontFamily(new Uri("pack://application:,,,/AiMeter;component/"), "./Fonts/#Ubuntu Mono"),
            IsBundled: true),
    };

    private readonly Lazy<InstalledFontsSnapshot> _installed =
        new(BuildInstalledFonts, LazyThreadSafetyMode.ExecutionAndPublication);

    public IReadOnlyList<FontChoice> BundledFonts => Bundled;

    public IReadOnlyList<FontChoice> InstalledFonts => _installed.Value.Choices;

    public FontFamily Resolve(string? key)
    {
        if (!string.IsNullOrWhiteSpace(key))
        {
            if (string.Equals(key, "Consolas", StringComparison.OrdinalIgnoreCase))
            {
                return Fallback;
            }

            foreach (var bundled in Bundled)
            {
                if (string.Equals(bundled.Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    return bundled.Family;
                }
            }

            if (!key.StartsWith(BundledPrefix, StringComparison.OrdinalIgnoreCase)
                && _installed.Value.Lookup.TryGetValue(key, out var installed))
            {
                return installed;
            }

            WarnMissing(key);
        }

        return Fallback;
    }

    /// <summary>Logs one warning per missing key so an uninstalled font is reported without spamming.</summary>
    private void WarnMissing(string key)
    {
        lock (_warnedKeys)
        {
            if (!_warnedKeys.Add(key)) return;
        }

        _logger?.LogWarning("Stored font '{Key}' is not installed; falling back to Consolas.", key);
    }

    public FontChoice ChoiceFor(string? key)
    {
        if (!string.IsNullOrWhiteSpace(key))
        {
            foreach (var bundled in Bundled)
            {
                if (string.Equals(bundled.Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    return bundled;
                }
            }

            if (!key.StartsWith(BundledPrefix, StringComparison.OrdinalIgnoreCase))
            {
                if (_installed.Value.Lookup.TryGetValue(key, out var family))
                {
                    return _installed.Value.Choices.FirstOrDefault(
                               choice => ReferenceEquals(choice.Family, family))
                           ?? new FontChoice(family.Source, family.Source, family, IsBundled: false);
                }

                return new FontChoice(key, key + " (not installed)", Fallback, IsBundled: false, IsMissing: true);
            }
        }

        return _installed.Value.Choices.FirstOrDefault(
                   choice => string.Equals(choice.Key, "Consolas", StringComparison.OrdinalIgnoreCase))
               ?? new FontChoice("Consolas", "Consolas", Fallback, IsBundled: false);
    }

    private static InstalledFontsSnapshot BuildInstalledFonts()
    {
        var choices = new List<FontChoice>();
        var lookup = new Dictionary<string, FontFamily>(StringComparer.OrdinalIgnoreCase);

        foreach (var family in Fonts.SystemFontFamilies)
        {
            var source = family.Source;
            if (string.IsNullOrWhiteSpace(source)
                || SymbolFontPrefixes.Any(prefix => source.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var displayName = family.FamilyNames.Values.FirstOrDefault() ?? source;
            choices.Add(new FontChoice(source, displayName, family, IsBundled: false));

            lookup.TryAdd(source, family);
            foreach (var localizedName in family.FamilyNames.Values)
            {
                if (!string.IsNullOrWhiteSpace(localizedName))
                {
                    lookup.TryAdd(localizedName, family);
                }
            }
        }

        var sorted = choices
            .OrderBy(choice => choice.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(choice => choice.Key, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new InstalledFontsSnapshot(sorted, lookup);
    }

    private sealed record InstalledFontsSnapshot(
        IReadOnlyList<FontChoice> Choices,
        Dictionary<string, FontFamily> Lookup);
}
