using System;

namespace AiMeter.Services;

/// <summary>
/// Stores the single Mistral API key the provider polls with. Kept out of settings.json:
/// the key is a credential, not a preference, and is DPAPI-protected for the current
/// Windows user on disk.
/// </summary>
public interface IMistralCredentialStore
{
    /// <summary>True when a readable key is stored.</summary>
    bool HasKey { get; }

    /// <summary>The decrypted key, or null when none is stored or the blob cannot be read.</summary>
    string? GetKey();

    void Save(string apiKey);

    void Clear();
}
