using Smellyriver.TankInspector.Modeling;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media.Imaging;

namespace Smellyriver.TankInspector.IO
{
	internal class ShellIcon
    {
        private const string IconRelativePath = "gui/maps/icons/shell";

        // current clients keep the icons in size folders with lower-case names; the old flat upper-case ones are last
        private static readonly string[] SizeFolders = { "x64x64", "medium", "big", "large", "small" };

        public static BitmapSource Load(string databaseRootPath, Shell shell, double dpi = 96)
        {
            if (shell == null)
                return null;

            var packageFile = Path.Combine(databaseRootPath, PackageImage.GuiPackage);

            foreach (var name in ShellIcon.GetCandidateNames(shell))
            {
                foreach (var folder in SizeFolders)
                {
                    var entryKey = $"{IconRelativePath}/{folder}/{name}.png";
                    if (PackageStream.IsFileExisted(packageFile, entryKey))
                        return PackageImage.Load(databaseRootPath, PackageImage.GuiPackage, entryKey, dpi);
                }

                var legacyKey = $"{IconRelativePath}/{name.ToUpperInvariant()}.png";
                if (PackageStream.IsFileExisted(packageFile, legacyKey))
                    return PackageImage.Load(databaseRootPath, PackageImage.GuiPackage, legacyKey, dpi);
            }

            return null;
        }

        private static IEnumerable<string> GetCandidateNames(Shell shell)
        {
            // 1. the icon named in shells.xml ("ap_cr_premium" -> "armor_piercing_cr_premium")
            var fromIcon = ShellIcon.ExpandIconName(shell.Icon);
            if (fromIcon != null)
                yield return fromIcon;

            // 2. the plain icon for the shell kind
            var fromType = ShellIcon.GetTypeName(shell.Type);
            if (fromType != null && fromType != fromIcon)
                yield return fromType;
        }

        private static string ExpandIconName(string icon)
        {
            if (string.IsNullOrWhiteSpace(icon))
                return null;

            icon = icon.Trim().ToLowerInvariant();
            var separator = icon.IndexOf('_');
            var head = separator < 0 ? icon : icon.Substring(0, separator);
            var tail = separator < 0 ? string.Empty : icon.Substring(separator);

            switch (head)
            {
                case "ap":
                    return "armor_piercing" + tail;
                case "he":
                    return "high_explosive" + tail;
                case "hc":
                    return "hollow_charge" + tail;
                default:
                    return icon;
            }
        }

        private static string GetTypeName(ShellType shellType)
        {
            switch (shellType)
            {
                case ShellType.AP:
                    return "armor_piercing";
                case ShellType.APCR:
                    return "armor_piercing_cr";
                case ShellType.APHE:
                    return "armor_piercing_he";
                case ShellType.HE:
                    return "high_explosive";
                case ShellType.PremiumHE:
                    return "high_explosive_premium";
                case ShellType.HEAT:
                    return "hollow_charge";
                case ShellType.APFSDS:
                    return "armor_piercing_fsds";
                case ShellType.FLAME:
                    return "flame";
                default:
                    return null;
            }
        }
    }
}
