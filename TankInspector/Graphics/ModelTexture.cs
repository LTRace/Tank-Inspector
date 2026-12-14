using SharpDX.Direct3D9;

namespace Smellyriver.TankInspector.Graphics
{
	internal class ModelTexture
    {
        public ImageInformation ImageInformation { get; }

        public ModelTexture(string texturePath, Texture texture)
        {
            TexturePath = texturePath;
            Texture = texture;
            RefCount = 1;
        }

        public ModelTexture(string texturePath, Texture texture, ImageInformation info) : this(texturePath, texture)
        {
            this.ImageInformation = info;
            this.Format = info.Format;
        }

        /// <summary>For textures decoded on the CPU (no D3DX image information).</summary>
        public ModelTexture(string texturePath, Texture texture, Format format) : this(texturePath, texture)
        {
            this.Format = format;
        }

        /// <summary>Pixel format of the source image (DXT1 normal maps need a different shader path).</summary>
        public Format Format { get; }

        public string TexturePath { get; }
        public Texture Texture { get; }
        public int RefCount { get; private set; }

        public void AddRef()
        {
            ++RefCount;
        }

        public void RemoveRef()
        {
            --RefCount;
            if(RefCount==0)
            {
                Texture.Dispose();
            }
        }
    }
}
