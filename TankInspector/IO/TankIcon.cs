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
            if (PackageStream.IsFileExisted(Path.Combine(databaseRootPath, PackageImage.GuiPackage), path))
                return PackageImage.Load(databaseRootPath, PackageImage.GuiPackage, path);
	        return PackageImage.Load(databaseRootPath, PackageImage.GuiPackage, TankIcon.GetEntryKey("noImage", type));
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
