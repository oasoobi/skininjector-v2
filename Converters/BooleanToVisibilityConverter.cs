using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;
using System;

namespace skininjector_v2.Converters
{
    public sealed class BooleanToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, string language)
        {
            bool isVisible = value is bool flag && flag;
            if (string.Equals(parameter?.ToString(), "Invert", StringComparison.OrdinalIgnoreCase))
                isVisible = !isVisible;

            return isVisible ? Visibility.Visible : Visibility.Collapsed;
        }

        public object ConvertBack(object value, Type targetType, object parameter, string language) =>
            value is Visibility visibility && visibility == Visibility.Visible;
    }
}
