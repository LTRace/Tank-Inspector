using System;

namespace Smellyriver.TankInspector.Export
{
    /// <summary>
    /// Pixel work for photo mode and the armour export: backgrounds, compositing a render over them, and cropping to
    /// the tank. All images are BGRA8, top row first.
    /// </summary>
    internal static class PhotoComposer
    {
        public static readonly string[] BackgroundKeys = { "transparent", "dark", "light", "warm", "white", "green" };

        /// <summary>Inner and outer colour (RGB) of a background's radial gradient; null for transparent.</summary>
        public static int[] GetBackgroundColors(string key)
        {
            switch (key)
            {
                case "transparent": return null;
                case "light": return new[] { 0xF5F5F5, 0xB3B7BC };
                case "warm": return new[] { 0x4E2E1C, 0x0B0807 };
                case "white": return new[] { 0xFFFFFF, 0xFFFFFF };
                case "green": return new[] { 0x00B140, 0x00B140 };
                default: return new[] { 0x3C4149, 0x0C0E11 };      // dark studio
            }
        }

        /// <summary>
        /// Renders from the 3D view normally have a transparent background. If this one doesn't (every pixel opaque),
        /// pixels matching the corner colour are made transparent instead.
        /// </summary>
        public static void EnsureTransparentBackground(byte[] px, int width, int height)
        {
            for (var i = 3; i < px.Length; i += 4)
                if (px[i] < 250)
                    return;
            byte b = px[0], g = px[1], r = px[2];
            for (var i = 0; i < px.Length; i += 4)
                if (Math.Abs(px[i] - b) <= 3 && Math.Abs(px[i + 1] - g) <= 3 && Math.Abs(px[i + 2] - r) <= 3)
                    px[i + 3] = 0;
        }

        /// <summary>Puts the (transparent-background) render over the chosen background, in place.</summary>
        public static void ApplyBackground(byte[] px, int width, int height, string key)
        {
            var colors = GetBackgroundColors(key);
            if (colors == null)
                return;
            int ir = (colors[0] >> 16) & 0xFF, ig = (colors[0] >> 8) & 0xFF, ib = colors[0] & 0xFF;
            int or = (colors[1] >> 16) & 0xFF, og = (colors[1] >> 8) & 0xFF, ob = colors[1] & 0xFF;
            var cx = width * 0.5;
            var cy = height * 0.45;
            var radius = Math.Sqrt(width * width + height * height) * 0.55;
            for (var y = 0; y < height; ++y)
            {
                for (var x = 0; x < width; ++x)
                {
                    var i = (y * width + x) * 4;
                    var t = Math.Min(1.0, Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) / radius);
                    t = t * t * (3 - 2 * t);
                    var br = ir + (or - ir) * t;
                    var bg = ig + (og - ig) * t;
                    var bb = ib + (ob - ib) * t;
                    var a = px[i + 3] / 255.0;
                    px[i] = (byte)(px[i] * a + bb * (1 - a) + 0.5);
                    px[i + 1] = (byte)(px[i + 1] * a + bg * (1 - a) + 0.5);
                    px[i + 2] = (byte)(px[i + 2] * a + br * (1 - a) + 0.5);
                    px[i + 3] = 255;
                }
            }
        }

        /// <summary>Bounds of the non-transparent pixels, with a margin; false if the image is empty.</summary>
        public static bool TryGetContentBounds(byte[] px, int width, int height, int margin, out int left, out int top, out int right, out int bottom)
        {
            left = width;
            top = height;
            right = -1;
            bottom = -1;
            for (var y = 0; y < height; ++y)
                for (var x = 0; x < width; ++x)
                    if (px[(y * width + x) * 4 + 3] > 8)
                    {
                        if (x < left) left = x;
                        if (x > right) right = x;
                        if (y < top) top = y;
                        if (y > bottom) bottom = y;
                    }
            if (right < 0)
                return false;
            left = Math.Max(0, left - margin);
            top = Math.Max(0, top - margin);
            right = Math.Min(width - 1, right + margin);
            bottom = Math.Min(height - 1, bottom + margin);
            return true;
        }

        public static byte[] Crop(byte[] px, int width, int left, int top, int cropWidth, int cropHeight)
        {
            var result = new byte[cropWidth * cropHeight * 4];
            for (var y = 0; y < cropHeight; ++y)
                Buffer.BlockCopy(px, ((top + y) * width + left) * 4, result, y * cropWidth * 4, cropWidth * 4);
            return result;
        }

        /// <summary>Output size for a photo: width from the setting, height from the aspect; both capped at 8192.</summary>
        public static void GetPhotoSize(string aspect, int requestedWidth, double viewWidth, double viewHeight, out int width, out int height)
        {
            double ratio;   // height / width
            switch (aspect)
            {
                case "16:9": ratio = 9.0 / 16.0; break;
                case "21:9": ratio = 9.0 / 21.0; break;
                case "4:3": ratio = 3.0 / 4.0; break;
                case "1:1": ratio = 1.0; break;
                case "9:16": ratio = 16.0 / 9.0; break;
                default: ratio = viewWidth > 0 && viewHeight > 0 ? viewHeight / viewWidth : 9.0 / 16.0; break;
            }
            width = Math.Max(256, Math.Min(8192, requestedWidth));
            height = (int)Math.Round(width * ratio);
            if (height > 8192)
            {
                height = 8192;
                width = (int)Math.Round(height / ratio);
            }
            height = Math.Max(1, height);
        }
    }
}
