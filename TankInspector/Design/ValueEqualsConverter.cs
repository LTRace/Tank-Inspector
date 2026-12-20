using System;
using System.Globalization;
using System.Windows.Data;

namespace Smellyriver.TankInspector.Design
{
    /// <summary>Binds a group of radio buttons to one value: checked when the value equals ConverterParameter.</summary>
    public class ValueEqualsConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => string.Equals(System.Convert.ToString(value, CultureInfo.InvariantCulture), System.Convert.ToString(parameter, CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (!(value is bool b) || !b)
                return Binding.DoNothing;
            if (targetType == typeof(int) && int.TryParse(System.Convert.ToString(parameter, CultureInfo.InvariantCulture), out var i))
                return i;
            return System.Convert.ToString(parameter, CultureInfo.InvariantCulture);
        }
    }
}
