using System;
using AiMeter.Managers;

namespace AiMeter.Services;

/// <summary>
/// Tracks the stored Mistral API key. Mirrors <see cref="OpenCodeSession"/>'s status-note
/// behaviour; the real credential lives in <see cref="IMistralCredentialStore"/>, while
/// <see cref="Models.AppConfig.HasMistralSession"/> is only the lightweight settings marker
/// the widget uses for its empty state.
/// </summary>
public sealed class MistralSession : IMistralSession
{
    private readonly ISettingsManager _settingsManager;
    private readonly IMistralCredentialStore _credentials;

    public MistralSession(ISettingsManager settingsManager, IMistralCredentialStore credentials)
    {
        _settingsManager = settingsManager;
        _credentials = credentials;
    }

    public string ProviderName => "Mistral";

    public bool HasSession => _settingsManager.Current.HasMistralSession && _credentials.HasKey;

    public string? StatusNote { get; private set; }

    public event EventHandler? StatusNoteChanged;

    public string? GetKey() => _credentials.GetKey();

    public void Store(string apiKey)
    {
        _credentials.Save(apiKey);
        _settingsManager.Current.HasMistralSession = true;
        _settingsManager.Save();
        SetStatusNote(null);
    }

    public void Clear()
    {
        _credentials.Clear();
        _settingsManager.Current.HasMistralSession = false;
        _settingsManager.Save();
        SetStatusNote(null);
    }

    public void SetStatusNote(string? note)
    {
        if (note == StatusNote) return;
        StatusNote = note;
        StatusNoteChanged?.Invoke(this, EventArgs.Empty);
    }
}
