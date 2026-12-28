using Brutal.Numerics;

namespace Phonolite.Rendering;


    public struct PointLight
    {
        public PointLight() { }

        public float3 Position;
        public float3 Color = new(1f, 1f, 1f);
        public float Intensity = 3f;   // about 3 fully lights a white surface 1 unit away
        public float Range = 10f;      // the light is exactly 0 from here on
    }
