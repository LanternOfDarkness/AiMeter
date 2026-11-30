using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using AiMeter.Interop;
using AiMeter.ViewModels;

namespace AiMeter.Views;

public partial class SettingsWindow : Window
{
    /// <summary>Section id → the sheet element that carries it (built on Loaded).</summary>
    private readonly Dictionary<string, FrameworkElement> _sectionElements = new(StringComparer.Ordinal);

    /// <summary>Set while a programmatic selection/scroll is in flight, so the spy doesn't fight it.</summary>
    private readonly DispatcherTimer _spySuppression = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private bool _suppressSpy;

    /// <summary>Guards ListBox selection changes this window causes itself (spy, filter).</summary>
    private bool _suppressNav;

    public SettingsWindow(SettingsViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;

        // Applied here (not the ctor) so the HWND is only created when the window is
        // actually shown - avoids leaving a hidden, ghost HWND behind for this DI singleton.
        SourceInitialized += (s, e) => DarkTitleBar.ApplyToHwnd(new WindowInteropHelper(this).Handle);

        // A singleton window must never actually Close() (that disposes it for the rest of
        // the app lifetime), so intercept the X-button and route it through the VM.
        Closing += OnClosing;
        PreviewKeyDown += OnPreviewKeyDown;

        // The VM asks for a clean close (X or Esc without pending changes) by raising this;
        // the window is the only thing that can hide itself.
        viewModel.CloseRequested += (s, e) => Hide();

        _spySuppression.Tick += (s, e) =>
        {
            _spySuppression.Stop();
            _suppressSpy = false;
        };

        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        Loaded += OnLoaded;
    }

    /// <summary>
    /// Shows the singleton settings window, or activates it if already open. Opening starts an
    /// edit session so Cancel can restore the committed values.
    /// </summary>
    public void ShowOrActivate()
    {
        if (DataContext is SettingsViewModel vm)
        {
            // The window is hidden, not recreated, so its index filter would otherwise survive.
            vm.SearchText = "";
            vm.BeginEditSession();
        }

        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _sectionElements.Clear();
        foreach (var child in SectionsHost.Children)
        {
            if (child is FrameworkElement { Tag: string id } element)
            {
                _sectionElements[id] = element;
            }
        }

        // A reopened window keeps the last filter; re-apply whatever the VM currently holds.
        ApplyFilter();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingsViewModel.SearchText))
        {
            ApplyFilter();
        }
    }

    /// <summary>
    /// Hides the sheet sections the index filter drops, using the same predicate as the VM's
    /// view filter, and shows the empty-state hint when nothing is left.
    /// </summary>
    private void ApplyFilter()
    {
        if (DataContext is not SettingsViewModel vm) return;

        var visible = 0;
        _suppressNav = true;
        try
        {
            foreach (var section in vm.Sections)
            {
                if (!_sectionElements.TryGetValue(section.Id, out var element)) continue;

                var matches = MatchesSearch(section, vm.SearchText);
                element.Visibility = matches ? Visibility.Visible : Visibility.Collapsed;
                if (matches) visible++;
            }
        }
        finally
        {
            _suppressNav = false;
        }

        NoMatchesPanel.Visibility = visible == 0 ? Visibility.Visible : Visibility.Collapsed;

        SuppressSpy();
        SheetScroll.ScrollToTop();
    }

    private static bool MatchesSearch(SettingsViewModel.SectionInfo section, string? searchText) =>
        string.IsNullOrEmpty(searchText)
        || section.SearchText.Contains(searchText, StringComparison.OrdinalIgnoreCase);

    /// <summary>An index click (or the filter's fallback selection) scrolls the sheet to that section.</summary>
    private void OnIndexSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressNav || DataContext is not SettingsViewModel vm) return;

        var section = vm.SelectedSection ?? IndexList.SelectedItem as SettingsViewModel.SectionInfo;
        if (section is null || !_sectionElements.TryGetValue(section.Id, out var element)) return;
        if (element.Visibility != Visibility.Visible) return;

        SuppressSpy();
        element.BringIntoView();
    }

    /// <summary>
    /// Scroll spy: highlight the last visible section whose top has reached the viewport top.
    /// Filtered-out sections are skipped, otherwise a collapsed one would always win.
    /// </summary>
    private void OnSheetScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (_suppressSpy || DataContext is not SettingsViewModel vm) return;

        SettingsViewModel.SectionInfo? current = null;
        var topmost = double.NegativeInfinity;

        foreach (var section in vm.Sections)
        {
            if (!_sectionElements.TryGetValue(section.Id, out var element)) continue;
            if (element.Visibility != Visibility.Visible) continue;

            var top = element.TranslatePoint(new Point(0, 0), SheetScroll).Y;
            if (top <= 80 && top >= topmost)
            {
                topmost = top;
                current = section;
            }
        }

        // At the bottom edge a short last section never reaches the 80 px line, so prefer it.
        if (SheetScroll.ScrollableHeight > 0 && e.VerticalOffset >= SheetScroll.ScrollableHeight - 1)
        {
            SettingsViewModel.SectionInfo? lastVisible = null;
            foreach (var section in vm.Sections)
            {
                if (!_sectionElements.TryGetValue(section.Id, out var element)) continue;
                if (element.Visibility != Visibility.Visible) continue;

                lastVisible = section;
            }

            if (lastVisible is not null) current = lastVisible;
        }

        if (current is null || ReferenceEquals(vm.SelectedSection, current)) return;

        _suppressNav = true;
        try
        {
            vm.SelectedSection = current;
        }
        finally
        {
            _suppressNav = false;
        }
    }

    private void SuppressSpy()
    {
        _suppressSpy = true;
        _spySuppression.Stop();
        _spySuppression.Start();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        e.Cancel = true;
        if (DataContext is SettingsViewModel vm)
        {
            vm.RequestCloseCommand.Execute(null);
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not SettingsViewModel vm) return;

        if (e.Key == Key.Escape)
        {
            if (vm.IsConfirmBarVisible)
            {
                vm.KeepEditingCommand.Execute(null);
            }
            else
            {
                vm.RequestCloseCommand.Execute(null);
            }

            e.Handled = true;
        }
        else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        {
            vm.SaveCommand.Execute(this);
            e.Handled = true;
        }
    }
}
