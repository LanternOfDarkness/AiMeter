using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Windows;
using AiMeter.Managers;
using AiMeter.Models;
using AiMeter.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AiMeter.ViewModels;

public abstract partial class OnboardingStepViewModel : ObservableObject
{
    protected OnboardingStepViewModel(int number, string title)
    {
        Number = number;
        Title = title;
    }

    public int Number { get; }
    public string Title { get; }

    public string IndicatorText => IsCompleted ? $"✓ {Title}" : $"{Number}  {Title}";

    [ObservableProperty]
    private bool _isCurrent;

    [ObservableProperty]
    private bool _isCompleted;

    partial void OnIsCompletedChanged(bool value) => OnPropertyChanged(nameof(IndicatorText));
}

public sealed class OnboardingStartStep : OnboardingStepViewModel
{
    public OnboardingStartStep() : base(1, "Start")
    {
    }
}

public sealed partial class OnboardingSignInStep : OnboardingStepViewModel
{
    private readonly IServiceProvider _serviceProvider;
    private readonly IProviderManager _providerManager;
    private bool _accountsCreated;

    public OnboardingSignInStep(IServiceProvider serviceProvider, IProviderManager providerManager)
        : base(2, "Sign in")
    {
        _serviceProvider = serviceProvider;
        _providerManager = providerManager;
    }

    public ObservableCollection<AccountRowViewModel> Accounts { get; } = new();

    public bool HasAnyLoggedIn => Accounts.Any(a => a.IsLoggedIn);

    public bool IsSatisfied => Skipped || HasAnyLoggedIn;

    [ObservableProperty]
    private bool _skipped;

    partial void OnSkippedChanged(bool value) => RaiseStateChanged();

    /// <summary>
    /// Builds the login rows once the owning window exists so the auth dialogs centre on it.
    /// Passing null is allowed so tests can exercise the rows without a WPF window.
    /// </summary>
    public void AttachOwner(Window? owner)
    {
        if (_accountsCreated) return;
        _accountsCreated = true;

        foreach (var account in AccountRowFactory.Create(_serviceProvider, _providerManager, owner))
        {
            account.PropertyChanged += Account_PropertyChanged;
            Accounts.Add(account);
        }

        RaiseStateChanged();
    }

    /// <summary>Re-evaluates the logged-in state after a session changed outside a row action.</summary>
    public void RefreshSignedInState() => RaiseStateChanged();

    private void Account_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AccountRowViewModel.IsLoggedIn))
        {
            RaiseStateChanged();
        }
    }

    private void RaiseStateChanged()
    {
        OnPropertyChanged(nameof(HasAnyLoggedIn));
        OnPropertyChanged(nameof(IsSatisfied));
    }
}

public sealed partial class OnboardingCustomizeStep : OnboardingStepViewModel
{
    private readonly IStartupManager _startupManager;
    private readonly IDeskbandAvailability _deskbandAvailability;

    public OnboardingCustomizeStep(AppConfig config, IStartupManager startupManager,
        IDeskbandAvailability deskbandAvailability)
        : base(4, "Customize")
    {
        Config = config;
        _startupManager = startupManager;
        _deskbandAvailability = deskbandAvailability;
    }

    public AppConfig Config { get; }

    public bool IsDeskbandSupported => Config.IsDeskbandSupported;

    public bool IsDeskbandAvailable => IsDeskbandSupported && _deskbandAvailability.IsAvailable;

    /// <summary>Draft value; applied on Finish only when it differs from the registry.</summary>
    [ObservableProperty]
    private bool _launchOnStartup = true;

    public void ApplyLaunchDraft()
    {
        if (LaunchOnStartup != (_startupManager.Registration != StartupRegistration.NotRegistered))
        {
            _startupManager.SetEnabled(LaunchOnStartup);
        }
    }
}

public sealed partial class OnboardingRenameStep : OnboardingStepViewModel, IDisposable
{
    private readonly ISettingsManager _settingsManager;
    private readonly IProviderManager _providerManager;
    private readonly TimeProvider _timeProvider;
    private readonly Func<bool> _isSignedIn;
    private readonly HashSet<UsageMetric> _subscribedMetrics = new();
    private ITimer? _timeoutTimer;

    public OnboardingRenameStep(ISettingsManager settingsManager, IProviderManager providerManager,
        TimeProvider timeProvider, Func<bool> isSignedIn)
        : base(3, "Choose bars")
    {
        _settingsManager = settingsManager;
        _providerManager = providerManager;
        _timeProvider = timeProvider;
        _isSignedIn = isSignedIn;

        foreach (var name in _providerManager.KnownMetricNames)
        {
            AddMetricOption(name);
        }

        _providerManager.KnownMetricNames.CollectionChanged += KnownMetricNames_CollectionChanged;
        _providerManager.Metrics.CollectionChanged += Metrics_CollectionChanged;
        SubscribeToMetrics();
        RefreshMetricValues();
    }

    public ObservableCollection<MetricOption> MetricOptions { get; } = new();

    public IReadOnlyList<ColorPreset> ColorPresets => ColorPreset.Defaults;

    [ObservableProperty]
    private bool _isWaiting;

    [ObservableProperty]
    private bool _hasTimedOut;

    public bool ShowSignInPrompt => !_isSignedIn();

    public bool ShowEditor => _isSignedIn() && !IsWaiting && !HasTimedOut;

    partial void OnIsWaitingChanged(bool value) => OnPropertyChanged(nameof(ShowEditor));

    partial void OnHasTimedOutChanged(bool value) => OnPropertyChanged(nameof(ShowEditor));

    /// <summary>Called when the step becomes visible: starts the 20 s waiting timer if needed.</summary>
    public void Activate()
    {
        DisposeTimer();
        foreach (var name in _providerManager.KnownMetricNames)
        {
            AddMetricOption(name);
        }

        RefreshMetricValues();
        OnPropertyChanged(nameof(ShowSignInPrompt));
        OnPropertyChanged(nameof(ShowEditor));

        if (!_isSignedIn())
        {
            IsWaiting = false;
            HasTimedOut = false;
            return;
        }

        if (_providerManager.KnownMetricNames.Count > 0)
        {
            IsWaiting = false;
            HasTimedOut = false;
            return;
        }

        HasTimedOut = false;
        IsWaiting = true;
        _timeoutTimer = _timeProvider.CreateTimer(
            _ => OnWaitingTimedOut(), null, TimeSpan.FromSeconds(20), Timeout.InfiniteTimeSpan);
    }

    public void Deactivate() => DisposeTimer();

    private void OnWaitingTimedOut()
    {
        if (!IsWaiting) return;

        DisposeTimer();
        IsWaiting = false;
        HasTimedOut = true;
        OnPropertyChanged(nameof(ShowEditor));
    }

    private void KnownMetricNames_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is not null)
        {
            foreach (string name in e.NewItems)
            {
                AddMetricOption(name);
            }
        }

        if (MetricOptions.Count > 0)
        {
            DisposeTimer();
            IsWaiting = false;
            HasTimedOut = false;
            OnPropertyChanged(nameof(ShowEditor));
        }
    }

    private void AddMetricOption(string name)
    {
        if (MetricOptions.Any(o => o.Name == name)) return;

        var option = MetricOption.FromConfig(name, _settingsManager.Current);
        option.PropertyChanged += MetricOption_PropertyChanged;
        MetricOptions.Add(option);
        RefreshMetricValue(option);
    }

    private void MetricOption_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MetricOption.IsSelected)
            or nameof(MetricOption.CustomLabel)
            or nameof(MetricOption.CustomColor))
        {
            ApplyMetricOptionsToConfig();
        }
    }

    private void ApplyMetricOptionsToConfig()
    {
        var config = _settingsManager.Current;
        config.SelectedMetrics = MetricOptions.Where(o => o.IsSelected).Select(o => o.Name).ToList();
        config.MetricLabels = MetricOptions
            .Where(o => !string.IsNullOrWhiteSpace(o.CustomLabel))
            .ToDictionary(o => o.Name, o => o.CustomLabel.Trim());
        config.MetricColors = MetricOptions
            .Where(o => !string.IsNullOrWhiteSpace(o.CustomColor))
            .ToDictionary(o => o.Name, o => o.CustomColor!);
    }

    private void Metrics_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        SubscribeToMetrics();
        RefreshMetricValues();
    }

    private void SubscribeToMetrics()
    {
        foreach (var metric in _providerManager.Metrics)
        {
            if (_subscribedMetrics.Add(metric))
            {
                metric.PropertyChanged += Metric_PropertyChanged;
            }
        }

        var current = _providerManager.Metrics.ToHashSet();
        foreach (var metric in _subscribedMetrics.Where(m => !current.Contains(m)).ToList())
        {
            metric.PropertyChanged -= Metric_PropertyChanged;
            _subscribedMetrics.Remove(metric);
        }
    }

    private void Metric_PropertyChanged(object? sender, PropertyChangedEventArgs e) => RefreshMetricValues();

    private void RefreshMetricValues()
    {
        foreach (var option in MetricOptions)
        {
            RefreshMetricValue(option);
        }
    }

    private void RefreshMetricValue(MetricOption option)
    {
        var metric = _providerManager.Metrics.FirstOrDefault(m => m.Name == option.Name);
        var text = metric is null ? null
            : metric.IsMoneyMetric ? metric.ValueText
            : $"{metric.RemainingPercentage:0}% left";

        if (option.CurrentValueText != text)
        {
            option.CurrentValueText = text;
        }
    }

    private void DisposeTimer()
    {
        _timeoutTimer?.Dispose();
        _timeoutTimer = null;
    }

    public void Dispose()
    {
        DisposeTimer();
        _providerManager.KnownMetricNames.CollectionChanged -= KnownMetricNames_CollectionChanged;
        _providerManager.Metrics.CollectionChanged -= Metrics_CollectionChanged;
        foreach (var metric in _subscribedMetrics)
        {
            metric.PropertyChanged -= Metric_PropertyChanged;
        }

        _subscribedMetrics.Clear();
    }
}

public sealed partial class OnboardingViewModel : ObservableObject, IDisposable
{
    private readonly ISettingsManager _settingsManager;
    private readonly WidgetHostManager? _widgetHost;
    private readonly OnboardingSignInStep _signIn;
    private readonly OnboardingCustomizeStep _customize;
    private readonly OnboardingRenameStep _rename;
    private bool _widgetHostInitialized;
    private bool _completed;

    public OnboardingViewModel(ISettingsManager settingsManager, IProviderManager providerManager,
        IServiceProvider serviceProvider, IStartupManager startupManager, WidgetHostManager? widgetHost,
        TimeProvider timeProvider, IDeskbandAvailability deskbandAvailability)
    {
        _settingsManager = settingsManager;
        _widgetHost = widgetHost;
        _widgetHostInitialized = settingsManager.Current.OnboardingCompleted;

        _signIn = new OnboardingSignInStep(serviceProvider, providerManager);
        _customize = new OnboardingCustomizeStep(settingsManager.Current, startupManager, deskbandAvailability);
        if (settingsManager.Current.OnboardingCompleted)
        {
            _customize.LaunchOnStartup = startupManager.Registration != StartupRegistration.NotRegistered;
        }

        _rename = new OnboardingRenameStep(settingsManager, providerManager, timeProvider,
            () => _signIn.HasAnyLoggedIn);

        Steps = new OnboardingStepViewModel[]
        {
            new OnboardingStartStep(),
            _signIn,
            _rename,
            _customize,
        };

        _signIn.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(OnboardingSignInStep.IsSatisfied))
            {
                OnPropertyChanged(nameof(CanGoNext));
            }
        };

        _settingsManager.BeginEdit();
        UpdateStepStates();
    }

    public IReadOnlyList<OnboardingStepViewModel> Steps { get; }

    public AppConfig Config => _settingsManager.Current;

    /// <summary>Owner supplied by the window before Show, used for the auth dialogs.</summary>
    public Window? Owner { get; private set; }

    public OnboardingSignInStep SignIn => _signIn;

    public OnboardingCustomizeStep Customize => _customize;

    public OnboardingRenameStep Rename => _rename;

    [ObservableProperty]
    private int _currentIndex;

    public OnboardingStepViewModel CurrentStep => Steps[CurrentIndex];

    public bool CanGoBack => CurrentIndex > 0;

    public bool IsSignInStep => CurrentIndex == 1;

    public bool IsLastStep => CurrentIndex == Steps.Count - 1;

    public string NextText => CurrentIndex switch
    {
        0 => "Get started",
        _ when IsLastStep => "Finish",
        _ => "Next",
    };

    public bool CanGoNext => CurrentIndex switch
    {
        1 => _signIn.IsSatisfied,
        _ => true,
    };

    /// <summary>True once Finish has committed the session and marked onboarding complete.</summary>
    public bool IsCompleted => _completed;

    /// <summary>Raised after the edit session is committed and the wizard should close.</summary>
    public event EventHandler? Finished;

    partial void OnCurrentIndexChanged(int value)
    {
        UpdateStepStates();
        OnPropertyChanged(nameof(CurrentStep));
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(IsSignInStep));
        OnPropertyChanged(nameof(IsLastStep));
        OnPropertyChanged(nameof(NextText));
        OnPropertyChanged(nameof(CanGoNext));

        if (value == 2)
        {
            // The widget previews the bar choices live while they are made on this step and
            // stays up through the Customize step that follows.
            EnsureWidgetHostInitialized();
            _rename.Activate();
        }
        else if (value == 3)
        {
            EnsureWidgetHostInitialized();
        }
    }

    private void UpdateStepStates()
    {
        for (var i = 0; i < Steps.Count; i++)
        {
            Steps[i].IsCurrent = i == CurrentIndex;
            Steps[i].IsCompleted = i < CurrentIndex;
        }
    }

    public void AttachOwner(Window? owner)
    {
        Owner = owner;
        _signIn.AttachOwner(owner);
    }

    [RelayCommand]
    private void Next()
    {
        if (IsLastStep)
        {
            Finish();
            return;
        }

        CurrentIndex++;
    }

    [RelayCommand]
    private void Back()
    {
        if (CanGoBack)
        {
            CurrentIndex--;
        }
    }

    [RelayCommand]
    private void SkipSignIn()
    {
        _signIn.Skipped = true;
        CurrentIndex = 2;
    }

    [RelayCommand]
    private void BackToSignIn() => CurrentIndex = 1;

    [RelayCommand]
    private void Finish()
    {
        if (_completed) return;
        _completed = true;

        _rename.Deactivate();
        _settingsManager.CommitEdit();

        var config = _settingsManager.Current;
        config.OnboardingCompleted = true;
        _customize.ApplyLaunchDraft();
        EnsureWidgetHostInitialized();
        _settingsManager.Save();

        Finished?.Invoke(this, EventArgs.Empty);
    }

    private void EnsureWidgetHostInitialized()
    {
        if (_widgetHostInitialized) return;

        _widgetHostInitialized = true;
        _widgetHost?.Initialize();
    }

    public void Dispose() => _rename.Dispose();
}
