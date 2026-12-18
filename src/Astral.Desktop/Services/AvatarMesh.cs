using System.Globalization;
using System.Numerics;
using Astral.Core;
using SkiaSharp;

namespace Astral.Desktop.Services;

/// <summary>Bounded OBJ reader and a depth-buffered, orthographic preview. Never follows paths in a model.</summary>
public sealed class AvatarMesh
{
    private sealed record Texture(int Width, int Height, SKColor[] Pixels);
    private sealed record Material(string Name, uint Colour, Texture? Map);
    private readonly record struct Vertex(int Index, Vector2 UV);
    private readonly record struct Face(Vertex A, Vertex B, Vertex C, int Material);
    private readonly List<Vector3> _points = [];
    private readonly List<Face> _faces = [];
    private readonly List<Material> _materials = [];
    public string[] Parts => _materials.Select(m => m.Name).ToArray();

    public static AvatarMesh Studio()
    {
        var mesh = new AvatarMesh();
        // Original studio mannequin with individually recolourable surfaces.
        void Part(string name, uint colour) => mesh._materials.Add(new(name, colour, null));
        void Box(float x, float y, float z, float w, float h, float d)
        {
            int start = mesh._points.Count;
            for (int n = 0; n < 8; n++)
                mesh._points.Add(new(x + ((n & 1) - .5f) * w, y + (((n >> 1) & 1) - .5f) * h, z + ((n >> 2) - .5f) * d));
            void Quad(int a, int b, int c, int e)
            {
                Vertex V(int i) => new(start + i, default);
                mesh._faces.Add(new(V(a), V(b), V(c), mesh._materials.Count - 1));
                mesh._faces.Add(new(V(a), V(c), V(e), mesh._materials.Count - 1));
            }
            Quad(4,5,7,6); Quad(1,0,2,3); Quad(0,4,6,2); Quad(5,1,3,7); Quad(2,6,7,3); Quad(0,1,5,4);
        }
        Part("Jacket", 0x377bff);
        Box(0,3,0,1.85f,1.85f,1);
        foreach (var x in new[]{-1.4f,1.4f}) Box(x,3.2f,0,.84f,1.45f,.95f);
        Part("Visor",0x16223e);
        Box(0,4.84f,0,1.46f,1.38f,1.36f);
        Box(0,4.82f,.69f,1.28f,.79f,.14f);
        Part("Trousers",0x243250);
        foreach (var x in new[]{-.5f,.5f}) Box(x,1.2f,0,.9f,1.8f,.91f);
        Part("Boots and gloves",0xf0f6ff);
        foreach (var x in new[]{-1f,1f})
        {
            Box(x*.5f,.29f,.12f,.96f,.52f,1.2f);
            Box(x*1.4f,2.22f,0,.8f,.45f,.86f);
            Box(x*.77f,4.86f,0,.22f,.72f,.75f);
            Box(x*1.4f,2.66f,0,.86f,.18f,.97f);
        }
        Part("Helmet",0x8dc4ff);
        Box(0,5.42f,0,1.58f,.36f,1.54f);
        Box(0,5.24f,.76f,1.62f,.12f,.5f);
        Box(0,4.12f,0,1.63f,.22f,1.3f);
        Part("Lights",0x87eeff);
        foreach (var x in new[]{-.28f,.28f}) Box(x,4.86f,.78f,.13f,.26f,.05f);
        Box(.43f,3.4f,.52f,.51f,.16f,.08f);
        Box(0,3,.51f,.05f,1.8f,.05f);
        return mesh;
    }

    public static AvatarMesh Parse(ModelFiles files)
    {
        var mesh = new AvatarMesh();
        var materials = new Dictionary<string,int>();
        string current = "";
        int pixels = 0;
        var textures = new Dictionary<string,Texture>();
        using var mtl = new StringReader(files.Materials);
        while (mtl.ReadLine() is { } raw)
        {
            var p = raw.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length < 2) continue;
            if (p[0] == "newmtl")
            {
                if (materials.Count >= 96) throw new InvalidDataException();
                current = p[1];
                materials.Add(current, mesh._materials.Count);
                mesh._materials.Add(new(current, 0xced9ed, null));
            }
            else if (materials.TryGetValue(current, out int i))
            {
                var material = mesh._materials[i];
                if (p[0] == "Kd" && p.Length >= 4)
                    mesh._materials[i] = material with { Colour = (Byte(p[1]) << 16) | (Byte(p[2]) << 8) | Byte(p[3]) };
                else if (p[0] == "map_Kd" && files.Images.TryGetValue(p[^1], out var bytes))
                {
                    if (!textures.TryGetValue(p[^1], out var texture))
                    {
                        using var codec = SKCodec.Create(new MemoryStream(bytes));
                        if (codec == null || codec.Info.Width * (long)codec.Info.Height > 8_000_000 - pixels) continue;
                        using var image = SKBitmap.Decode(codec);
                        if (image == null) continue;
                        pixels += image.Width * image.Height;
                        textures[p[^1]] = texture = new(image.Width, image.Height, image.Pixels);
                    }
                    mesh._materials[i] = material with { Map = texture };
                }
            }
        }
        if (mesh._materials.Count == 0) mesh._materials.Add(new("Body", 0xdddddd, null));
        int mat = 0;
        List<Vector2> uv = [];
        using var obj = new StringReader(files.Geometry);
        while (obj.ReadLine() is { } raw)
        {
            if (mesh._points.Count > 150000 || uv.Count > 150000 || mesh._faces.Count > 150000 || raw.Length > 8192)
                throw new InvalidDataException("Model too complex.");
            var p = raw.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length < 2) continue;
            switch (p[0])
            {
                case "usemtl": materials.TryGetValue(p[1], out mat); break;
                case "v" when p.Length >= 4: mesh._points.Add(new(F(p[1]), F(p[2]), F(p[3]))); break;
                case "vt" when p.Length >= 3: uv.Add(new(F(p[1]), 1-F(p[2]))); break;
                case "f" when p.Length >= 4:
                    var first = V(p[1]);
                    var last = V(p[2]);
                    for (int k=3; k<p.Length; k++)
                    {
                        var next = V(p[k]);
                        mesh._faces.Add(new(first,last,next,mat));
                        last = next;
                    }
                    break;
            }
        }
        if (mesh._faces.Count == 0) throw new InvalidDataException("Empty avatar model.");
        return mesh;

        Vertex V(string item)
        {
            var s = item.Split('/');
            if (!int.TryParse(s[0], out int index) || index < 1 || index > mesh._points.Count) throw new InvalidDataException();
            return new(index - 1, s.Length > 1 && int.TryParse(s[1],out int t) && t > 0 && t <= uv.Count ? uv[t-1] : default);
        }
        static float F(string value) => float.TryParse(value, CultureInfo.InvariantCulture, out var f) && Math.Abs(f) < 1e6
            ? f : throw new InvalidDataException("Invalid model coordinate.");
        static uint Byte(string text) => (uint)Math.Clamp(F(text)*255,0,255);
    }

    public int[] Render(int size, float yaw, float pitch, float zoom, IReadOnlyDictionary<int,uint> edits)
    {
        var low = _points.Aggregate(Vector3.Min);
        var high = _points.Aggregate(Vector3.Max);
        var centre = (low + high) / 2;
        var rotation = Matrix4x4.CreateFromYawPitchRoll(yaw, pitch, 0);
        var scale = size * .81f * zoom / Math.Max(.001f, Math.Max(high.Y-low.Y, Math.Max(high.X-low.X, high.Z-low.Z)));
        var vertices = new Vector3[_points.Count];
        for (int i=0; i<vertices.Length; i++)
        {
            var v = Vector3.Transform(_points[i] - centre, rotation) * scale;
            vertices[i] = new(size*.5f+v.X, size*.5f-v.Y, v.Z);
        }
        int[] result = new int[size * size];
        var depth = new float[result.Length];
        Array.Fill(depth, float.NegativeInfinity);
        long budget = 24_000_000;
        foreach (var face in _faces)
        {
            var a = vertices[face.A.Index];
            var b = vertices[face.B.Index] - a;
            var c = vertices[face.C.Index] - a;
            var normal = Vector3.Cross(b,c);
            if (Math.Abs(normal.Z) < .0001f) continue;
            var lighting = Vector3.Normalize(normal) * Math.Sign(normal.Z);
            float light = .68f + .36f * Math.Max(0,Vector3.Dot(lighting, new(-.4f,-.67f,.61f)));
            int left = Math.Max(0, (int)(a.X+Math.Min(0,Math.Min(b.X,c.X))));
            int right = Math.Min(size-1, (int)(a.X+Math.Max(0,Math.Max(b.X,c.X))));
            int top = Math.Max(0, (int)(a.Y+Math.Min(0,Math.Min(b.Y,c.Y))));
            int bottom = Math.Min(size-1, (int)(a.Y+Math.Max(0,Math.Max(b.Y,c.Y))));
            if (right < left || bottom < top) continue;
            if ((budget -= (right-left+1)*(bottom-top+1)) < 0) break;
            var material = _materials[face.Material];
            var custom = edits.TryGetValue(face.Material, out var colour);
            if (!custom) colour = material.Colour;
            else if (colour == uint.MaxValue) continue;
            for (var y=top; y<=bottom; y++)
            for (var x=left; x<=right; x++)
            {
                var u = ((x-a.X)*c.Y-(y-a.Y)*c.X)/normal.Z;
                var v = (b.X*(y-a.Y)-b.Y*(x-a.X))/normal.Z;
                if (u < 0 || v < 0 || u+v > 1.00001f) continue;
                var z = a.Z+u*b.Z+v*c.Z;
                int index = y*size+x;
                if (depth[index] >= z) continue;
                uint pixel = colour;
                if (!custom && material.Map is { } texture)
                {
                    var uv = (1-u-v)*face.A.UV + u*face.B.UV + v*face.C.UV;
                    var texel = texture.Pixels[Math.Clamp((int)(uv.Y*texture.Height),0,texture.Height-1)*texture.Width
                        + Math.Clamp((int)(uv.X*texture.Width),0,texture.Width-1)];
                    if (texel.Alpha < 96) continue;
                    pixel = (uint)texel;
                }
                depth[index] = z;
                result[index] = (int)0xff << 24 | Lit(pixel >> 16) << 16 | Lit(pixel >> 8) << 8 | Lit(pixel);
            }
            int Lit(uint channel) => Math.Min(255,(int)((channel & 255)*light));
        }
        return result;
    }
}
