using System;
using System.Windows;
using AiMeter.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AiMeter.ViewModels;

/// <summary>
/// One row in the Settings ACCOUNTS section: a per-provider login/logout button plus status.
/// Generalizes what used to be Claude-only hardcoded properties so every provider (Claude,
/// OpenCode, …) renders from the same template. The auth window is supplied as a factory so
/// this view model stays free of the concrete window types and DI container.
/// </summary>
public partial class AccountRowViewModel : ObservableObject
{
    private readonly IProviderSession _session;
    private readonly Func<Window> _authWindowFactory;
    private readonly System.Action? _onSessionChanged;
    private readonly string _actionVerb;
    private readonly string? _signedOutActionText;
    private readonly string _loggedInActionText;
    private readonly string _signedOutStatus;
    private readonly string _signedInStatus;
    private readonly string _signedInNoteFormat;

    public string ProviderName => _session.ProviderName;
    public string HintText { get; }

    public bool IsLoggedIn => _session.HasSession;
    public string StatusText => !IsLoggedIn ? _signedOutStatus
        : _session.StatusNote is { } note ? string.Format(_signedInNoteFormat, note)
        : _signedInStatus;
    // Orange for "logged in, but something to know" (e.g. no subscription to meter).
    public string StatusColor => !IsLoggedIn ? "#E74C3C" : _session.StatusNote is null ? "#2ECC71" : "#E67E22";
    public string ButtonText => IsLoggedIn ? _loggedInActionText
        : _signedOutActionText ?? $"{_actionVerb} {ProviderName}";

    public AccountRowViewModel(IProviderSession session, Func<Window> authWindowFactory, string hintText,
        System.Action? onSessionChanged = null, string actionVerb = "Log into",
        string loggedInActionText = "Log out", string signedOutStatus = "Status: Not Logged In",
        string signedInStatus = "Status: Logged In ✔️",
        string signedInNoteFormat = "Status: Logged In · {0}", string? signedOutActionText = null)
    {
        _session = session;
        _authWindowFactory = authWindowFactory;
        HintText = hintText;
        _onSessionChanged = onSessionChanged;
        _actionVerb = actionVerb;
        _signedOutActionText = signedOutActionText;
        _loggedInActionText = loggedInActionText;
        _signedOutStatus = signedOutStatus;
        _signedInStatus = signedInStatus;
        _signedInNoteFormat = signedInNoteFormat;

        // The provider updates the note from its poll; refresh the status line when it does.
        _session.StatusNoteChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(StatusText));
            OnPropertyChanged(nameof(StatusColor));
        };
    }

    [RelayCommand]
    private void Action()
    {
        var wasLoggedIn = IsLoggedIn;
        if (IsLoggedIn)
        {
            _session.Clear();
        }
        else
        {
            _authWindowFactory().ShowDialog();
        }

        OnPropertyChanged(nameof(IsLoggedIn));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(StatusColor));
        OnPropertyChanged(nameof(ButtonText));

        if (IsLoggedIn != wasLoggedIn)
        {
            _onSessionChanged?.Invoke();
        }
    }
}
