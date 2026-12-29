using Microsoft.Xna.Framework.Graphics;
using Ship_Game.Data.Mesh;
using Ship_Game.Graphics.Scene;
using Color = Microsoft.Xna.Framework.Color;
using DirectionalLight = Ship_Game.Graphics.Scene.DirectionalLight;
using XnaMatrix = Microsoft.Xna.Framework.Matrix;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace Ship_Game.Graphics;

// a mesh drawn once as the universe's camera sees it, cropped to the mesh, its -Y end (a projectile's nose) at the top
public static class MeshPicture
{
    const int Size = 256;

    // null when the mesh covers no pixel; it switches render targets, so never inside a screen's Draw
    public static Texture2D Draw(StaticMesh mesh, string name)
    {
        SceneObject so = mesh.CreateSceneObject();
        if (so == null)
            return null;

        GraphicsDevice device = ScreenManager.Instance.GraphicsDevice;
        using var scene = new SceneInterface(ScreenManager.Instance.Graphics);
        AddLight(scene, "Picture Key", new(0.40f, 0.35f, 0.85f), new(1f, 1f, 1f), 0.75f);
        AddLight(scene, "Picture Fill", new(-0.55f, -0.30f, 0.75f), new(0.85f, 0.88f, 0.92f), 0.3f);
        so.Visibility = ObjectVisibility.Rendered;
        so.World = XnaMatrix.CreateTranslation(-(mesh.Bounds.Min + mesh.Bounds.Max) * 0.5f);
        scene.ObjectManager.Submit(so);

        XnaVector3 extent = mesh.Bounds.Max - mesh.Bounds.Min;
        float half = System.Math.Max(extent.X, extent.Y) * 0.5f;
        float distance = mesh.Radius * 2f + 10f;
        XnaMatrix view = XnaMatrix.CreateLookAt(new XnaVector3(0f, 0f, -distance), XnaVector3.Zero, new XnaVector3(0f, -1f, 0f));
        XnaMatrix projection = XnaMatrix.CreateOrthographic(half * 2f, half * 2f, 1f, distance * 2f);
        var state = new SceneState();

        using var target = new RenderTarget2D(device, Size, Size, false, SurfaceFormat.Color, DepthFormat.Depth16);
        RenderTargetBinding[] previous = device.GetRenderTargets();
        try
        {
            device.SetRenderTarget(target);
            device.Clear(Color.Transparent);
            state.BeginFrameRendering(ref view, ref projection, 0f, null, false);
            scene.BeginFrameRendering(state);
            scene.RenderScene();
        }
        finally
        {
            device.SetRenderTargets(previous);
            scene.ObjectManager.Remove(so);
        }

        var pixels = new Color[Size * Size];
        target.GetData(pixels);
        return Cropped(device, pixels, name);
    }

    static void AddLight(SceneInterface scene, string name, XnaVector3 direction, XnaVector3 color, float intensity)
    {
        scene.LightManager.Submit(new DirectionalLight
        {
            Name = name, Direction = direction, DiffuseColor = color, Intensity = intensity, Enabled = true,
        });
    }

    static Texture2D Cropped(GraphicsDevice device, Color[] pixels, string name)
    {
        int minX = Size, maxX = -1, minY = Size, maxY = -1;
        for (int i = 0; i < pixels.Length; ++i)
        {
            if (pixels[i].A == 0)
                continue;
            int x = i % Size, y = i / Size;
            minX = System.Math.Min(minX, x); maxX = System.Math.Max(maxX, x);
            minY = System.Math.Min(minY, y); maxY = System.Math.Max(maxY, y);
        }
        if (maxX < 0)
            return null;

        int width = maxX - minX + 1, height = maxY - minY + 1;
        var cropped = new Color[width * height];
        for (int y = 0; y < height; ++y)
            System.Array.Copy(pixels, (minY + y) * Size + minX, cropped, y * width, width);
        var picture = new Texture2D(device, width, height) { Name = name };
        picture.SetData(cropped);
        return picture;
    }
}
