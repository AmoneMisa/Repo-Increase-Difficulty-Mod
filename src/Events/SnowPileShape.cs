using System;
using System.Collections.Generic;

namespace IncreaseHardMod.Events;

/// <summary>
/// Engine-free geometry and texture of one snow pile (New Year event), shared with tests/EventTests and the preview
/// tool. A pile is a single lumpy mound with a ragged footprint, a few drifts heaped on it and three snowballs on
/// top, all in one mesh. Everything comes from a seed, so every client that builds a pile from the same seed gets
/// the same one.
/// </summary>
public static class SnowPileShape
{
    public const int Segments = 88, Rings = 22, BallSegments = 14, BallRings = 8, TextureSize = 128;
    /// <summary>Footprint radii (metres) across x and z, and the mound's height before drifts and bumps.</summary>
    public const float RadiusX = .66f, RadiusZ = .58f, Height = .3f;
    /// <summary>The highest any part may reach (drifts and snowballs included).</summary>
    public const float MaxHeight = .55f;
    /// <summary>The edge sinks this far into the floor, so no gap shows on uneven ground.</summary>
    public const float Sink = .02f;
    /// <summary>The share of the radius the texture spans from its centre to its side.</summary>
    public const float Reach = 1.3f;

    public static int Seed(float x, float y, float z) =>
        unchecked((int)Math.Round(x * 10f) * 19349663 ^ (int)Math.Round(y * 10f) * 83492791 ^ (int)Math.Round(z * 10f) * 73856093 ^ 0x2f6b);

    /// <summary>The pile's shape: footprint, height anywhere on it, and where its snowballs lie.</summary>
    public sealed class Shape
    {
        private readonly int _seed;
        private readonly float[] _amp = new float[4], _phase = new float[4];
        private static readonly int[] Freq = { 2, 3, 5, 8 };
        private readonly (float X, float Z, float R, float H)[] _drifts, _clumps;
        public readonly (float X, float Y, float Z, float R)[] Balls;

        public Shape(int seed)
        {
            _seed = seed;
            var rng = new Random(seed);
            for (int i = 0; i < _amp.Length; i++)
            {
                _amp[i] = (float)(rng.NextDouble() * .5 + .5) * (i == 0 ? .09f : i == 1 ? .06f : i == 2 ? .04f : .02f);
                _phase[i] = (float)(rng.NextDouble() * Math.PI * 2);
            }
            // Two to four drifts: rounder heaps leaning on the mound, like snow shovelled on in a few loads.
            _drifts = new (float, float, float, float)[2 + rng.Next(3)];
            for (int i = 0; i < _drifts.Length; i++)
            {
                double a = rng.NextDouble() * Math.PI * 2;
                float d = .15f + (float)rng.NextDouble() * .25f;
                _drifts[i] = ((float)Math.Cos(a) * d * RadiusX, (float)Math.Sin(a) * d * RadiusZ,
                              .16f + (float)rng.NextDouble() * .1f, .08f + (float)rng.NextDouble() * .08f);
            }
            // Clumps: small hard lumps of packed snow scattered over the slopes.
            _clumps = new (float, float, float, float)[10 + rng.Next(6)];
            for (int i = 0; i < _clumps.Length; i++)
            {
                double a = rng.NextDouble() * Math.PI * 2;
                float d = (float)Math.Sqrt(rng.NextDouble()) * .85f;
                _clumps[i] = ((float)Math.Cos(a) * d * RadiusX, (float)Math.Sin(a) * d * RadiusZ,
                              .045f + (float)rng.NextDouble() * .05f, .018f + (float)rng.NextDouble() * .025f);
            }
            // Three snowballs bedded into the top, a little apart.
            Balls = new (float, float, float, float)[3];
            double start = rng.NextDouble() * Math.PI * 2;
            for (int i = 0; i < 3; i++)
            {
                double a = start + i * Math.PI * 2 / 3 + (rng.NextDouble() - .5) * .6;
                float d = .07f + (float)rng.NextDouble() * .07f, r = .07f + (float)rng.NextDouble() * .012f;
                float x = (float)Math.Cos(a) * d, z = (float)Math.Sin(a) * d;
                Balls[i] = (x, HeightAt(x, z) + r * .55f, z, r);
            }
        }

        /// <summary>The footprint's radius toward angle <paramref name="angle"/> as a share of the nominal ellipse (about 0.8-1.2).</summary>
        public float Edge(float angle)
        {
            float r = 1f;
            for (int i = 0; i < _amp.Length; i++) r += _amp[i] * (float)Math.Sin(Freq[i] * angle + _phase[i]);
            return r;
        }

        /// <summary>How far out a point lies: 0 at the centre, 1 on the footprint's edge.</summary>
        public float Out(float x, float z)
        {
            float a = (float)Math.Atan2(z, x);
            float ex = x / RadiusX, ez = z / RadiusZ;
            return (float)Math.Sqrt(ex * ex + ez * ez) / Edge(a < 0 ? a + (float)Math.PI * 2 : a);
        }

        /// <summary>The snow's height above the floor at a point (negative past the edge).</summary>
        public float HeightAt(float x, float z)
        {
            float t = Out(x, z);
            if (t >= 1f) return -Sink;
            // A soft dome that rolls off at the edge, drifts heaped on it, and fine bumps that fade towards the rim.
            float body = Height * (float)Math.Pow(1f - t * t, .75f);
            float drifts = 0f;
            foreach (var d in _drifts)
            {
                float dx = x - d.X, dz = z - d.Z;
                drifts = Math.Max(drifts, d.H * (float)Math.Exp(-(dx * dx + dz * dz) / (2f * d.R * d.R * .35f)));
            }
            float clumps = 0f;
            foreach (var c in _clumps)
            {
                float dx = x - c.X, dz = z - c.Z;
                clumps += c.H * (float)Math.Exp(-(dx * dx + dz * dz) / (2f * c.R * c.R));
            }
            float fade = 1f - t * t;
            float bumps = (Fbm(x * 6f, z * 6f, _seed) - .5f) * .1f + (Fbm(x * 16f, z * 16f, _seed + 9) - .5f) * .035f;
            float h = body + drifts * fade + clumps * (float)Math.Sqrt(fade) + bumps * fade;
            return Math.Min(MaxHeight, h - Sink * t * t * t * t);
        }
    }

    /// <summary>
    /// The mesh around the origin, in metres: x/z across, y up. Positions are xyz triples, UVs map the texture over
    /// the footprint (snowballs take a corner of it), triangles wind clockwise seen from outside (Unity's front face).
    /// </summary>
    public static void Mesh(int seed, out float[] positions, out float[] uvs, out int[] triangles)
    {
        var shape = new Shape(seed);
        var pos = new List<float>();
        var uv = new List<float>();
        var tris = new List<int>();
        float spanX = 2f * Reach * RadiusX, spanZ = 2f * Reach * RadiusZ;
        void Vertex(float x, float y, float z, float u, float v) { pos.Add(x); pos.Add(y); pos.Add(z); uv.Add(u); uv.Add(v); }

        // The mound: a centre vertex and rings out to the footprint's edge.
        Vertex(0f, shape.HeightAt(0f, 0f), 0f, .5f, .5f);
        for (int ring = 1; ring <= Rings; ring++)
        {
            float t = (float)ring / Rings;
            t = 1f - (1f - t) * (1f - t) * .35f - (1f - t) * .65f; // rings crowd towards the rim, where the slope turns
            for (int s = 0; s < Segments; s++)
            {
                float a = s * (float)Math.PI * 2f / Segments;
                float e = shape.Edge(a) * Math.Min(t, .999f);
                float x = (float)Math.Cos(a) * RadiusX * e, z = (float)Math.Sin(a) * RadiusZ * e;
                float y = ring == Rings ? -Sink : shape.HeightAt(x, z);
                Vertex(x, y, z, .5f + x / spanX, .5f + z / spanZ);
            }
        }
        for (int s = 0; s < Segments; s++) { tris.Add(0); tris.Add(1 + (s + 1) % Segments); tris.Add(1 + s); }
        for (int ring = 1; ring < Rings; ring++)
        {
            int inner = 1 + (ring - 1) * Segments, outer = inner + Segments;
            for (int s = 0; s < Segments; s++)
            {
                int n = (s + 1) % Segments;
                tris.Add(inner + s); tris.Add(inner + n); tris.Add(outer + s);
                tris.Add(inner + n); tris.Add(outer + n); tris.Add(outer + s);
            }
        }

        // The snowballs: slightly lumpy spheres in the same mesh.
        int ballIndex = 0;
        foreach (var b in shape.Balls)
        {
            int first = pos.Count / 3;
            for (int ring = 0; ring <= BallRings; ring++)
            {
                float lat = (float)Math.PI * ring / BallRings;
                for (int s = 0; s <= BallSegments; s++)
                {
                    float lon = (float)Math.PI * 2f * s / BallSegments;
                    float nx = (float)(Math.Sin(lat) * Math.Cos(lon)), ny = (float)Math.Cos(lat), nz = (float)(Math.Sin(lat) * Math.Sin(lon));
                    float r = b.R * (1f + (Fbm(nx * 3f + 5f, nz * 3f + ny * 2f + 5f, seed + 31 + ballIndex) - .5f) * .16f);
                    // Ball texture: a small patch of the snow texture in its corner.
                    Vertex(b.X + nx * r, b.Y + ny * r, b.Z + nz * r, .04f + .14f * s / BallSegments, .04f + .14f * ring / BallRings);
                }
            }
            for (int ring = 0; ring < BallRings; ring++)
                for (int s = 0; s < BallSegments; s++)
                {
                    int a = first + ring * (BallSegments + 1) + s, b2 = a + BallSegments + 1;
                    tris.Add(a); tris.Add(a + 1); tris.Add(b2);
                    tris.Add(a + 1); tris.Add(b2 + 1); tris.Add(b2);
                }
            ballIndex++;
        }
        positions = pos.ToArray();
        uvs = uv.ToArray();
        triangles = tris.ToArray();
    }

    /// <summary>The pile's texture as RGBA bytes, row by row from v = 0, <see cref="TextureSize"/> square: packed snow
    /// with soft blue hollows, grainy crust and a few sparkling crystals.</summary>
    public static byte[] Texture(int seed)
    {
        const int n = TextureSize;
        var rng = new Random(seed ^ 0x1b873593);
        var bytes = new byte[n * n * 4];
        float[] snow = { .93f, .96f, 1f }, hollow = { .74f, .83f, .94f };
        for (int py = 0; py < n; py++)
        for (int px = 0; px < n; px++)
        {
            float broad = Fbm(px / 22f, py / 22f, seed + 3), grain = Hash(px, py, seed + 4);
            float shade = Smooth(.3f, .75f, broad) * .5f + grain * .1f;
            int at = (py * n + px) * 4;
            for (int k = 0; k < 3; k++)
            {
                float c = hollow[k] + (snow[k] - hollow[k]) * Math.Min(1f, .35f + shade);
                bytes[at + k] = (byte)Math.Round(Math.Max(0f, Math.Min(1f, c)) * 255f);
            }
            bytes[at + 3] = 255;
        }
        // Crystals: single bright pixels with a faint cross, scattered.
        for (int i = 0; i < n * n / 140; i++)
        {
            int x = 1 + rng.Next(n - 2), y = 1 + rng.Next(n - 2);
            Bright(bytes, x, y, 1f);
            Bright(bytes, x + 1, y, .5f); Bright(bytes, x - 1, y, .5f); Bright(bytes, x, y + 1, .5f); Bright(bytes, x, y - 1, .5f);
        }
        return bytes;
    }

    private static void Bright(byte[] bytes, int x, int y, float a)
    {
        int at = (y * TextureSize + x) * 4;
        for (int k = 0; k < 3; k++) bytes[at + k] = (byte)Math.Round(bytes[at + k] + (255 - bytes[at + k]) * a);
    }

    private static float Smooth(float e0, float e1, float x)
    {
        float t = Math.Max(0f, Math.Min(1f, (x - e0) / (e1 - e0)));
        return t * t * (3f - 2f * t);
    }

    private static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xffffff) / 16777216f;
        }
    }

    private static float Noise(float x, float y, int seed)
    {
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
        float fx = x - xi, fy = y - yi;
        fx = fx * fx * (3f - 2f * fx);
        fy = fy * fy * (3f - 2f * fy);
        float a = Hash(xi, yi, seed), b = Hash(xi + 1, yi, seed), c = Hash(xi, yi + 1, seed), d = Hash(xi + 1, yi + 1, seed);
        float top = a + (b - a) * fx, bottom = c + (d - c) * fx;
        return top + (bottom - top) * fy;
    }

    private static float Fbm(float x, float y, int seed) =>
        .55f * Noise(x, y, seed) + .3f * Noise(x * 2.1f, y * 2.1f, seed + 1) + .15f * Noise(x * 4.3f, y * 4.3f, seed + 2);
}
