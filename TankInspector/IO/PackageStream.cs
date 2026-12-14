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
        private static readonly Dictionary<string, ZipFile> SCachedZipFiles;
        private static readonly object SCachedZipFilesSyncObject = new object();

        static PackageStream()
        {
            ZipConstants.DefaultCodePage = System.Text.Encoding.UTF8.CodePage;
            SCachedZipFiles = new Dictionary<string, ZipFile>();
        }

        private Stream _zipStream;


        private static ZipFile GetCachedZipFile(string packageFile)
        {
            if (!File.Exists(packageFile))
                return null;

            packageFile = PackageStream.NormalizePath(packageFile);

			if (!SCachedZipFiles.TryGetValue(packageFile, out ZipFile zipFile))
			{
				var stream = File.OpenRead(packageFile);

				zipFile = new ZipFile(stream);

				lock (SCachedZipFilesSyncObject)
					SCachedZipFiles[packageFile] = zipFile;

			}

			return zipFile;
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
                var zipFile = PackageStream.GetCachedZipFile(part);
                if (zipFile != null && zipFile.FindEntry(path, true) != -1)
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

            return parts.SelectMany(p => PackageStream.GetCachedZipFile(p).Cast<ZipEntry>().Select(e => e.Name)).ToArray();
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
            var zipFile = PackageStream.GetCachedZipFile(resolvedPackage);
            try
            {
                var entryIndex = zipFile.FindEntry(path, true);
                _zipStream = zipFile.GetInputStream(entryIndex);
            }
            catch (Exception)
            {
                throw new FileNotFoundException($"cannot find {path} in {packageFile}");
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
