using log4net;
using Smellyriver.TankInspector.IO;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;

namespace Smellyriver.TankInspector.Modeling
{
	internal class PackageDatabase : DatabaseObject, IPackageIndexer
    {
        private static readonly ILog Log = SafeLog.GetLogger(MethodBase.GetCurrentMethod().DeclaringType.Name);

        [Serializable]
        private struct PackageIndexEntry
        {
            public readonly string FilePath;
            public readonly string PackagePath;

            public PackageIndexEntry(KeyValuePair<string, string> entry)
                : this()
            {
                this.FilePath = entry.Key;
                this.PackagePath = entry.Value;
            }
        }

        private Dictionary<string, string> _packageIndices;

        public PackageDatabase(Database database)
            : base(database)
        {
            this.LoadPackageIndices();
        }

        private const string IndexCacheName = "package_indices";
        private const string IndexCacheExtension = "idx";
        private const string IndexCacheHeader = "TI-PKGIDX-2";

        private void LoadPackageIndices()
        {
            var packageFiles = this.GetPackageFiles();

            if (this.TryLoadIndexCache(packageFiles))
                return;

            Log.Info("load package indices from cache failed, gonna rebuild");
            this.BuildPackageIndices(packageFiles);
            Log.Info("saving package indices into cache");
            this.SaveIndexCache(packageFiles);
        }

        private string[] GetPackageFiles()
        {
            var paths = XElement.Load(Path.Combine(this.Database.RootPath, "paths.xml"));
            return paths.Descendants("Package").Select(p => p.Value.Trim())
                        .Where(p => p.EndsWith(".pkg"))
                        .Select(p => Path.Combine(this.Database.RootPath, p))
                        .Where(File.Exists)
                        .Distinct()
                        .ToArray();
        }

        private static string PackageSignature(string packageFile)
        {
            var info = new FileInfo(packageFile);
            return $"{info.Length}:{info.LastWriteTimeUtc.Ticks}";
        }

        /// <summary>
        /// Plain-text index cache: header, the package list with size/date signatures (any change invalidates it),
        /// then one "packageNumber TAB lowercase-file-path" line per file. Much faster to load than the
        /// generic binary serializer that was used before (that took ~12 s for a 2.x client).
        /// </summary>
        private bool TryLoadIndexCache(string[] packageFiles)
        {
            try
            {
                if (!Cache.TryGetCacheFile(this.Database.Key, IndexCacheName, IndexCacheExtension, out string file))
                    return false;

                using (var reader = new StreamReader(file, System.Text.Encoding.UTF8, false, 1 << 16))
                {
                    if (reader.ReadLine() != IndexCacheHeader)
                        return false;
                    if (!int.TryParse(reader.ReadLine(), out int packageCount) || packageCount != packageFiles.Length)
                        return false;

                    var packages = new string[packageCount];
                    for (var i = 0; i < packageCount; ++i)
                    {
                        var parts = (reader.ReadLine() ?? "").Split('\t');
                        if (parts.Length != 2 || !string.Equals(parts[0], packageFiles[i], StringComparison.OrdinalIgnoreCase)
                            || parts[1] != PackageSignature(packageFiles[i]))
                            return false;
                        packages[i] = packageFiles[i];
                    }

                    var indices = new Dictionary<string, string>(1 << 20);
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        var tab = line.IndexOf('\t');
                        if (tab <= 0)
                            continue;
                        indices[line.Substring(tab + 1)] = packages[int.Parse(line.Substring(0, tab))];
                    }

                    _packageIndices = indices;
                    return true;
                }
            }
            catch (Exception ex)
            {
                Log.Info("package index cache unreadable: " + ex.Message);
                return false;
            }
        }

        private void SaveIndexCache(string[] packageFiles)
        {
            try
            {
                if (!Cache.TryGetCacheFileForWrite(this.Database.Key, IndexCacheName, IndexCacheExtension, out string file))
                    return;

                var numbers = new Dictionary<string, int>();
                for (var i = 0; i < packageFiles.Length; ++i)
                    numbers[packageFiles[i]] = i;

                var temp = file + ".tmp";
                using (var writer = new StreamWriter(temp, false, new System.Text.UTF8Encoding(false), 1 << 16))
                {
                    writer.WriteLine(IndexCacheHeader);
                    writer.WriteLine(packageFiles.Length);
                    foreach (var packageFile in packageFiles)
                        writer.WriteLine(packageFile + "\t" + PackageSignature(packageFile));
                    foreach (var entry in _packageIndices)
                    {
                        writer.Write(numbers[entry.Value]);
                        writer.Write('\t');
                        writer.WriteLine(entry.Key);
                    }
                }
                if (File.Exists(file))
                    File.Delete(file);
                File.Move(temp, file);
            }
            catch (Exception ex)
            {
                Log.Info("could not save package index cache: " + ex.Message);
            }
        }

        private void BuildPackageIndices(string[] packageFiles)
        {
            // read the package directories in parallel (mostly I/O), without keeping the packages open
            var perPackage = new string[packageFiles.Length][];
            System.Threading.Tasks.Parallel.For(0, packageFiles.Length,
                new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 4 },
                i =>
                {
                    try
                    {
                        perPackage[i] = PackageStream.ReadEntryNames(packageFiles[i]);
                    }
                    catch (Exception ex)
                    {
                        Log.ErrorFormat("failed to build package indices for '{0}': '{1}'", packageFiles[i], ex.Message);
                    }
                });

            // merge in paths.xml order, so later packages win exactly as before
            _packageIndices = new Dictionary<string, string>(1 << 20);
            for (var i = 0; i < packageFiles.Length; ++i)
            {
                if (perPackage[i] == null)
                    continue;
                foreach (var filePath in perPackage[i])
                    _packageIndices[filePath.ToLowerInvariant()] = packageFiles[i];
            }
        }

        public string GetPackagePath(string filename)
        {
	        if (filename != null && _packageIndices.TryGetValue(filename.ToLowerInvariant(), out string packagePath))
				return packagePath;
	        return null;
        }
    }
}
