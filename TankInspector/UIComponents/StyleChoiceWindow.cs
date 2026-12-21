using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Smellyriver.TankInspector.UIComponents
{
    /// <summary>Small dark dialog: which 3D style to export (only shown for tanks that have styles).</summary>
    internal static class StyleChoiceWindow
    {
        private static readonly Brush Panel = new SolidColorBrush(Color.FromRgb(0x1C, 0x1F, 0x24));
        private static readonly Brush Text = new SolidColorBrush(Color.FromRgb(0xE6, 0xE8, 0xEB));
        private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA0, 0xA8));
        private static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0xE0, 0x66, 0x2A));
        private static readonly Brush Option = new SolidColorBrush(Color.FromRgb(0x2A, 0x2E, 0x34));

        /// <summary>Returns the chosen style, or null when cancelled.</summary>
        public static StyleOption Ask(string tankName, IList<StyleOption> styles, StyleOption current)
        {
            var window = new Window
            {
                Title = "Export 3D model",
                SizeToContent = SizeToContent.WidthAndHeight,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = Application.Current?.MainWindow,
                Background = Panel,
                ShowInTaskbar = false,
            };

            var root = new StackPanel { Margin = new Thickness(18, 14, 18, 14), MinWidth = 320 };
            root.Children.Add(new TextBlock
            {
                Text = tankName,
                Foreground = Text,
                FontSize = 18,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 2),
            });
            root.Children.Add(new TextBlock
            {
                Text = "This tank has 3D styles. Which look should be exported?",
                Foreground = Muted,
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 10),
            });

            StyleOption chosen = null;
            var group = "ExportStyle" + System.Guid.NewGuid().ToString("N");
            var buttons = new List<RadioButton>();
            foreach (var style in styles)
            {
                var radio = new RadioButton
                {
                    Content = style.ModelSet == null ? style.Name + " (no 3D style)" : style.Name,
                    GroupName = group,
                    Foreground = Text,
                    FontSize = 13,
                    Margin = new Thickness(0, 3, 0, 3),
                    IsChecked = style == current || (current == null && style == styles[0]),
                    Tag = style,
                };
                buttons.Add(radio);
                root.Children.Add(radio);
            }

            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            var ok = new Button
            {
                Content = "Export",
                IsDefault = true,
                MinWidth = 90,
                Padding = new Thickness(10, 4, 10, 4),
                Background = Accent,
                Foreground = Brushes.White,
                BorderBrush = Accent,
                FontWeight = FontWeights.Bold,
            };
            var cancel = new Button
            {
                Content = "Cancel",
                IsCancel = true,
                MinWidth = 80,
                Padding = new Thickness(10, 4, 10, 4),
                Margin = new Thickness(8, 0, 0, 0),
                Background = Option,
                Foreground = Text,
                BorderBrush = Option,
            };
            ok.Click += (s, e) =>
            {
                foreach (var radio in buttons)
                    if (radio.IsChecked == true)
                        chosen = (StyleOption)radio.Tag;
                window.DialogResult = true;
            };
            row.Children.Add(ok);
            row.Children.Add(cancel);
            root.Children.Add(row);
            window.Content = root;

            return window.ShowDialog() == true ? chosen : null;
        }
    }
}
