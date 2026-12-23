using System;
using Microsoft.Xna.Framework.Graphics;
using Ship_Game;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace UnitTests;

public partial class StarDriveTest
{
    public static XnaColor[] RenderSprites(int width, int height, Action<SpriteBatch> draw)
    {
        GraphicsDevice device = Game.GraphicsDevice;
        using var target = new RenderTarget2D(device, width, height, mipMap: false, SurfaceFormat.Color, DepthFormat.None);
        RenderTargetBinding[] before = device.GetRenderTargets();
        try
        {
            device.SetRenderTarget(target);
            device.Clear(XnaColor.White);
            using var batch = new SpriteBatch(device);
            batch.SafeBegin(SpriteBlendMode.AlphaBlend);
            draw(batch);
            batch.SafeEnd();
        }
        finally
        {
            device.SetRenderTargets(before);
        }
        var pixels = new XnaColor[width * height];
        target.GetData(pixels);
        return pixels;
    }
}
