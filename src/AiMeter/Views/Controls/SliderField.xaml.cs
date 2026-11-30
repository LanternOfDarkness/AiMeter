using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace AiMeter.Views.Controls;

/// <summary>
/// Slider + live value chip, the row control of the settings sheet (plan 0016).
/// </summary>
public partial class SliderField : UserControl
{
    private static readonly Color AccentColor = Color.FromRgb(0x7C, 0x6C, 0xFF);
    private static readonly Color RestColor = Color.FromRgb(0x3E, 0x3E, 0x44);

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(SliderField),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnValueChanged));

    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
        nameof(Minimum), typeof(double), typeof(SliderField), new PropertyMetadata(0.0, OnRangeChanged));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(SliderField), new PropertyMetadata(10.0, OnRangeChanged));

    public static readonly DependencyProperty StringFormatProperty = DependencyProperty.Register(
        nameof(StringFormat), typeof(string), typeof(SliderField), new PropertyMetadata(null, OnStringFormatChanged));

    public static readonly DependencyProperty TickFrequencyProperty = DependencyProperty.Register(
        nameof(TickFrequency), typeof(double), typeof(SliderField), new PropertyMetadata(1.0));

    public static readonly DependencyProperty IsSnapToTickEnabledProperty = DependencyProperty.Register(
        nameof(IsSnapToTickEnabled), typeof(bool), typeof(SliderField), new PropertyMetadata(false));

    private static readonly DependencyPropertyKey TrackFillPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(TrackFill), typeof(Brush), typeof(SliderField), new PropertyMetadata(null));

    public static readonly DependencyProperty TrackFillProperty = TrackFillPropertyKey.DependencyProperty;

    public SliderField()
    {
        InitializeComponent();
        ApplyChipFormat();
        UpdateTrackFill();
    }

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public double Minimum
    {
        get => (double)GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    /// <summary>Composite format for the chip, e.g. <c>{0:P0}</c> or <c>{0:0}px</c>.</summary>
    public string? StringFormat
    {
        get => (string?)GetValue(StringFormatProperty);
        set => SetValue(StringFormatProperty, value);
    }

    public double TickFrequency
    {
        get => (double)GetValue(TickFrequencyProperty);
        set => SetValue(TickFrequencyProperty, value);
    }

    public bool IsSnapToTickEnabled
    {
        get => (bool)GetValue(IsSnapToTickEnabledProperty);
        set => SetValue(IsSnapToTickEnabledProperty, value);
    }

    /// <summary>Set by this control, read by the slider template's track background.</summary>
    public Brush? TrackFill => (Brush?)GetValue(TrackFillProperty);

    private static void OnValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((SliderField)d).UpdateTrackFill();

    private static void OnRangeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((SliderField)d).UpdateTrackFill();

    private static void OnStringFormatChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((SliderField)d).ApplyChipFormat();

    private void ApplyChipFormat()
    {
        var format = string.IsNullOrWhiteSpace(StringFormat) ? "{0}" : StringFormat;
        Chip.SetBinding(TextBlock.TextProperty, new Binding(nameof(Value))
        {
            Source = this,
            StringFormat = format,
        });
    }

    /// <summary>Accent up to the value, dark grey after it — the mockup's <c>--fill</c> gradient.</summary>
    private void UpdateTrackFill()
    {
        var range = Maximum - Minimum;
        var ratio = range > 0 ? Math.Clamp((Value - Minimum) / range, 0, 1) : 0;

        var fill = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        fill.GradientStops.Add(new GradientStop(AccentColor, 0));
        fill.GradientStops.Add(new GradientStop(AccentColor, ratio));
        fill.GradientStops.Add(new GradientStop(RestColor, ratio));
        fill.GradientStops.Add(new GradientStop(RestColor, 1));
        fill.Freeze();

        SetValue(TrackFillPropertyKey, fill);
    }
}
