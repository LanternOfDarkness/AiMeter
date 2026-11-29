using System.Collections;
using System.Collections.Specialized;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace AiMeter.Views.Controls;

public partial class MetricOptionsEditor : UserControl
{
    public static readonly DependencyProperty ItemsSourceProperty = DependencyProperty.Register(
        nameof(ItemsSource), typeof(IEnumerable), typeof(MetricOptionsEditor),
        new PropertyMetadata(null, OnItemsSourceChanged));

    public static readonly DependencyProperty ColorPresetsProperty = DependencyProperty.Register(
        nameof(ColorPresets), typeof(IEnumerable), typeof(MetricOptionsEditor),
        new PropertyMetadata(null));

    public static readonly DependencyProperty ShowValuesProperty = DependencyProperty.Register(
        nameof(ShowValues), typeof(bool), typeof(MetricOptionsEditor),
        new PropertyMetadata(false));

    private static readonly DependencyPropertyKey IsEmptyPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(IsEmpty), typeof(bool), typeof(MetricOptionsEditor), new PropertyMetadata(true));

    public static readonly DependencyProperty IsEmptyProperty = IsEmptyPropertyKey.DependencyProperty;

    public MetricOptionsEditor()
    {
        InitializeComponent();
    }

    public IEnumerable? ItemsSource
    {
        get => (IEnumerable?)GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public IEnumerable? ColorPresets
    {
        get => (IEnumerable?)GetValue(ColorPresetsProperty);
        set => SetValue(ColorPresetsProperty, value);
    }

    public bool ShowValues
    {
        get => (bool)GetValue(ShowValuesProperty);
        set => SetValue(ShowValuesProperty, value);
    }

    public bool IsEmpty => (bool)GetValue(IsEmptyProperty);

    private static void OnItemsSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var editor = (MetricOptionsEditor)d;
        if (e.OldValue is INotifyCollectionChanged oldItems)
        {
            oldItems.CollectionChanged -= editor.OnItemsChanged;
        }

        if (e.NewValue is INotifyCollectionChanged newItems)
        {
            newItems.CollectionChanged += editor.OnItemsChanged;
        }

        editor.UpdateIsEmpty();
    }

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateIsEmpty();

    private void UpdateIsEmpty()
    {
        var count = ItemsSource switch
        {
            null => 0,
            ICollection collection => collection.Count,
            IEnumerable items => items.Cast<object>().Count(),
        };
        SetValue(IsEmptyPropertyKey, count == 0);
    }
}
