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
                texture = new ModelTexture(texturePath, ModelTextureManager.CreateTexture(device, image), Format.A8R8G8B8);
            }
            else
            {
                var info = ImageInformation.FromMemory(data);
                texture = new ModelTexture(texturePath, Texture.FromMemory(device, data), info);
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
        private static string ResolveHdTexture(IPackageIndexer packageIndexer, string path)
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

        private static PackageStream OpenTexture(IPackageIndexer packageIndexer, string path)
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
