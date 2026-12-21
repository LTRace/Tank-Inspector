using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Smellyriver.TankInspector.UIComponents
{
    /// <summary>
    /// Caches an element (and any pixel-shader effects inside it) as a bitmap at the monitor's DPI.
    /// WPF otherwise re-runs every effect on every frame the window is redrawn: with the 3D view
    /// updating each frame, or while the tech tree scrolls, dozens of button effects made the UI slow.
    /// The cache is only redrawn when the element itself changes (hover, press, new content).
    /// Usage: ui:PerfCache.Enabled="True" (also as a Style setter).
    /// </summary>
    public static class PerfCache
    {
        public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
            "Enabled", typeof(bool), typeof(PerfCache), new PropertyMetadata(false, OnEnabledChanged));

        public static bool GetEnabled(DependencyObject d) => (bool)d.GetValue(EnabledProperty);
        public static void SetEnabled(DependencyObject d, bool value) => d.SetValue(EnabledProperty, value);

        private static readonly Dictionary<double, BitmapCache> Caches = new Dictionary<double, BitmapCache>();

        private static BitmapCache CacheFor(double scale)
        {
            scale = Math.Round(Math.Max(1.0, scale), 2);
            if (!Caches.TryGetValue(scale, out var cache))
            {
                cache = new BitmapCache(scale) { SnapsToDevicePixels = true };
                cache.Freeze();
                Caches[scale] = cache;
            }
            return cache;
        }

        private static void OnEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (!(d is FrameworkElement element))
                return;

            element.Loaded -= Element_Loaded;

            if ((bool)e.NewValue)
            {
                element.Loaded += Element_Loaded;
                if (element.IsLoaded)
                    Apply(element);
            }
            else
            {
                element.ClearValue(UIElement.CacheModeProperty);
            }
        }

        private static void Element_Loaded(object sender, RoutedEventArgs e) => Apply((FrameworkElement)sender);

        private static void Apply(FrameworkElement element)
        {
            double scale = 1.0;
            try { scale = VisualTreeHelper.GetDpi(element).DpiScaleX; } catch { }
            element.CacheMode = CacheFor(scale);
        }
    }
}
