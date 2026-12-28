using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Ship_Game.Graphics.Scene
{
    public interface ILight
    {
        Vector3 CompositeColorAndIntensity { get; }
    }

    public interface ILightManager : ISubmit<ILight>
    {
        IReadOnlyList<ILight> ActiveLights { get; }
        void Clear();
    }

    public class LightManager : ILightManager
    {
        readonly List<ILight> Lights = new();
        public IReadOnlyList<ILight> ActiveLights => Lights;
        public void Submit(ILight light) { if (light != null) Lights.Add(light); }
        public bool Remove(ILight light) => light != null && Lights.Remove(light);
        public void Clear() => Lights.Clear();
    }

    public class DirectionalLight : ILight
    {
        public string Name { get; set; }
        public Vector3 DiffuseColor { get; set; }
        public float Intensity { get; set; }
        public ObjectType ObjectType { get; set; }
        public Vector3 Direction { get; set; }
        public bool Enabled { get; set; }
        public Vector3 CompositeColorAndIntensity => DiffuseColor * Intensity;
    }

    public class PointLight : ILight
    {
        public string Name { get; set; }
        public Vector3 DiffuseColor { get; set; }
        public float Intensity { get; set; }
        public ObjectType ObjectType { get; set; }
        public float Radius { get; set; }
        public Vector3 Position { get; set; }
        public bool Enabled { get; set; }
        public Vector3 CompositeColorAndIntensity => DiffuseColor * Intensity;
    }

    public class AmbientLight : ILight
    {
        public string Name { get; set; }
        public Vector3 DiffuseColor { get; set; }
        public float Intensity { get; set; }
        public Vector3 CompositeColorAndIntensity => DiffuseColor * Intensity;
    }
}
