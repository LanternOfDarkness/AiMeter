using System;
using System.IO;
using AiMeter.Services;
using FluentAssertions;
using Xunit;

namespace AiMeter.Tests;

public class MistralCredentialStoreTests
{
    [Fact]
    public void Saves_reads_and_clears_a_dpapi_protected_key()
    {
        var directory = Path.Combine(Path.GetTempPath(), "AiMeterTests", Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "mistral.key");

        try
        {
            var store = new MistralCredentialStore(path);
            store.HasKey.Should().BeFalse();
            store.GetKey().Should().BeNull();

            store.Save("sk-mistral-test-key");

            store.HasKey.Should().BeTrue();
            store.GetKey().Should().Be("sk-mistral-test-key");
            File.Exists(path).Should().BeTrue();
            File.ReadAllText(path).Should().NotContain("sk-mistral-test-key");

            store.Clear();

            store.HasKey.Should().BeFalse();
            File.Exists(path).Should().BeFalse();
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void A_corrupt_file_reads_as_no_key()
    {
        var directory = Path.Combine(Path.GetTempPath(), "AiMeterTests", Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "mistral.key");

        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(path, "not a protected blob");

            var store = new MistralCredentialStore(path);

            store.HasKey.Should().BeFalse();
            store.GetKey().Should().BeNull();
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }
}
