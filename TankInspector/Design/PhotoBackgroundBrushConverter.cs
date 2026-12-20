using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using Smellyriver.TankInspector.Export;

namespace Smellyriver.TankInspector.Design
{
    /// <summary>Photo mode: previews the chosen background behind the 3D view (checkerboard for transparent).</summary>
    public class PhotoBackgroundBrushConverter : IValueConverter
    {
        private static Brush _checkerboard;

        private static Color ToColor(int rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var colors = PhotoComposer.GetBackgroundColors(value as string ?? "dark");
            if (colors == null)
                return Checkerboard;
            var brush = new RadialGradientBrush(ToColor(colors[0]), ToColor(colors[1]))
            {
                Center = new Point(0.5, 0.45),
                GradientOrigin = new Point(0.5, 0.45),
                RadiusX = 0.75,
                RadiusY = 0.75,
            };
            brush.Freeze();
            return brush;
        }

        private static Brush Checkerboard
        {
            get
            {
                if (_checkerboard != null)
                    return _checkerboard;
                var group = new DrawingGroup();
                group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0x5A, 0x5E, 0x64)), null, new RectangleGeometry(new Rect(0, 0, 32, 32))));
                var dark = new SolidColorBrush(Color.FromRgb(0x3E, 0x42, 0x48));
                group.Children.Add(new GeometryDrawing(dark, null, new RectangleGeometry(new Rect(0, 0, 16, 16))));
                group.Children.Add(new GeometryDrawing(dark, null, new RectangleGeometry(new Rect(16, 16, 16, 16))));
                var brush = new DrawingBrush(group)
                {
                    TileMode = TileMode.Tile,
                    Viewport = new Rect(0, 0, 32, 32),
                    ViewportUnits = BrushMappingMode.Absolute,
                };
                brush.Freeze();
                _checkerboard = brush;
                return brush;
            }
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
