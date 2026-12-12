using IncreaseHardMod.Visuals;
using UnityEngine;
using UnityEngine.Rendering;

namespace IncreaseHardMod.Events;

/// <summary>Local props and effects of the New Year event: snow piles, ice puddles, snowball splats and the
/// snowfall at a filled quota. Everything is built from primitives and particles on each client.</summary>
internal static class WinterVisuals
{
    private static Material _flake;
    private static Material Flake => _flake != null ? _flake : _flake = GlowTextures.Sprite(GlowTextures.Soft, "IHM Snowflake");

    /// <summary>A snow pile: one lumpy mound with drifts and three snowballs on top (<see cref="SnowPileShape"/>), in
    /// a grainy snow texture. Not solid; nothing to trip on. The seed comes from the position, so every client builds
    /// the same pile.</summary>
    internal static GameObject Pile(Vector3 floor)
    {
        int seed = SnowPileShape.Seed(floor.x, floor.y, floor.z);
        var root = new GameObject("IHM Snow Pile");
        root.transform.SetPositionAndRotation(floor, Quaternion.identity);
        var t = root.transform;
        SnowPileShape.Mesh(seed, out var positions, out var uvs, out var triangles);
        var mesh = BuildMesh("IHM Snow Pile", positions, uvs, triangles);
        var texture = BuildTexture("IHM Snow Pile", SnowPileShape.Texture(seed), SnowPileShape.TextureSize, TextureWrapMode.Repeat);
        var material = EventProps.Mat(Color.white, 0f, .22f, 0f);
        material.name = "IHM Snow Pile";
        material.mainTexture = texture;
        // Snow should stay white in a dark room: a faint glow from its own texture.
        material.EnableKeyword("_EMISSION");
        material.SetTexture("_EmissionMap", texture);
        material.SetColor("_EmissionColor", new Color(.09f, .1f, .12f));
        root.AddComponent<MeshFilter>().sharedMesh = mesh;
        root.AddComponent<MeshRenderer>().sharedMaterial = material;
        root.AddComponent<OwnedAssets>().Set(mesh, texture, material);
        var label = EventProps.Label(t, new Vector3(0f, .95f, 0f), Localization.GameLanguage.Russian ? "СНЕЖКИ" : "SNOWBALLS", 2.2f, new Color(.75f, .92f, 1f));
        root.AddComponent<FaceCamera>().Label = label.transform;
        var sparkle = Particles(t, new Vector3(0f, .4f, 0f), "Pile Sparkle", world: false);
        var main = sparkle.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1f, 2f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(.02f, .1f);
        main.startSize = new ParticleSystem.MinMaxCurve(.02f, .05f);
        main.startColor = new Color(.85f, .95f, 1f, .8f);
        main.maxParticles = 20;
        var shape = sparkle.shape; shape.shapeType = ParticleSystemShapeType.Hemisphere; shape.radius = .6f;
        var emission = sparkle.emission; emission.rateOverTime = 5f;
        sparkle.Play();
        return root;
    }

    /// <summary>An ice puddle: one low dome with a ragged edge (<see cref="IcePuddleShape"/>), textured with a frosted
    /// rim, milky patches, cracks and glints, on a glossy material. Not solid. The seed comes from the position, so
    /// every client builds the same puddle.</summary>
    internal static GameObject Puddle(Vector3 floor, float radius, float yaw)
    {
        int seed = IcePuddleShape.Seed(floor.x, floor.y, floor.z);
        var root = new GameObject("IHM Ice Puddle");
        root.transform.SetPositionAndRotation(floor + Vector3.up * .004f, Quaternion.Euler(0f, yaw, 0f));

        IcePuddleShape.Mesh(seed, radius, out var positions, out var uvs, out var triangles);
        var mesh = BuildMesh("IHM Ice Puddle", positions, uvs, triangles);
        var texture = BuildTexture("IHM Ice Puddle", IcePuddleShape.Texture(seed), IcePuddleShape.TextureSize, TextureWrapMode.Clamp);

        var material = EventProps.Mat(Color.white, 0f, .93f, .1f);
        material.name = "IHM Ice Puddle";
        material.mainTexture = texture;
        // A faint glow from the same texture keeps the cracks and frost readable in the game's dark rooms.
        material.EnableKeyword("_EMISSION");
        material.SetTexture("_EmissionMap", texture);
        material.SetColor("_EmissionColor", new Color(.16f, .19f, .22f));

        root.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = root.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        root.AddComponent<OwnedAssets>().Set(mesh, texture, material);
        return root;
    }

    private static Mesh BuildMesh(string name, float[] positions, float[] uvs, int[] triangles)
    {
        var vertices = new Vector3[positions.Length / 3];
        var uv = new Vector2[vertices.Length];
        for (int i = 0; i < vertices.Length; i++)
        {
            vertices[i] = new Vector3(positions[i * 3], positions[i * 3 + 1], positions[i * 3 + 2]);
            uv[i] = new Vector2(uvs[i * 2], uvs[i * 2 + 1]);
        }
        var mesh = new Mesh { name = name, vertices = vertices, uv = uv, triangles = triangles };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Texture2D BuildTexture(string name, byte[] rgba, int size, TextureWrapMode wrap)
    {
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
        {
            name = name, wrapMode = wrap, filterMode = FilterMode.Trilinear, anisoLevel = 4,
        };
        var pixels = new Color32[size * size];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(rgba[i * 4], rgba[i * 4 + 1], rgba[i * 4 + 2], 255);
        texture.SetPixels32(pixels); // the top level only: Apply builds the mip chain
        texture.Apply(true, true);
        return texture;
    }

    /// <summary>A puff of snow where a snowball was taken from a pile.</summary>
    internal static void Scoop(Vector3 floor)
    {
        Burst(floor + Vector3.up * .4f, 14, .6f, 1.8f, .05f, .12f);
        try { ItemAudio.Cue("sticky_hit", .18f).Play(floor); } catch { }
    }

    /// <summary>A snowball bursting where it hit.</summary>
    internal static void Splat(Vector3 at)
    {
        Burst(at, 26, 1.2f, 3.2f, .04f, .11f);
        try { ItemAudio.Cue("sticky_hit", .35f).Play(at); } catch { }
    }

    /// <summary>Ice chips flying where somebody slipped.</summary>
    internal static void Crack(Vector3 floor)
    {
        Burst(floor + Vector3.up * .1f, 18, 1f, 2.5f, .03f, .07f, new Color(.75f, .9f, 1f, .9f));
        try { ItemAudio.Cue("power_down", .2f).Play(floor); } catch { }
    }

    /// <summary>Snow falling over an extraction point whose quota was just filled, and around the local player.</summary>
    internal static void Snowfall(Vector3 extraction)
    {
        Fall(null, extraction + Vector3.up * 6f, 9f, 260f);
        var cam = Camera.main;
        if (cam != null) Fall(cam.transform, Vector3.up * 4f, 7f, 160f);
        try { ItemAudio.Cue("ping_cosmetic", .5f).Play(extraction); } catch { }
    }

    private static void Fall(Transform follow, Vector3 at, float width, float rate)
    {
        var ps = Particles(null, follow != null ? follow.position + at : at, "Snowfall", world: true);
        var main = ps.main;
        main.loop = true;
        main.duration = WinterRules.SnowfallSeconds;
        main.startLifetime = new ParticleSystem.MinMaxCurve(4f, 6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(.4f, .9f);
        main.startSize = new ParticleSystem.MinMaxCurve(.04f, .1f);
        main.startColor = new Color(1f, 1f, 1f, .9f);
        main.maxParticles = 1200;
        main.gravityModifier = .04f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(width * 2f, width * 2f, .5f); // flat once turned: the box lies level
        shape.rotation = new Vector3(90f, 0f, 0f); // emit downwards
        var emission = ps.emission; emission.rateOverTime = rate;
        ps.Play();
        var stop = ps.gameObject.AddComponent<StopAfter>();
        stop.Seconds = WinterRules.SnowfallSeconds;
        stop.Follow = follow;
        stop.Offset = at;
    }

    private static void Burst(Vector3 at, int count, float minSpeed, float maxSpeed, float minSize, float maxSize, Color? color = null)
    {
        var ps = Particles(null, at, "Snow Burst", world: true);
        var main = ps.main;
        main.loop = false;
        main.duration = .2f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.5f, 1.1f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(minSpeed, maxSpeed);
        main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
        main.startColor = color ?? new Color(.95f, .97f, 1f, 1f);
        main.gravityModifier = .9f;
        main.maxParticles = count;
        main.stopAction = ParticleSystemStopAction.Destroy;
        var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = .08f;
        var emission = ps.emission; emission.rateOverTime = 0f; emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
        ps.Play();
    }

    private static ParticleSystem Particles(Transform parent, Vector3 at, string name, bool world)
    {
        var go = new GameObject("IHM " + name);
        if (parent != null) { go.transform.SetParent(parent, false); go.transform.localPosition = at; }
        else go.transform.position = at;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.simulationSpace = world ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
        var fade = ps.colorOverLifetime; fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .1f), new GradientAlphaKey(.9f, .75f), new GradientAlphaKey(0f, 1f) });
        fade.color = g;
        var noise = ps.noise; noise.enabled = true; noise.strength = .25f; noise.frequency = .4f;
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = Flake;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return ps;
    }

    /// <summary>Stops a looping effect after a while and removes it once its last particles are gone. With
    /// <see cref="Follow"/> the emitter keeps above it (position only, so looking around does not tilt the snow).</summary>
    private sealed class StopAfter : MonoBehaviour
    {
        internal float Seconds;
        internal Transform Follow;
        internal Vector3 Offset;
        private float _born;
        private bool _stopped;
        private void Start() => _born = Time.time;
        private void Update()
        {
            float age = Time.time - _born;
            if (Follow != null) transform.position = Follow.position + Offset;
            if (!_stopped && age >= Seconds)
            {
                _stopped = true;
                var ps = GetComponent<ParticleSystem>();
                if (ps != null) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
            if (age >= Seconds + 7f) Destroy(gameObject);
        }
    }

    /// <summary>Frees a puddle's own mesh, texture and material with it.</summary>
    private sealed class OwnedAssets : MonoBehaviour
    {
        private Object[] _assets;
        internal void Set(params Object[] assets) => _assets = assets;
        private void OnDestroy()
        {
            if (_assets == null) return;
            foreach (var a in _assets) if (a != null) Destroy(a);
        }
    }

    /// <summary>Keeps a pile's label turned to the camera.</summary>
    private sealed class FaceCamera : MonoBehaviour
    {
        internal Transform Label;
        private void LateUpdate() => EventProps.Face(Label);
    }
}
