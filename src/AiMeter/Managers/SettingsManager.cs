using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using AiMeter.Models;
using Microsoft.Extensions.Logging;

namespace AiMeter.Managers;

public class SettingsManager : ISettingsManager
{
    private static readonly JsonSerializerOptions FullOptions = CreateSerializerOptions(includeRuntimeState: true);
    private static readonly JsonSerializerOptions UserSettingsOptions = CreateSerializerOptions(includeRuntimeState: false);

    private readonly string _settingsFilePath;
    private readonly ILogger<SettingsManager>? _logger;
    private AppConfig? _snapshot;
    private bool _hasPendingChanges;

    public AppConfig Current { get; private set; }

    public bool IsEditing => _snapshot != null;

    public bool HasPendingChanges => _hasPendingChanges;

    public event EventHandler? PendingChangesChanged;

    public SettingsManager(ILogger<SettingsManager>? logger = null)
        : this(DefaultSettingsPath(), logger, createDirectory: true)
    {
    }

    public SettingsManager(string settingsFilePath, ILogger<SettingsManager>? logger = null)
        : this(settingsFilePath, logger, createDirectory: false)
    {
    }

    private SettingsManager(string settingsFilePath, ILogger<SettingsManager>? logger, bool createDirectory)
    {
        _settingsFilePath = settingsFilePath;
        _logger = logger;

        if (createDirectory)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(settingsFilePath)!);
        }

        Current = new AppConfig();
        Current.PropertyChanged += OnCurrentPropertyChanged;
        Load();
    }

    private static string DefaultSettingsPath()
    {
        var appDataFolder = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(appDataFolder, "AiMeter", "settings.json");
    }

    public void Load()
    {
        if (File.Exists(_settingsFilePath))
        {
            try
            {
                var json = File.ReadAllText(_settingsFilePath);
                var loadedConfig = JsonSerializer.Deserialize<AppConfig>(json);
                if (loadedConfig != null)
                {
                    CopySettings(loadedConfig, Current, includeRuntime: true);
                    UpdatePendingChanges();
                }
            }
            catch (Exception ex)
            {
                // Fallback to defaults on error
                _logger?.LogError(ex, "Error loading settings from {Path}", _settingsFilePath);
            }
        }
        else
        {
            // First run: no settings file yet. Do not write it here; finishing the first-launch
            // wizard persists it.
            Current.OnboardingCompleted = false;
        }
    }

    public void Save()
    {
        try
        {
            var toWrite = Current;
            if (_snapshot != null)
            {
                // Another writer (widget drag, layout toggle) during an edit must persist the
                // committed user settings, never the live preview, plus the current runtime state.
                toWrite = Clone(Current);
                CopySettings(_snapshot, toWrite, includeRuntime: false);
            }

            var json = JsonSerializer.Serialize(toWrite, FullOptions);
            File.WriteAllText(_settingsFilePath, json);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Error saving settings to {Path}", _settingsFilePath);
        }
    }

    public void ApplyPersistentSetting(Action<AppConfig> apply)
    {
        apply(Current);
        if (_snapshot != null)
        {
            apply(_snapshot);
        }

        UpdatePendingChanges();
    }

    public void BeginEdit()
    {
        if (_snapshot != null) return;

        var selected = Current.SelectedMetrics;
        if (selected != null)
        {
            var filtered = new List<string>(selected.Count);
            foreach (var name in selected)
            {
                if (!ProviderManager.IsPlaceholderMetric(name))
                {
                    filtered.Add(name);
                }
            }

            if (filtered.Count != selected.Count)
            {
                Current.SelectedMetrics = filtered;
            }
        }

        _snapshot = Clone(Current);
    }

    public void CommitEdit()
    {
        if (_snapshot == null) return;

        _snapshot = null;
        Save();
        UpdatePendingChanges();
    }

    public void CancelEdit()
    {
        if (_snapshot == null) return;

        // Metrics discovered during the edit were auto-selected by ProviderManager. They are
        // not in the snapshot, so a plain restore would hide them forever even though
        // SeenMetrics (runtime state) remembers them. Keep their current selection.
        var snapshotSeenMetrics = _snapshot.SeenMetrics;
        var selectedBeforeRestore = Current.SelectedMetrics ?? new List<string>();
        var newlySeen = new List<string>();
        foreach (var name in Current.SeenMetrics ?? new List<string>())
        {
            if (snapshotSeenMetrics == null || !snapshotSeenMetrics.Contains(name))
            {
                newlySeen.Add(name);
            }
        }

        CopySettings(_snapshot, Current, includeRuntime: false);

        var selectedAfterRestore = Current.SelectedMetrics ?? new List<string>();
        var kept = new List<string>(selectedAfterRestore);
        foreach (var name in newlySeen)
        {
            if (selectedBeforeRestore.Contains(name) && !kept.Contains(name))
            {
                kept.Add(name);
            }
        }

        // Assign a new list so the metric-setting PropertyChanged (and therefore the widget
        // refilter) runs once with the reconciled selection.
        if (kept.Count != selectedAfterRestore.Count)
        {
            Current.SelectedMetrics = kept;
        }

        _snapshot = null;
        UpdatePendingChanges();
    }

    private void OnCurrentPropertyChanged(object? sender, PropertyChangedEventArgs e) => UpdatePendingChanges();

    private void UpdatePendingChanges()
    {
        var pending = _snapshot != null && !UserSettingsEqual(Current, _snapshot);
        if (pending == _hasPendingChanges) return;

        _hasPendingChanges = pending;
        PendingChangesChanged?.Invoke(this, EventArgs.Empty);
    }

    private static bool UserSettingsEqual(AppConfig a, AppConfig b)
    {
        var left = JsonSerializer.SerializeToNode(a, UserSettingsOptions);
        var right = JsonSerializer.SerializeToNode(b, UserSettingsOptions);
        return JsonNode.DeepEquals(left, right);
    }

    /// <summary>
    /// Copies every writable property from <paramref name="from"/> onto <paramref name="to"/>.
    /// Runtime state is skipped when <paramref name="includeRuntime"/> is false, which is what
    /// an edit-session restore wants: it must not move the widget or forget sessions.
    /// </summary>
    private static void CopySettings(AppConfig from, AppConfig to, bool includeRuntime)
    {
        foreach (var property in typeof(AppConfig).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!property.CanRead || !property.CanWrite) continue;
            if (!includeRuntime && property.IsDefined(typeof(RuntimeStateAttribute), inherit: true)) continue;
            property.SetValue(to, property.GetValue(from));
        }
    }

    /// <summary>Deep copy via JSON so list/dictionary members are never shared references.</summary>
    private static AppConfig Clone(AppConfig config)
    {
        var json = JsonSerializer.Serialize(config, FullOptions);
        return JsonSerializer.Deserialize<AppConfig>(json, FullOptions) ?? new AppConfig();
    }

    private static JsonSerializerOptions CreateSerializerOptions(bool includeRuntimeState)
    {
        var options = new JsonSerializerOptions { WriteIndented = true };
        options.TypeInfoResolver = new DefaultJsonTypeInfoResolver
        {
            Modifiers =
            {
                typeInfo =>
                {
                    if (includeRuntimeState || typeInfo.Kind != JsonTypeInfoKind.Object) return;

                    for (var i = typeInfo.Properties.Count - 1; i >= 0; i--)
                    {
                        if (typeInfo.Properties[i].AttributeProvider?.IsDefined(typeof(RuntimeStateAttribute), inherit: true) == true)
                        {
                            typeInfo.Properties.RemoveAt(i);
                        }
                    }
                }
            }
        };
        return options;
    }
}
