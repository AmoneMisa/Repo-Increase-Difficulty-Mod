using System;
using System.Collections.Generic;

namespace IncreaseHardMod.Events;

/// <summary>
/// Engine-free geometry and texture of one ice puddle (New Year event), shared with tests/EventTests and the
/// preview tool. A puddle is a single low dome with a ragged edge; its texture has a frosted rim that follows that
/// edge, milky patches, branching cracks and a few glints. Everything comes from a seed, so every client that
/// builds a puddle from the same seed gets the same one.
/// </summary>
public static class IcePuddleShape
{
    public const int Segments = 72, TextureSize = 256;
    /// <summary>Height of the dome's centre above the floor (metres); the edge sits on the floor.</summary>
    public const float Dome = .008f;
    private static readonly float[] Rings = { 0f, .3f, .55f, .75f, .88f, .96f, 1f };

    /// <summary>The seed of a puddle at a floor position, the same on every client (positions come from the host).</summary>
    public static int Seed(float x, float y, float z) =>
        unchecked((int)Math.Round(x * 10f) * 73856093 ^ (int)Math.Round(y * 10f) * 19349663 ^ (int)Math.Round(z * 10f) * 83492791);

    /// <summary>The edge: radius at angle <paramref name="angle"/> as a share of the nominal radius (about 0.75-1.25).</summary>
    public sealed class Edge
    {
        private readonly float[] _amp = new float[5], _phase = new float[5];
        private static readonly int[] Freq = { 2, 3, 5, 7, 11 };

        public Edge(int seed)
        {
            var rng = new Random(seed);
            for (int i = 0; i < _amp.Length; i++)
            {
                _amp[i] = (float)(rng.NextDouble() * .5 + .5) * (i == 0 ? .1f : i == 1 ? .08f : i == 2 ? .045f : .025f);
                _phase[i] = (float)(rng.NextDouble() * Math.PI * 2);
            }
        }

        public float At(float angle)
        {
            float r = 1f;
            for (int i = 0; i < _amp.Length; i++) r += _amp[i] * (float)Math.Sin(Freq[i] * angle + _phase[i]);
            return r;
        }

        /// <summary>The farthest the edge can reach, as a share of the nominal radius (the sum of the largest amplitudes).</summary>
        public const float MaxShare = 1.28f;
        /// <summary>The share of the nominal radius the texture spans from its centre to its side (a margin past <see cref="MaxShare"/>).</summary>
        public const float Reach = 1.3f;
    }

    /// <summary>
    /// The mesh around the origin, in metres: x/z across, y up. Positions are xyz triples, UVs map the texture over
    /// a square of 2 * <see cref="Edge.Reach"/> * radius, triangles wind clockwise seen from above (Unity's front face).
    /// </summary>
    public static void Mesh(int seed, float radius, out float[] positions, out float[] uvs, out int[] triangles)
    {
        var edge = new Edge(seed);
        var pos = new List<float> { 0f, Dome, 0f };
        var uv = new List<float> { .5f, .5f };
        float span = 2f * Edge.Reach * radius;
        for (int ring = 1; ring < Rings.Length; ring++)
        {
            float t = Rings[ring];
            float y = Dome * (1f - t * t * t * t);
            for (int s = 0; s < Segments; s++)
            {
                float a = s * (float)Math.PI * 2f / Segments;
                float r = radius * edge.At(a) * t;
                float x = r * (float)Math.Cos(a), z = r * (float)Math.Sin(a);
                pos.Add(x); pos.Add(y); pos.Add(z);
                uv.Add(.5f + x / span); uv.Add(.5f + z / span);
            }
        }
        var tris = new List<int>();
        for (int s = 0; s < Segments; s++)
        {
            int a = 1 + s, b = 1 + (s + 1) % Segments;
            tris.Add(0); tris.Add(b); tris.Add(a);
        }
        for (int ring = 1; ring < Rings.Length - 1; ring++)
        {
            int inner = 1 + (ring - 1) * Segments, outer = inner + Segments;
            for (int s = 0; s < Segments; s++)
            {
                int n = (s + 1) % Segments;
                int i0 = inner + s, i1 = inner + n, o0 = outer + s, o1 = outer + n;
                tris.Add(i0); tris.Add(i1); tris.Add(o0);
                tris.Add(i1); tris.Add(o1); tris.Add(o0);
            }
        }
        positions = pos.ToArray();
        uvs = uv.ToArray();
        triangles = tris.ToArray();
    }

    /// <summary>The puddle's texture as RGBA bytes, row by row from v = 0, <see cref="TextureSize"/> square.</summary>
    public static byte[] Texture(int seed)
    {
        const int n = TextureSize;
        var edge = new Edge(seed);
        var rng = new Random(seed ^ 0x5bd1e995);
        var rgb = new float[n * n * 3];
        // Clear ice is a deep cold blue; frost and cracks are near white.
        float[] deep = { .30f, .52f, .70f }, clear = { .52f, .74f, .90f }, frost = { .86f, .93f, .99f };
        float rim(int px, int py)
        {
            // Distance from the centre as a share of the edge at that angle: 1 on the edge.
            float x = (px + .5f) / n - .5f, y = (py + .5f) / n - .5f;
            float a = (float)Math.Atan2(y, x);
            float d = (float)Math.Sqrt(x * x + y * y) * 2f * Edge.Reach;
            return d / edge.At(a < 0 ? a + (float)Math.PI * 2f : a);
        }
        for (int py = 0; py < n; py++)
        for (int px = 0; px < n; px++)
        {
            float e = rim(px, py);
            float cloud = Fbm(px / 40f, py / 40f, seed), fine = Fbm(px / 9f, py / 9f, seed + 7);
            float depth = Smooth(.15f, .85f, cloud);
            var c = new float[3];
            for (int k = 0; k < 3; k++) c[k] = Lerp(deep[k], clear[k], depth);
            // Milky air bubbles and a frosted band along the edge, ragged by noise.
            float milky = Smooth(.7f, .86f, fine) * .25f;
            float band = Smooth(.86f, 1f, e + .06f * (cloud - .5f));
            float white = Math.Min(1f, milky + band * .9f);
            for (int k = 0; k < 3; k++) rgb[(py * n + px) * 3 + k] = Lerp(c[k], frost[k], white);
        }
        // Cracks: a few long ones from near the middle out towards the rim, each with short branches.
        int cracks = 4 + rng.Next(3);
        for (int i = 0; i < cracks; i++)
        {
            double a = rng.NextDouble() * Math.PI * 2;
            float sx = n * .5f + (float)(rng.NextDouble() - .5) * n * .25f, sy = n * .5f + (float)(rng.NextDouble() - .5) * n * .25f;
            Crack(rgb, rim, rng, sx, sy, a, 90 + rng.Next(70), 1.0f, 2);
        }
        // Glints: soft diagonal streaks of light across the sheet, brightest in the clear middle.
        int glints = 2 + rng.Next(2);
        double dir = rng.NextDouble() * Math.PI;
        float gx = (float)Math.Cos(dir), gy = (float)Math.Sin(dir);
        for (int g = 0; g < glints; g++)
        {
            float offset = (float)(rng.NextDouble() - .5) * n * .5f, width = n * (.012f + (float)rng.NextDouble() * .03f);
            float length = n * (.15f + (float)rng.NextDouble() * .2f), along0 = (float)(rng.NextDouble() - .5) * n * .3f;
            for (int py = 0; py < n; py++)
            for (int px = 0; px < n; px++)
            {
                float x = px - n * .5f, y = py - n * .5f;
                float across = -x * gy + y * gx - offset, along = x * gx + y * gy - along0;
                float s = (float)Math.Exp(-across * across / (2f * width * width)) * (float)Math.Exp(-along * along / (2f * length * length));
                float e = rim(px, py);
                s *= 1f - Smooth(.7f, .95f, e);
                if (s < .01f) continue;
                int at = (py * n + px) * 3;
                for (int k = 0; k < 3; k++) rgb[at + k] = Lerp(rgb[at + k], 1f, s * .75f);
            }
        }
        var bytes = new byte[n * n * 4];
        for (int i = 0; i < n * n; i++)
        {
            for (int k = 0; k < 3; k++) bytes[i * 4 + k] = (byte)Math.Round(Math.Max(0f, Math.Min(1f, rgb[i * 3 + k])) * 255f);
            bytes[i * 4 + 3] = 255;
        }
        return bytes;
    }

    private static void Crack(float[] rgb, Func<int, int, float> rim, Random rng, float x, float y, double angle, int steps, float strength, int depth)
    {
        const int n = TextureSize;
        for (int i = 0; i < steps; i++)
        {
            // Mostly straight with small kinks, one pixel per step so the seam stays unbroken.
            angle += (rng.NextDouble() - .5) * .22;
            x += (float)Math.Cos(angle);
            y += (float)Math.Sin(angle);
            int px = (int)x, py = (int)y;
            if (px < 1 || py < 1 || px >= n - 1 || py >= n - 1 || rim(px, py) > .97f) return;
            float fade = strength * (1f - .5f * i / steps);
            Paint(rgb, px, py, .85f * fade);
            // A darker hairline beside the white seam gives the crack some depth.
            Dark(rgb, px + 1, py + 1, .25f * fade);
            if (fade > .7f) { Paint(rgb, px + 1, py, .45f * fade); Paint(rgb, px, py + 1, .45f * fade); }
            if (depth > 0 && rng.NextDouble() < .035)
                Crack(rgb, rim, rng, x, y, angle + (rng.Next(2) == 0 ? 1 : -1) * (.5 + rng.NextDouble() * .5), 15 + rng.Next(35), fade * .7f, depth - 1);
        }
    }

    private static void Paint(float[] rgb, int x, int y, float a)
    {
        int at = (y * TextureSize + x) * 3;
        for (int k = 0; k < 3; k++) rgb[at + k] = Lerp(rgb[at + k], .97f, a);
    }

    private static void Dark(float[] rgb, int x, int y, float a)
    {
        if (x < 0 || y < 0 || x >= TextureSize || y >= TextureSize) return;
        int at = (y * TextureSize + x) * 3;
        for (int k = 0; k < 3; k++) rgb[at + k] = Lerp(rgb[at + k], rgb[at + k] * .6f, a);
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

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
        return Lerp(Lerp(a, b, fx), Lerp(c, d, fx), fy);
    }

    private static float Fbm(float x, float y, int seed) =>
        .55f * Noise(x, y, seed) + .3f * Noise(x * 2.1f, y * 2.1f, seed + 1) + .15f * Noise(x * 4.3f, y * 4.3f, seed + 2);
}
