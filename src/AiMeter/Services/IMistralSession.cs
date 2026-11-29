using System;

namespace AiMeter.Services;

/// <summary>
/// Login state for the Mistral provider. Unlike Claude/OpenCode this is not a browser
/// session: "logged in" means a validated API key is stored. The provider reads the key
/// through <see cref="GetKey"/> and the Settings account row renders the same
/// <see cref="IProviderSession"/> status as the other providers.
/// </summary>
public interface IMistralSession : IProviderSession
{
    /// <summary>The stored API key, or null when the user has not set one.</summary>
    string? GetKey();

    /// <summary>Persists a key that has already been validated against the billing API.</summary>
    void Store(string apiKey);

    /// <summary>Sets <see cref="IProviderSession.StatusNote"/> and raises the change event.</summary>
    void SetStatusNote(string? note);
}
