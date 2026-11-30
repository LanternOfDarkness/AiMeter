using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using AiMeter.Interop;

namespace AiMeter.Views;

/// <summary>
/// Confirmation before the in-app uninstall (plan 0017 D7). The caller sets <see cref="Window.Owner"/>
/// and reads <see cref="Window.DialogResult"/> after <see cref="Window.ShowDialog"/>; cancel, Esc
/// and the title-bar close all leave it false or null.
/// </summary>
public partial class UninstallConfirmWindow : Window
{
    public UninstallConfirmWindow(IEnumerable<string> removals)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => DarkTitleBar.ApplyToHwnd(new WindowInteropHelper(this).Handle);

        var items = removals?.ToArray() ?? Array.Empty<string>();
        Removals = items.Length == 0 ? Array.Empty<string>() : items;
        DataContext = this;
    }

    public IReadOnlyList<string> Removals { get; }

    private void Uninstall_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
