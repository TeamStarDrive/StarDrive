using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xna.Framework.Graphics;
using Ship_Game;
using XnaColor = Microsoft.Xna.Framework.Color;
using Rectangle = SDGraphics.Rectangle;

namespace UnitTests.Graphics;

[TestClass]
public class DrawRectangleTests : StarDriveTest
{
    [TestMethod]
    public void AllFourSidesAreDrawn()
    {
        GraphicsDevice device = Game.GraphicsDevice;
        const int W = 32, H = 32, X = 8, Y = 8, RW = 16, RH = 12;

        using var rt = new RenderTarget2D(device, W, H, mipMap: false, SurfaceFormat.Color, DepthFormat.None);
        RenderTargetBinding[] prev = device.GetRenderTargets();
        try
        {
            device.SetRenderTarget(rt);
            device.Clear(XnaColor.Black);
            using var batch = new SpriteBatch(device);
            batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque);
            batch.DrawRectangle(new Rectangle(X, Y, RW, RH), XnaColor.White);
            batch.End();
        }
        finally
        {
            device.SetRenderTargets(prev);
        }

        var pixels = new XnaColor[W * H];
        rt.GetData(pixels);
        bool Lit(int x, int y) => pixels[y * W + x].R > 200;
        int Count(int x0, int y0, int dx, int dy, int n)
        {
            int lit = 0;
            for (int i = 0; i < n; ++i)
                if (Lit(x0 + dx * i, y0 + dy * i)) ++lit;
            return lit;
        }

        Assert.AreEqual(RW - 2, Count(X + 1, Y, 1, 0, RW - 2), "top");
        Assert.AreEqual(RW - 2, Count(X + 1, Y + RH - 1, 1, 0, RW - 2), "bottom");
        Assert.AreEqual(RH - 2, Count(X, Y + 1, 0, 1, RH - 2), "left");
        Assert.AreEqual(RH - 2, Count(X + RW - 1, Y + 1, 0, 1, RH - 2), "right");
    }
}
