using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace AMUpdate.Views;

/// <summary>True becomes false and false becomes true, for bindings such as "enabled when not busy" or "shown when there's nothing".</summary>
public sealed class NotConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        targetType == typeof(Visibility) ? value is true ? Visibility.Collapsed : Visibility.Visible : value is not true;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
}
