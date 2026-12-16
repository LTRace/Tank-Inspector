using System;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;

namespace Smellyriver.TankInspector.IO
{
	internal class TankIcon
    {
        public const string VirtualTankIconKey = "__VIRTUAL";

        private const string IconRelativePath = "gui/maps/icons/vehicle";
        private const string NormalPath = "";
        private const string ContourPath = "contour";
        private const string SmallPath = "small";


        private static readonly System.Collections.Generic.Dictionary<string, bool> IconFolderPresence
            = new System.Collections.Generic.Dictionary<string, bool>();

        /// <summary>
        /// Whether the gui package(s) of this client contain vehicle icons at the expected location at all.
        /// If they don't (layout changed in a future client), icon existence can't be used to filter vehicles.
        /// </summary>
        private static bool HasIconFolder(string databaseRootPath)
        {
            lock (IconFolderPresence)
            {
                if (!IconFolderPresence.TryGetValue(databaseRootPath, out bool present))
                {
                    var prefix = IconRelativePath + "/";
                    present = PackageStream.GetFileEntries(Path.Combine(databaseRootPath, PackageImage.GuiPackage))?
                                  .Any(e => e.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase) && e.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase))
                              ?? false;
                    IconFolderPresence[databaseRootPath] = present;
                }
                return present;
            }
        }

        public static bool Exists(string databaseRootPath, string hyphenKey, TankIconType type = TankIconType.Normal)
        {
            if (hyphenKey == VirtualTankIconKey)
                return true;

            if (PackageStream.IsFileExisted(Path.Combine(databaseRootPath, PackageImage.GuiPackage), TankIcon.GetEntryKey(hyphenKey, type)))
                return true;

            // fall back to "valid" when this client doesn't ship icons where we look for them,
            // otherwise every vehicle would be hidden
            return !TankIcon.HasIconFolder(databaseRootPath);
        }

        private static string GetEntryKey(string hyphenKey, TankIconType type)
        {
            return Path.Combine(IconRelativePath, TankIcon.GetVehicleIconSubpath(type), hyphenKey + ".png").Replace('\\', '/');
        }

        public static BitmapSource Load(string databaseRootPath, string hyphenKey, double dpi = 96, TankIconType type = TankIconType.Normal)
        {

            if (hyphenKey == VirtualTankIconKey)
                hyphenKey = "ussr-Observer";

            var path = TankIcon.GetEntryKey(hyphenKey, type);
            if (!PackageStream.IsFileExisted(Path.Combine(databaseRootPath, PackageImage.GuiPackage), path))
                return PackageImage.Load(databaseRootPath, PackageImage.GuiPackage, TankIcon.GetEntryKey("noImage", type));

            var image = PackageImage.Load(databaseRootPath, PackageImage.GuiPackage, path);
            if (image == null || type == TankIconType.Contour)
                return image;

            var cacheKey = databaseRootPath + "|" + path;
            lock (FittedIcons)
            {
                if (FittedIcons.TryGetValue(cacheKey, out var fitted))
                    return fitted;
            }

            // MS-1 has an ordinary icon in every client; noImage is the fallback reference
            var reference = PackageImage.Load(databaseRootPath, PackageImage.GuiPackage, TankIcon.GetEntryKey("ussr-R11_MS-1", type))
                            ?? PackageImage.Load(databaseRootPath, PackageImage.GuiPackage, TankIcon.GetEntryKey("noImage", type));
            var result = TankIcon.FitToStandardSize(image, reference) ?? image;
            lock (FittedIcons)
                FittedIcons[cacheKey] = result;
            return result;
        }

        private static readonly System.Collections.Generic.Dictionary<string, BitmapSource> FittedIcons
            = new System.Collections.Generic.Dictionary<string, BitmapSource>();

        /// <summary>
        /// Some event vehicles (Steel Hunter: Arlequin, Huragan, Walküre...) ship icons on a bigger canvas with the tank
        /// drawn on the right, which made them cover the name in the tech tree. Icons that aren't the standard size are
        /// trimmed to the tank and scaled down to fit the standard icon box.
        /// </summary>
        private static BitmapSource FitToStandardSize(BitmapSource image, BitmapSource reference)
        {
            try
            {
                if (reference == null)
                    return null;

                var bgra = new FormatConvertedBitmap(image, System.Windows.Media.PixelFormats.Bgra32, null, 0);
                var width = bgra.PixelWidth;
                var height = bgra.PixelHeight;
                var stride = width * 4;
                var pixels = new byte[stride * height];
                bgra.CopyPixels(pixels, stride, 0);

                int minX = width, minY = height, maxX = -1, maxY = -1;
                for (var y = 0; y < height; ++y)
                    for (var x = 0; x < width; ++x)
                        if (pixels[y * stride + x * 4 + 3] > 8)
                        {
                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }
                if (maxX < minX || maxY < minY)
                    return null;

                // only icons bigger than the standard box, or with the tank pushed far to the right, need fixing;
                // ordinary icons are left exactly as they are
                var oversized = width > reference.PixelWidth || height > reference.PixelHeight;
                var shiftedRight = minX > width * 0.3;
                if (!oversized && !shiftedRight)
                    return null;

                BitmapSource trimmed = new CroppedBitmap(bgra, new System.Windows.Int32Rect(minX, minY, maxX - minX + 1, maxY - minY + 1));

                var scale = Math.Min(1.0, Math.Min((double)reference.PixelWidth / trimmed.PixelWidth,
                                                   (double)reference.PixelHeight / trimmed.PixelHeight));
                if (scale < 1.0)
                    trimmed = new TransformedBitmap(trimmed, new System.Windows.Media.ScaleTransform(scale, scale));

                // same DPI as the other icons so Stretch="None" shows it at its pixel size
                var result = BitmapSource.Create(trimmed.PixelWidth, trimmed.PixelHeight, image.DpiX, image.DpiY,
                                                 System.Windows.Media.PixelFormats.Bgra32, null,
                                                 TankIcon.CopyAll(trimmed), trimmed.PixelWidth * 4);
                result.Freeze();
                return result;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static byte[] CopyAll(BitmapSource source)
        {
            var converted = source.Format == System.Windows.Media.PixelFormats.Bgra32
                ? source
                : new FormatConvertedBitmap(source, System.Windows.Media.PixelFormats.Bgra32, null, 0);
            var stride = converted.PixelWidth * 4;
            var pixels = new byte[stride * converted.PixelHeight];
            converted.CopyPixels(pixels, stride, 0);
            return pixels;
        }

        private static string GetVehicleIconSubpath(TankIconType type)
        {
            switch (type)
            {
                case TankIconType.Contour:
                    return ContourPath;
                case TankIconType.Small:
                    return SmallPath;
                case TankIconType.Normal:
                    return NormalPath;
                default:
                    return "";
            }
        }
    }
}
