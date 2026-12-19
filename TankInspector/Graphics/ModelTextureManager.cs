using SharpDX.Direct3D9;
using Smellyriver.TankInspector.IO;
using System.Collections.Generic;
using System.IO;
using System;
using System.Runtime.InteropServices;

namespace Smellyriver.TankInspector.Graphics
{
	internal class ModelTextureManager
    {
	    private readonly Dictionary<string, ModelTexture> _textures = new Dictionary<string, ModelTexture>();

        public ModelTexture LoadTexture(IPackageIndexer packageIndexer,string texturePath,Device device)
        {
            texturePath = ModelTextureManager.ResolveHdTexture(packageIndexer, texturePath);
            lock (_textures)
            {
                if (_textures.TryGetValue(texturePath, out ModelTexture cached))
                {
                    cached.AddRef();
                    return cached;
                }
            }

            // read and decode outside the lock: decoding a large BC7 texture takes a while and used to block
            // every other texture load (and the UI thread when it unloaded textures)
            byte[] data;
            using (var stream = ModelTextureManager.OpenTexture(packageIndexer, texturePath))
            {
                data = new byte[stream.Length - stream.Position];
                stream.Read(data, 0, data.Length);
            }

            ModelTexture texture;
            // D3DX9 can't read DDS files with a DX10 header (BC7 is used by newer tanks, e.g. tier XI):
            // decode those on the CPU and upload plain A8R8G8B8 pixels instead
            if (DdsDecoder.HasDx10Header(data))
            {
                if (!DdsDecoder.TryDecode(data, out DdsDecoder.DecodedImage image))
                    throw new NotSupportedException($"unsupported DX10 DDS texture (DXGI format {DdsDecoder.GetDxgiFormat(data)}): {texturePath}");
                DdsDecoder.GenerateMips(image);
                texture = new ModelTexture(texturePath, ModelTextureManager.CreateTexture(device, image), Format.A8R8G8B8);
            }
            else if (DdsDecoder.TryParseCompressed(data, out DdsDecoder.CompressedImage compressed))
            {
                // upload DXT data directly instead of going through D3DX (which crashed the app on some textures)
                var format = compressed.FourCC == "DXT1" ? Format.Dxt1 : compressed.FourCC == "DXT3" ? Format.Dxt3 : Format.Dxt5;
                if (compressed.Mips.Count == 1 && DdsDecoder.TryDecodeTopLevel(compressed, out DdsDecoder.DecodedImage unpacked))
                {
                    // no mips in the file: decode, build mips, upload as A8R8G8B8. ModelTexture keeps the original
                    // format because the shader setup treats DXT1 normal maps differently.
                    DdsDecoder.GenerateMips(unpacked);
                    texture = new ModelTexture(texturePath, ModelTextureManager.CreateTexture(device, unpacked), format);
                }
                else
                    texture = new ModelTexture(texturePath, ModelTextureManager.CreateTexture(device, compressed, format), format);
            }
            else
            {
                texture = ModelTextureManager.LoadWithD3DX(device, data, texturePath);
            }

            lock (_textures)
            {
                if (_textures.TryGetValue(texturePath, out ModelTexture raced))
                {
                    texture.Texture.Dispose();
                    raced.AddRef();
                    return raced;
                }
                _textures.Add(texturePath, texture);
                return texture;
            }
        }

        /// <summary>
        /// The app renders through a Direct3D 9Ex device, which does not allow Pool.Managed (that failed with
        /// D3DERR_INVALIDCALL). Fill a system-memory texture and copy it into a default-pool texture instead.
        /// </summary>
        private static Texture CreateTexture(Device device, DdsDecoder.DecodedImage image)
        {
            var levels = image.Mips.Count;
            using (var staging = new Texture(device, image.Width, image.Height, levels, Usage.None, Format.A8R8G8B8, Pool.SystemMemory))
            {
                for (var level = 0; level < levels; ++level)
                {
                    var width = Math.Max(1, image.Width >> level);
                    var height = Math.Max(1, image.Height >> level);
                    var pixels = image.Mips[level];
                    var rect = staging.LockRectangle(level, LockFlags.None);
                    try
                    {
                        for (var y = 0; y < height; ++y)
                            Marshal.Copy(pixels, y * width * 4, rect.DataPointer + y * rect.Pitch, width * 4);
                    }
                    finally
                    {
                        staging.UnlockRectangle(level);
                    }
                }

                var texture = new Texture(device, image.Width, image.Height, levels, Usage.None, Format.A8R8G8B8, Pool.Default);
                device.UpdateTexture(staging, texture);
                return texture;
            }
        }

        /// <summary>
        /// D3DX9 can crash with an access violation on unusual files. Without this attribute .NET 4 kills the
        /// process on such a crash; with it the texture is skipped (the caller logs it) and the app keeps running.
        /// </summary>
        [System.Runtime.ExceptionServices.HandleProcessCorruptedStateExceptions]
        [System.Security.SecurityCritical]
        private static ModelTexture LoadWithD3DX(Device device, byte[] data, string texturePath)
        {
            try
            {
                var info = ImageInformation.FromMemory(data);
                return new ModelTexture(texturePath, Texture.FromMemory(device, data), info);
            }
            catch (AccessViolationException e)
            {
                throw new InvalidDataException($"D3DX crashed while loading {texturePath}", e);
            }
        }

        private static Texture CreateTexture(Device device, DdsDecoder.CompressedImage image, Format format)
        {
            var levels = image.Mips.Count;
            using (var staging = new Texture(device, image.Width, image.Height, levels, Usage.None, format, Pool.SystemMemory))
            {
                for (var level = 0; level < levels; ++level)
                {
                    var blockRows = (Math.Max(1, image.Height >> level) + 3) / 4;
                    var rowBytes = (Math.Max(1, image.Width >> level) + 3) / 4 * image.BlockBytes;
                    var mip = image.Mips[level];
                    var rect = staging.LockRectangle(level, LockFlags.None);
                    try
                    {
                        // for compressed formats the pitch is the size of one row of 4x4 blocks
                        for (var row = 0; row < blockRows; ++row)
                            Marshal.Copy(mip, row * rowBytes, rect.DataPointer + row * rect.Pitch, rowBytes);
                    }
                    finally
                    {
                        staging.UnlockRectangle(level);
                    }
                }

                var texture = new Texture(device, image.Width, image.Height, levels, Usage.None, format, Pool.Default);
                device.UpdateTexture(staging, texture);
                return texture;
            }
        }

        public void UnloadTexture(ModelTexture texture)
        {
            lock (_textures)
            {
                texture.RemoveRef();
                if (texture.RefCount == 0)
                {
                    _textures.Remove(texture.TexturePath);
                }
            }
        }

        /// <summary>
        /// The game ships higher-resolution copies of most vehicle textures as separate "_hd" files
        /// (e.g. CS_67_Szakal_hull_01_AM_hd.dds in vehicles_level_11_hd-part*.pkg). Use them when enabled.
        /// </summary>
        internal static string ResolveHdTexture(IPackageIndexer packageIndexer, string path)
        {
            if (path == null || !ApplicationSettings.Default.HdTexturesEnabled)
                return path;
            var ext = Path.GetExtension(path);
            if (!string.Equals(ext, ".dds", StringComparison.OrdinalIgnoreCase) && !string.Equals(ext, ".tga", StringComparison.OrdinalIgnoreCase))
                return path;
            var stem = path.Substring(0, path.Length - ext.Length);
            if (stem.EndsWith("_hd", StringComparison.OrdinalIgnoreCase))
                return path;
            var hd = stem + "_hd.dds";
            return packageIndexer.GetPackagePath(hd) != null ? hd : path;
        }

        internal static PackageStream OpenTexture(IPackageIndexer packageIndexer, string path)
        {
            var packagePath = packageIndexer.GetPackagePath(path);

            if (packagePath == null && Path.GetExtension(path) == ".tga")
            {
                path = path.Substring(0, path.Length - 4) + ".dds";
                packagePath = packageIndexer.GetPackagePath(path);
            }

            return new PackageStream(packagePath, path);
        }


    }
}
