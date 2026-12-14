
using Smellyriver.TankInspector.Modeling;
using Smellyriver.Wpf.Utilities;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media.Imaging;

namespace Smellyriver.TankInspector.IO
{
	internal class LoadingImage
    {
        private const string ImageRelativePath = "gui/maps/login";
        private const string ExcludedFile = "__login_bg.png";

        public static BitmapSource Random(string rootPath = null)
        {
            if (Database.Current == null)
                return null;

            if (rootPath == null)
                rootPath = Database.Current.RootPath;

            var packageFile = Path.Combine(rootPath, PackageImage.GuiPackage);

            // gui.pkg is split into gui-part1..N.pkg on current clients
            var candidates = new List<KeyValuePair<string, string>>();
            foreach (var part in PackageStream.GetPackageParts(packageFile))
            {
                foreach (var name in PackageStream.GetFileEntries(part) ?? new string[0])
                {
                    var dir = Path.GetDirectoryName(name);
                    if (dir != null && dir.Replace('\\', '/') == ImageRelativePath && Path.GetFileName(name) != ExcludedFile)
                        candidates.Add(new KeyValuePair<string, string>(part, name));
                }
            }

            if (candidates.Count == 0)
                return null;

            var selected = candidates[RandomInstances.Standard.Next(candidates.Count)];
            using (var zipStream = new PackageStream(selected.Key, selected.Value))
            {
                return BitmapImageEx.FromStream(zipStream).ChangeDPI(96);
            }

        }
    }
}
