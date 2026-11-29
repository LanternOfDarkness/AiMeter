using System;
using AiMeter.Services;

namespace AiMeter.Tests.Fakes;

/// <summary>In-memory IMistralSession stub with a settable key and status note.</summary>
public sealed class FakeMistralSession : IMistralSession
{
    public string ProviderName => "Mistral";
    public bool HasSession => Key is not null;
    public string? Key { get; set; }
    public string? StatusNote { get; private set; }

    public event EventHandler? StatusNoteChanged;

    public string? GetKey() => Key;

    public void Store(string apiKey) => Key = apiKey;

    public void Clear() => Key = null;

    public void SetStatusNote(string? note)
    {
        if (note == StatusNote) return;
        StatusNote = note;
        StatusNoteChanged?.Invoke(this, EventArgs.Empty);
    }
}
