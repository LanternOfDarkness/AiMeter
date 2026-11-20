using System.Globalization;
using System.Windows.Data;

namespace AiMeter.Converters;

/// <summary>True when the bound width is at least the threshold given as the parameter.</summary>
public class WidthAtLeastConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not double width || double.IsNaN(width) || width < 0) return false;

        var threshold = 0d;
        if (parameter is string s)
        {
            double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out threshold);
        }

        return width >= threshold;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
