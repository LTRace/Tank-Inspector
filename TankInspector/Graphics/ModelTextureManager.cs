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
            using (var stream = ModelTextureManager.OpenTexture(packageIndexer, texturePath))
            {
                var pos = stream.Position;  

                lock(_textures)
                {
					if (!_textures.TryGetValue(texturePath, out ModelTexture texture))
					{
						var data = new byte[stream.Length - pos];
						stream.Seek(pos, SeekOrigin.Begin);
						stream.Read(data, 0, data.Length);

						// D3DX9 can't read DDS files with a DX10 header (BC7 is used by newer tanks, e.g. tier XI):
						// decode those on the CPU and upload plain A8R8G8B8 pixels instead
						if (DdsDecoder.HasDx10Header(data))
						{
							if (!DdsDecoder.TryDecode(data, out DdsDecoder.DecodedImage image))
								throw new NotSupportedException("unsupported DX10 DDS texture: " + texturePath);
							texture = new ModelTexture(texturePath, ModelTextureManager.CreateTexture(device, image), Format.A8R8G8B8);
						}
						else
						{
							var info = ImageInformation.FromMemory(data);
							texture = new ModelTexture(texturePath, Texture.FromMemory(device, data), info);
						}
						_textures.Add(texturePath, texture);
					}
					else
					{
						texture.AddRef();
					}
					return texture;
                }
            }
        }

        private static Texture CreateTexture(Device device, DdsDecoder.DecodedImage image)
        {
            var texture = new Texture(device, image.Width, image.Height, image.Mips.Count, Usage.None, Format.A8R8G8B8, Pool.Managed);
            for (var level = 0; level < image.Mips.Count; ++level)
            {
                var width = Math.Max(1, image.Width >> level);
                var height = Math.Max(1, image.Height >> level);
                var pixels = image.Mips[level];
                var rect = texture.LockRectangle(level, LockFlags.None);
                try
                {
                    for (var y = 0; y < height; ++y)
                        Marshal.Copy(pixels, y * width * 4, rect.DataPointer + y * rect.Pitch, width * 4);
                }
                finally
                {
                    texture.UnlockRectangle(level);
                }
            }
            return texture;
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
