using ICSharpCode.SharpZipLib.Zip;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using log4net;
using System.Reflection;

namespace Smellyriver.TankInspector.IO
{
	internal class PackageStream : Stream
    {
        private static readonly ILog Log = SafeLog.GetLogger(MethodBase.GetCurrentMethod().DeclaringType.Name);
        /// <summary>
        /// An open package: the zip directory plus a case-insensitive name -> entry index map.
        /// SharpZipLib's ZipFile shares one file handle and is NOT thread-safe, so every read goes through
        /// <see cref="Sync"/>; reading the same package from several threads at once corrupted entries
        /// (parts of tank models randomly missing after switching tanks).
        /// </summary>
        private sealed class Package
        {
            public ZipFile Zip;
            public Dictionary<string, int> Entries;
            public readonly object Sync = new object();
        }

        private static readonly Dictionary<string, Package> SCachedPackages;
        private static readonly object SCachedZipFilesSyncObject = new object();

        static PackageStream()
        {
            ZipConstants.DefaultCodePage = System.Text.Encoding.UTF8.CodePage;
            SCachedPackages = new Dictionary<string, Package>();
        }

        private Stream _zipStream;

        private static Package OpenPackage(string packageFile)
        {
            var stream = new FileStream(packageFile, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.RandomAccess);
            var zipFile = new ZipFile(stream);
            var count = (int)zipFile.Count;
            var entries = new Dictionary<string, int>(count, StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < count; ++i)
            {
                var name = zipFile[i].Name;
                if (!entries.ContainsKey(name))
                    entries.Add(name, i);
            }
            return new Package { Zip = zipFile, Entries = entries };
        }

        private static Package GetCachedPackage(string packageFile)
        {
            if (packageFile == null)
                return null;

            var key = PackageStream.NormalizePath(packageFile);

            lock (SCachedZipFilesSyncObject)
            {
                if (SCachedPackages.TryGetValue(key, out Package cached))
                    return cached;
            }

            if (!File.Exists(packageFile))
                return null;

            var package = PackageStream.OpenPackage(packageFile);

            lock (SCachedZipFilesSyncObject)
            {
                if (SCachedPackages.TryGetValue(key, out Package raced))
                {
                    package.Zip.Close();
                    return raced;
                }
                SCachedPackages[key] = package;
            }
            return package;
        }

        private static int FindEntry(Package package, string path)
        {
            if (package == null || path == null)
                return -1;
            if (package.Entries.TryGetValue(path, out int index))
                return index;
            if (path.IndexOf('\\') >= 0 && package.Entries.TryGetValue(path.Replace('\\', '/'), out index))
                return index;
            return -1;
        }

        /// <summary>
        /// Lists the entry names of a package without keeping it open (used to build the global package index,
        /// so the ~230 game packages don't all stay in memory).
        /// </summary>
        public static string[] ReadEntryNames(string packageFile)
        {
            lock (SCachedZipFilesSyncObject)
            {
                if (SCachedPackages.TryGetValue(PackageStream.NormalizePath(packageFile), out Package cached))
                    return cached.Entries.Keys.ToArray();
            }

            using (var stream = new FileStream(packageFile, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.RandomAccess))
            {
                var zipFile = new ZipFile(stream);
                try
                {
                    var count = (int)zipFile.Count;
                    var names = new string[count];
                    for (var i = 0; i < count; ++i)
                        names[i] = zipFile[i].Name;
                    return names;
                }
                finally
                {
                    zipFile.Close();
                }
            }
        }

        /// <summary>
        /// Newer clients (WoT 1.x/2.x) split large packages into "name-part1.pkg", "name-part2.pkg", ...
        /// Returns the existing package file(s) that stand in for <paramref name="packageFile"/>:
        /// the file itself if it exists, otherwise its split parts in order.
        /// </summary>
        public static string[] GetPackageParts(string packageFile)
        {
            if (packageFile == null)
                return new string[0];

            if (File.Exists(packageFile))
                return new[] { packageFile };

            var directory = Path.GetDirectoryName(packageFile);
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
                return new string[0];

            var baseName = Path.GetFileNameWithoutExtension(packageFile);
            return Directory.GetFiles(directory, baseName + "-part*.pkg")
                            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                            .ToArray();
        }

        /// <summary>
        /// Finds the actual package file (whole or split part) that contains <paramref name="path"/>.
        /// Returns null if no part contains it.
        /// </summary>
        public static string ResolvePackage(string packageFile, string path)
        {
            foreach (var part in PackageStream.GetPackageParts(packageFile))
            {
                if (PackageStream.FindEntry(PackageStream.GetCachedPackage(part), path) != -1)
                    return part;
            }
            return null;
        }

        public static bool IsFileExisted(string packageFile, string path)
        {
            return PackageStream.ResolvePackage(packageFile, path) != null;
        }

        public static bool IsFileExisted(IPackageIndexer indexer, string path)
        {
            if (indexer == null)
                return false;

            return indexer.GetPackagePath(path) != null;
        }

        public static string[] GetFileEntries(string packageFile)
        {
            var parts = PackageStream.GetPackageParts(packageFile);
            if (parts.Length == 0)
                return null;

            return parts.SelectMany(p => PackageStream.GetCachedPackage(p)?.Entries.Keys ?? Enumerable.Empty<string>()).ToArray();
        }

        public static string NormalizePath(string path)
        {
            return path == null ? null : path.Replace('\\', '/').ToLower();
        }

        public PackageStream(IPackageIndexer indexer, string path)
            : this(indexer.GetPackagePath(path), path)
        {

        }

        public PackageStream(string packageFile, string path)
        {
            Log.InfoFormat("open package file {0} from {1}", path, packageFile);
            var resolvedPackage = PackageStream.ResolvePackage(packageFile, path) ?? packageFile;
            var package = PackageStream.GetCachedPackage(resolvedPackage);
            var entryIndex = PackageStream.FindEntry(package, path);
            if (entryIndex < 0)
                throw new FileNotFoundException($"cannot find {path} in {packageFile}");

            // decompress the whole entry while holding the package lock, then serve it from memory:
            // thread-safe, seekable (WPF image decoders need that) and the lock is held only briefly
            lock (package.Sync)
            {
                var entry = package.Zip[entryIndex];
                var memory = new MemoryStream(entry.Size > 0 && entry.Size < int.MaxValue ? (int)entry.Size : 0);
                using (var input = package.Zip.GetInputStream(entryIndex))
                    input.CopyTo(memory);
                memory.Position = 0;
                _zipStream = memory;
            }
        }

        public override bool CanRead => _zipStream.CanRead;

	    public override bool CanSeek => _zipStream.CanSeek;

	    public override bool CanWrite => _zipStream.CanWrite;

	    public override void Flush()
        {
            _zipStream.Flush();
        }

        public override long Length => _zipStream.Length;

	    public override long Position
        {
            get => _zipStream.Position;
		    set => _zipStream.Position = value;
	    }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return _zipStream.Read(buffer, offset, count);
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            return _zipStream.Seek(offset, origin);
        }

        public override void SetLength(long value)
        {
            _zipStream.SetLength(value);
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            _zipStream.Write(buffer, offset, count);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);

            if (disposing)
            {
                if (_zipStream != null)
                {
                    _zipStream.Dispose();
                    _zipStream = null;
                }
            }
        }

    }
}
