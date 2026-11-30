using System.Collections;
using System.Collections.Generic;
using System.Resources;
using AiMeter.Services;
using FluentAssertions;
using Xunit;

namespace AiMeter.Tests;

public class BundledFontResourceTests
{
    [Fact]
    public void The_assembly_contains_all_bundled_font_resources()
    {
        var assembly = typeof(FontCatalog).Assembly;
        using var stream = assembly.GetManifestResourceStream("AiMeter.g.resources");
        stream.Should().NotBeNull("WPF compiles Resource items into AiMeter.g.resources");

        using var reader = new ResourceReader(stream!);
        var keys = new HashSet<string>();
        foreach (DictionaryEntry entry in reader)
        {
            keys.Add((string)entry.Key);
        }

        keys.Should().Contain(new[]
        {
            "fonts/ubuntu-regular.ttf",
            "fonts/ubuntu-medium.ttf",
            "fonts/ubuntu-bold.ttf",
            "fonts/ubuntumono-regular.ttf",
            "fonts/ubuntumono-bold.ttf",
        });
    }
}
