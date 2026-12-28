using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Ship_Game;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace UnitTests.Graphics;

[TestClass]
public class XnbTextureTests : StarDriveTest
{
    static XnaColor LoadOnePixel(byte version, int format, byte[] pixel)
    {
        string folder = Directory.CreateTempSubdirectory("StarDriveXnb").FullName;
        try
        {
            using (var w = new BinaryWriter(File.Create(Path.Combine(folder, "pixel.xnb"))))
            {
                w.Write(new[] { (byte)'X', (byte)'N', (byte)'B', (byte)'w', version, (byte)0 });
                w.Write(0);
                w.Write7BitEncodedInt(1);
                w.Write("Microsoft.Xna.Framework.Content.Texture2DReader");
                w.Write(0);
                w.Write7BitEncodedInt(0);
                w.Write7BitEncodedInt(1);
                foreach (int value in new[] { format, 1, 1, 1, pixel.Length })
                    w.Write(value);
                w.Write(pixel);
                w.Seek(6, SeekOrigin.Begin);
                w.Write((int)w.BaseStream.Length);
            }
            using var content = new ContentManager(GameBase.Base.Content.ServiceProvider, folder);
            var loaded = new XnaColor[1];
            content.Load<Texture2D>("pixel").GetData(loaded);
            return loaded[0];
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [TestMethod]
    public void AMonoGameTextureKeepsItsRedAndBlue()
    {
        Assert.AreEqual(new XnaColor(200, 100, 50, 255), LoadOnePixel(5, format: 0, new byte[] { 200, 100, 50, 255 }));
    }

    [TestMethod]
    public void AnXna31TextureIsStoredBlueFirst()
    {
        Assert.AreEqual(new XnaColor(200, 100, 50, 255), LoadOnePixel(4, format: 1, new byte[] { 50, 100, 200, 255 }));
    }
}
