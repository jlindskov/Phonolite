using Brutal.Numerics;

namespace Phonolite.Rendering;

/// <summary>
/// Basic shapes for test scenes, centred on the origin. Only the geometry: unlike Crest's old PrimitiveFactory there
/// are no materials or caching here, so create each mesh once (e.g. in OnAttach) and draw it as often as you like.
/// Triangles are counter-clockwise seen from outside.
/// Every vertex stores its normal (the direction its surface faces). Shapes are white; only the grid has colours.
/// </summary>
public static class Primitives
{
    /// <summary>A cube with edges of length <paramref name="size"/>.</summary>
    public static MeshHandle CreateCube(IRenderer renderer, float size = 1f)
    {
        float h = size / 2f;
        var x = new float3(h, 0f, 0f);
        var y = new float3(0f, h, 0f);
        var z = new float3(0f, 0f, h);

        // 24 vertices, not 8: each corner is shared by three faces that point in different directions.
        var mesh = new MeshBuilder();
        mesh.AddQuad(z, x, y);     // front
        mesh.AddQuad(-z, -x, y);   // back
        mesh.AddQuad(x, -z, y);    // right
        mesh.AddQuad(-x, z, y);    // left
        mesh.AddQuad(y, x, -z);    // top
        mesh.AddQuad(-y, x, z);    // bottom
        return mesh.Upload(renderer);
    }

    /// <summary>A flat square on the ground (XZ), facing up. Seen from below it's the same until culling is on.</summary>
    public static MeshHandle CreatePlane(IRenderer renderer, float size = 1f)
    {
        float h = size / 2f;
        var mesh = new MeshBuilder();
        mesh.AddQuad(float3.Zero, new float3(h, 0f, 0f), new float3(0f, 0f, -h));
        return mesh.Upload(renderer);
    }

    /// <param name="renderer">Uploads and owns the mesh.</param>
    /// <param name="radius">Distance from the centre to the surface.</param>
    /// <param name="segments">Slices around the Y axis, like an orange (at least 3).</param>
    /// <param name="rings">Bands from top to bottom (at least 2).</param>
    public static MeshHandle CreateSphere(IRenderer renderer, float radius = 0.5f, int segments = 32, int rings = 16)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(segments, 3);
        ArgumentOutOfRangeException.ThrowIfLessThan(rings, 2);

        var mesh = new MeshBuilder();
        for (int ring = 0; ring <= rings; ring++)
        {
            (float ringRadius, float height) = MathF.SinCos(MathF.PI * ring / rings);   // 0 = top pole, PI = bottom

            // <= : the last column repeats the first, so U can end at 1 there instead of jumping back to 0.
            for (int segment = 0; segment <= segments; segment++)
            {
                var around = Around(segment, segments);
                var normal = new float3(around.X * ringRadius, height, around.Z * ringRadius);

                // U runs around the sphere, V from the top pole down. The casts matter: int / int rounds down.
                var uv = new float2((float)segment / segments, (float)ring / rings);
                mesh.AddVertex(normal * radius, normal, uv);
            }
        }

        uint stride = (uint)segments + 1;
        for (uint ring = 0; ring < rings; ring++)
        {
            for (uint segment = 0; segment < segments; segment++)
            {
                uint top = ring * stride + segment;
                uint bottom = top + stride;

                // At the poles one edge of the square shrinks to a point, so only one triangle is left.
                if (ring != 0)
                    mesh.AddTriangle(top, bottom, top + 1);
                if (ring != rings - 1)
                    mesh.AddTriangle(top + 1, bottom, bottom + 1);
            }
        }
        return mesh.Upload(renderer);
    }

    /// <summary>A closed cylinder standing along the Y axis.</summary>
    public static MeshHandle CreateCylinder(IRenderer renderer, float radius = 0.5f, float height = 1f, int segments = 32)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(segments, 3);

        var up = new float3(0f, height / 2f, 0f);
        var mesh = new MeshBuilder();

        // Side: pairs of vertices, top then bottom, pointing outwards.
        for (int segment = 0; segment <= segments; segment++)
        {
            var normal = Around(segment, segments);
            float u = (float)segment / segments;
            mesh.AddVertex(normal * radius + up, normal, new float2(u, 0f));
            mesh.AddVertex(normal * radius - up, normal, new float2(u, 1f));
        }
        for (uint segment = 0; segment < segments; segment++)
        {
            uint top = segment * 2;
            uint bottom = top + 1;
            mesh.AddTriangle(top, bottom, top + 2);
            mesh.AddTriangle(top + 2, bottom, bottom + 2);
        }

        // Caps: a fan of triangles around a centre vertex. Their own vertices, because they face up and down.
        AddCap(up, new float3(0f, 1f, 0f), facesUp: true);
        AddCap(-up, new float3(0f, -1f, 0f), facesUp: false);
        return mesh.Upload(renderer);

        // A local function: it can use mesh, radius and segments from the method around it.
        void AddCap(float3 centre, float3 normal, bool facesUp)
        {
            // The cap is a circle cut out of the texture: its middle is (0.5, 0.5) and the edge is 0.5 away.
            // V flips on the bottom cap, or the texture would be mirrored when seen from below.
            var uvCentre = new float2(0.5f, 0.5f);
            float vDirection = facesUp ? 1f : -1f;

            uint middle = mesh.AddVertex(centre, normal, uvCentre);
            for (int segment = 0; segment <= segments; segment++)
            {
                var around = Around(segment, segments);
                var uv = uvCentre + new float2(around.X, around.Z * vDirection) * 0.5f;
                mesh.AddVertex(centre + around * radius, normal, uv);
            }

            for (uint segment = 0; segment < segments; segment++)
            {
                uint current = middle + 1 + segment;
                if (facesUp)
                    mesh.AddTriangle(middle, current, current + 1);
                else
                    mesh.AddTriangle(middle, current + 1, current);
            }
        }
    }

    /// <summary>
    /// A ground grid (XZ) made of thin flat strips, with the X axis in red and the Z axis in blue.
    /// </summary>
    /// <param name="renderer">Uploads and owns the mesh.</param>
    /// <param name="cells">Cells from the centre to each edge.</param>
    /// <param name="spacing">Size of a cell in world units.</param>
    /// <param name="thickness">Width of a line in world units.</param>
    public static MeshHandle CreateGrid(IRenderer renderer, int cells = 10, float spacing = 1f, float thickness = 0.02f)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(cells, 1);

        float length = cells * spacing + thickness / 2f;   // half length; the extra closes the outer corners
        float width = thickness / 2f;
        var grey = new float3(0.3f, 0.3f, 0.3f);

        var mesh = new MeshBuilder();
        for (int i = -cells; i <= cells; i++)
        {
            float offset = i * spacing;
            // One line along X and one along Z. The two through the centre are the axes.
            mesh.AddQuad(new float3(0f, 0f, offset), new float3(length, 0f, 0f), new float3(0f, 0f, -width),
                i == 0 ? new float3(0.8f, 0.2f, 0.2f) : grey);
            mesh.AddQuad(new float3(offset, 0f, 0f), new float3(width, 0f, 0f), new float3(0f, 0f, -length),
                i == 0 ? new float3(0.2f, 0.4f, 0.9f) : grey);
        }
        return mesh.Upload(renderer);
    }

    /// <summary>The direction of step <paramref name="index"/> out of <paramref name="count"/> around the Y axis.</summary>
    private static float3 Around(int index, int count)
    {
        // % count: the last step lands exactly on the first, with no rounding gap at the seam.
        // SinCos returns both values as a tuple, which is unpacked into two variables here.
        (float sin, float cos) = MathF.SinCos(MathF.Tau * (index % count) / count);
        return new float3(sin, 0f, cos);
    }

    /// <summary>Collects vertices and indices, then uploads them. Used at load time, so allocating lists is fine.</summary>
    private sealed class MeshBuilder
    {
        private readonly List<Vertex> _vertices = [];
        private readonly List<uint> _indices = [];

        /// <summary>Adds a white vertex, and returns its index.</summary>
        public uint AddVertex(float3 position, float3 normal, float2 uv) =>
            AddColoredVertex(position, normal ,new float3 (1,1,1), uv);

        public void AddTriangle(uint a, uint b, uint c)
        {
            _indices.Add(a);
            _indices.Add(b);
            _indices.Add(c);
        }

        /// <summary>
        /// Adds a rectangle. <paramref name="right"/> and <paramref name="up"/> go from the centre to the edges, as
        /// seen from the front. Without a colour, it's white.
        /// </summary>
        public void AddQuad(float3 centre, float3 right, float3 up, float3? color = null)
        {
            var normal = float3.Normalize(float3.Cross(right, up)); 
            var c = color ?? new float3(1, 1, 1);

            uint first = AddColoredVertex(centre - right - up, normal, c,new float2(0,1f));
            AddColoredVertex(centre + right - up, normal,c, new float2(1,1f));
            AddColoredVertex(centre + right + up, normal,c, new float2(1, 0));
            AddColoredVertex(centre - right + up, normal,c, new float2(0,0f));

            AddTriangle(first, first + 1, first + 2);
            AddTriangle(first + 2, first + 3, first);
        }

        public MeshHandle Upload(IRenderer renderer)
        {
            var vertices = _vertices.ToArray();
            var indices = _indices.ToArray();
            Tangents.Generate(vertices, indices);
            return renderer.CreateMesh(vertices, indices);
        }

        private uint AddColoredVertex(float3 position, float3 normal,float3 color, float2 uv)
        {
            _vertices.Add(new Vertex(position,normal, color, uv, tangent: default));   // Upload fills in the tangents
            return (uint)_vertices.Count - 1;
        }
    }
}
