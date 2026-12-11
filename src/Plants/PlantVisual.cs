using System.Collections.Generic;
using IncreaseHardMod.Visuals;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace IncreaseHardMod.Plants;

/// <summary>
/// A placed plant on every client: the embedded Blender model (src/Art/plant_*.mesh.json, tools/build_plants.py),
/// animated from the host's phase. Flytrap: the jaws breathe half open, gape and tremble while someone is in reach,
/// clamp shut and chew while eating, then the plant wilts away. Spores: faint motes over the caps; a burst of spores
/// when stepped on, then the patch shrinks away. No colliders: the plants never block anyone.
/// </summary>
internal sealed class PlantVisual : MonoBehaviour
{
    private PlantKind _kind;
    private Transform _head, _jawUp, _jawDown;
    private readonly List<Transform> _shrooms = new();
    private Quaternion _headRest = Quaternion.identity;
    private Vector3 _headPos;
    private readonly List<Mesh> _meshes = new();
    private readonly List<Material> _materials = new();
    private readonly List<Color> _colors = new();
    private float _open, _seed, _born, _snapAt = -10f, _dyingAt = -1f, _nextIdle, _nextChew, _look;
    private bool _close, _spat;
    private PlantPhase _shown;
    private PlayerAvatar _victim;
    private ParticleSystem _motes;

    private const float SpawnSeconds = 1.4f, WiltSeconds = 1.5f, BurstSeconds = .6f, HearIdle = 16f;

    internal static PlantVisual Create(LevelPlants.Plant plant)
    {
        var go = new GameObject(plant.Kind == PlantKind.Flytrap ? "IHM Flytrap" : "IHM Spore Mushrooms");
        go.transform.SetPositionAndRotation(plant.Pos, Quaternion.Euler(0f, plant.Yaw, 0f));
        var v = go.AddComponent<PlantVisual>();
        v._kind = plant.Kind;
        v._seed = Random.value * 10f;
        v._shown = plant.Phase;
        v._born = Time.time;
        v._nextIdle = Time.time + Random.Range(2f, 6f);
        v.Build(plant.Kind == PlantKind.Flytrap ? "plant_flytrap" : "plant_spores");
        if (plant.Kind == PlantKind.Spores)
            v._motes = SporeFx.Motes(go.transform, new Vector3(0f, .35f, 0f));
        if (plant.Kind == PlantKind.Flytrap && v.Hears(20f)) v.Sound("plant_trap_spawn", .5f);
        v.transform.localScale = Vector3.one * .01f;
        return v;
    }

    private void Build(string art)
    {
        try
        {
            var model = ItemArt.LoadModel(art);
            var template = ItemArt.WeaponMaterialDonor(null);
            if (template == null) template = new Material(Shader.Find("Standard"));
            var pivots = new Dictionary<string, Vector3>();
            if (model.pivots != null) foreach (var p in model.pivots) pivots[p.name] = p.position;
            var groups = new Dictionary<string, Transform>();
            Transform Group(string name)
            {
                if (groups.TryGetValue(name, out var g)) return g;
                g = new GameObject(name).transform;
                // Jaws hang on the head; everything turns around its own pivot.
                var parent = name is "jaw_up" or "jaw_down" ? Group("head") : transform;
                g.SetParent(parent, false);
                var pivot = pivots.TryGetValue(name, out var pv) ? pv : Vector3.zero;
                var parentPivot = parent == transform ? Vector3.zero : pivots.TryGetValue(parent.name, out var pp) ? pp : Vector3.zero;
                g.localPosition = pivot - parentPivot;
                groups[name] = g;
                return g;
            }
            var batches = new Dictionary<string, (string group, Color color, string texture, List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t)>();
            foreach (var part in model.parts)
            {
                string group = part.name.Split('|')[0];
                Group(group);
                string key = group + "#" + ColorUtility.ToHtmlStringRGBA(part.color) + "#" + part.texture;
                if (!batches.TryGetValue(key, out var b))
                    batches[key] = b = (group, part.color, part.texture, new List<Vector3>(), new List<Vector3>(), new List<Vector2>(), new List<int>());
                var pivot = pivots.TryGetValue(group, out var gp) ? gp : Vector3.zero;
                int start = b.v.Count;
                for (int i = 0; i < part.vertices.Length; i++)
                {
                    b.v.Add(part.vertices[i] - pivot); b.n.Add(part.normals[i]);
                    b.uv.Add(part.uv != null && i < part.uv.Length ? part.uv[i] : Vector2.zero);
                }
                foreach (int t in part.triangles) b.t.Add(start + t);
            }
            var cache = new Dictionary<string, Material>();
            foreach (var b in batches.Values)
            {
                var mesh = new Mesh { name = "IHM " + art + " " + b.group, indexFormat = b.v.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(b.v); mesh.SetNormals(b.n); mesh.SetUVs(0, b.uv); mesh.SetTriangles(b.t, 0); mesh.RecalculateBounds();
                _meshes.Add(mesh);
                string mk = ColorUtility.ToHtmlStringRGBA(b.color) + b.texture;
                if (!cache.TryGetValue(mk, out var material))
                {
                    material = ItemArt.Paint(template, string.IsNullOrEmpty(b.texture) ? null : b.texture, b.color, "IHM " + art);
                    // The wet inside of the trap shines a little.
                    if (b.texture == "plant_flesh.png" && material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", .55f);
                    // The glowing spots on the caps (and nothing else) shine.
                    if (b.color.g > .9f && b.color.r > .6f && b.color.b < .4f)
                    {
                        material.EnableKeyword("_EMISSION");
                        material.SetColor("_EmissionColor", b.color * 2.2f);
                    }
                    _materials.Add(material);
                    cache[mk] = material;
                }
                var go = new GameObject("Mesh " + b.group);
                go.transform.SetParent(Group(b.group), false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
            }
            groups.TryGetValue("head", out _head);
            groups.TryGetValue("jaw_up", out _jawUp);
            groups.TryGetValue("jaw_down", out _jawDown);
            foreach (var kv in groups) if (kv.Key.StartsWith("shroom", System.StringComparison.Ordinal)) _shrooms.Add(kv.Value);
            if (_head != null) { _headRest = _head.localRotation; _headPos = _head.localPosition; }
            foreach (var m in _materials) _colors.Add(m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white);
        }
        catch (System.Exception e) { Plugin.Log.LogError($"[Plants] Model {art} failed: {e.Message}"); }
    }

    /// <summary>Every frame from LevelPlants: the host's phase, whether a player is in the flytrap's reach.</summary>
    internal void Drive(PlantPhase phase, bool someoneClose, PlayerAvatar victim)
    {
        if (victim != null) _victim = victim;
        if (phase != _shown)
        {
            if (phase == PlantPhase.Eating) { _snapAt = Time.time; Sound("plant_trap_snap", .85f); _nextChew = Time.time + .45f; }
            if (phase == PlantPhase.Gone) Die();
            _shown = phase;
        }
        if (_dyingAt >= 0f) { if (_kind == PlantKind.Flytrap) Wilt(); else Deflate(); return; }
        float grow = Mathf.Clamp01((Time.time - _born) / SpawnSeconds);
        transform.localScale = Vector3.one * Mathf.Max(.01f, BackOut(grow));
        if (_kind == PlantKind.Flytrap) Flytrap(phase, someoneClose, grow);
        else Mushrooms(grow);
    }

    // ---- flytrap

    private void Flytrap(PlantPhase phase, bool someoneClose, float grow)
    {
        float t = Time.time + _seed, dt = Time.deltaTime;
        if (someoneClose && !_close && phase == PlantPhase.Waiting) Sound("plant_trap_warn", .55f);
        _close = someoneClose;
        float target, speed, sinceSnap = Time.time - _snapAt;
        var pitchYaw = Vector2.zero;
        var push = Vector3.zero;
        if (grow < 1f)
        {
            // Spawn: unfurls from a drooping bud, the jaws opening last.
            target = 30f * Mathf.Clamp01((grow - .5f) * 2f); speed = 20f;
            pitchYaw.x = 55f * (1f - grow);
        }
        else if (phase == PlantPhase.Eating)
        {
            if (sinceSnap < .35f)
            {
                // Attack: a lunge forward as the jaws slam shut, then back.
                target = 0f; speed = 60f;
                push = Vector3.forward * (.28f * Mathf.Sin(Mathf.Clamp01(sinceSnap / .35f) * Mathf.PI));
                pitchYaw.x = -8f * Mathf.Sin(Mathf.Clamp01(sinceSnap / .35f) * Mathf.PI);
            }
            else
            {
                // Eating: chews in rhythm with its sound, the victim struggling makes the head jerk about.
                float chew = Mathf.Abs(Mathf.Sin((Time.time - _snapAt) * Mathf.PI / .43f));
                target = 1f + 9f * chew; speed = 25f;
                pitchYaw = new Vector2(6f * chew + 4f * Mathf.Sin(t * 17f), 10f * Mathf.Sin(t * 5.3f) + 4f * Mathf.Sin(t * 23f));
                if (Time.time >= _nextChew) { _nextChew = Time.time + 1.3f; Sound("plant_trap_chew", .7f); }
            }
        }
        else if (someoneClose)
        {
            // Warning: gapes wide, trembles, leans in at the nearest player.
            target = 46f + 4f * Mathf.Sin(t * 31f); speed = 14f;
            pitchYaw = new Vector2(-6f + 3f * Mathf.Sin(t * 40f), Look(dt) + 2f * Mathf.Sin(t * 37f));
            push = Vector3.forward * .06f;
        }
        else
        {
            // Idle: slow breathing, swaying, and turning to watch anyone nearby.
            target = 26f + 6f * Mathf.Sin(t * 1.3f); speed = 3f;
            pitchYaw = new Vector2(5f * Mathf.Sin(t * .9f), Look(dt) + 8f * Mathf.Sin(t * .6f));
            if (Time.time >= _nextIdle)
            {
                _nextIdle = Time.time + Random.Range(5f, 9f);
                if (Hears(HearIdle)) Sound("plant_trap_idle" + Random.Range(1, 4), .5f);
            }
        }
        _open = Mathf.Lerp(_open, target, dt * speed);
        Jaws(_open);
        if (_head != null)
        {
            _head.localRotation = _headRest * Quaternion.Euler(pitchYaw.x, pitchYaw.y, 3f * Mathf.Sin(t * 1.1f));
            _head.localPosition = Vector3.Lerp(_head.localPosition, _headPos + push, dt * 25f);
        }
    }

    /// <summary>Head yaw (degrees, smoothed) toward the nearest player within 8 m in front of the wall.</summary>
    private float Look(float dt)
    {
        float want = 0f, best = 64f;
        var list = SemiFunc.PlayerGetList();
        if (list != null)
            foreach (var p in list)
            {
                if (p == null || p.isDisabled) continue;
                var local = transform.InverseTransformPoint(p.transform.position);
                if (local.z < .2f || local.sqrMagnitude > best) continue;
                best = local.sqrMagnitude;
                want = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -35f, 35f);
            }
        _look = Mathf.Lerp(_look, want, dt * 3f);
        return _look;
    }

    private void Jaws(float open)
    {
        if (_jawUp != null) _jawUp.localRotation = Quaternion.Euler(-open, 0f, 0f);
        if (_jawDown != null) _jawDown.localRotation = Quaternion.Euler(open, 0f, 0f);
    }

    // ---- mushrooms

    private void Mushrooms(float grow)
    {
        float t = Time.time + _seed;
        for (int i = 0; i < _shrooms.Count; i++)
        {
            // A light sway from each foot, every mushroom on its own beat, with a slow breath of the caps.
            float a = 3.5f * Mathf.Sin(t * 1.3f + i * 1.9f) + 1.5f * Mathf.Sin(t * 2.9f + i);
            float b = 3f * Mathf.Sin(t * 1.05f + i * 2.7f);
            _shrooms[i].localRotation = Quaternion.Euler(a, 0f, b);
            _shrooms[i].localScale = new Vector3(1f, 1f + .025f * Mathf.Sin(t * 2.2f + i), 1f) * Mathf.Clamp01(grow * 1.4f - i * .05f);
        }
        if (Time.time >= _nextIdle)
        {
            _nextIdle = Time.time + Random.Range(6f, 10f);
            if (Hears(12f)) Sound("plant_spore_idle" + Random.Range(1, 3), .4f);
        }
    }

    // ---- going away

    private void Die()
    {
        _dyingAt = Time.time;
        if (_motes != null) _motes.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        if (_kind == PlantKind.Spores)
        {
            SporeFx.Burst(transform.position + Vector3.up * .3f);
            Sound("plant_spore_burst", .9f);
            return;
        }
        // A player freed alive pops out with a wet spit; either way the plant withers.
        if (_shown == PlantPhase.Eating && _victim != null && !_victim.isDisabled && !_victim.deadSet) { _spat = true; Sound("plant_trap_spit", .75f); }
        Sound("plant_trap_wilt", .55f);
    }

    private void Wilt()
    {
        float k = Mathf.Clamp01((Time.time - _dyingAt) / WiltSeconds);
        // Spits wide open if it let go, then droops, browns and shrinks into the wall.
        Jaws(Mathf.Lerp(_spat ? 55f : 10f, 35f, k));
        if (_head != null)
        {
            _head.localRotation = _headRest * Quaternion.Euler(70f * Smooth(k), 0f, 15f * Smooth(k));
            _head.localPosition = Vector3.Lerp(_head.localPosition, _headPos - Vector3.up * .1f * k, Time.deltaTime * 6f);
        }
        Tint(Color.Lerp(Color.white, new Color(.45f, .35f, .2f), Smooth(k)));
        transform.localScale = Vector3.one * Mathf.Lerp(1f, .01f, Smooth(Mathf.Clamp01((k - .45f) / .55f)));
        if (k >= 1f) Destroy(gameObject);
    }

    private void Deflate()
    {
        float k = Mathf.Clamp01((Time.time - _dyingAt) / BurstSeconds);
        for (int i = 0; i < _shrooms.Count; i++)
            _shrooms[i].localScale = new Vector3(1f + .3f * k, Mathf.Lerp(1f, .05f, Smooth(k)), 1f + .3f * k);
        Tint(Color.Lerp(Color.white, new Color(.4f, .38f, .35f), k));
        if (k >= 1f) Destroy(gameObject);
    }

    private void Tint(Color by)
    {
        for (int i = 0; i < _materials.Count && i < _colors.Count; i++)
            if (_materials[i] != null && _materials[i].HasProperty("_Color")) _materials[i].SetColor("_Color", _colors[i] * by);
    }

    private static float Smooth(float k) => k * k * (3f - 2f * k);
    private static float BackOut(float k) { k -= 1f; return 1f + k * k * (2.2f * k + 1.2f); }

    private bool Hears(float metres)
    {
        var me = SemiFunc.PlayerAvatarLocal();
        return me != null && (me.transform.position - transform.position).sqrMagnitude < metres * metres;
    }

    private void Sound(string cue, float volume)
    {
        try { PlantSound.Make(cue, volume).Play(transform.position + transform.forward * .5f + Vector3.up * .2f); }
        catch (System.Exception e) { Plugin.Log.LogWarning($"[Plants] Sound {cue}: {e.Message}"); }
    }

    private void OnDestroy()
    {
        foreach (var m in _meshes) if (m != null) Destroy(m);
        foreach (var m in _materials) if (m != null) Destroy(m);
    }
}

/// <summary>
/// Our own plant sounds played the way the game plays its monsters': through its Sound path (mixer, occlusion
/// low-pass, room reverb) with the audio type that picks the native source preset (falloff curve and mixer group):
/// Attack for the bite and the spore burst, HighFalloff for the quiet idle noises you only hear up close, Default for
/// the rest. Doppler off and a little pitch spread, like the native enemy cues.
/// </summary>
internal static class PlantSound
{
    internal static global::Sound Make(string cue, float volume)
    {
        var sound = ItemAudio.Cue(cue, volume);
        sound.Type = cue switch
        {
            "plant_trap_snap" or "plant_spore_burst" => AudioManager.AudioType.Attack,
            "plant_spore_hiss" => AudioManager.AudioType.HighFalloff,
            _ when cue.StartsWith("plant_trap_idle", System.StringComparison.Ordinal) ||
                   cue.StartsWith("plant_spore_idle", System.StringComparison.Ordinal) => AudioManager.AudioType.HighFalloff,
            _ => AudioManager.AudioType.Default,
        };
        sound.ReverbMix = 1f;          // the room's reverb, as native enemy sounds get
        sound.FalloffMultiplier = 1f;
        sound.OffscreenVolume = 1f;
        sound.OffscreenFalloff = 1f;
        sound.PitchRandom = .06f;
        sound.VolumeRandom = .06f;
        return sound;
    }
}

/// <summary>Spore particles: the faint motes over a patch, the burst when it is stepped on, the cloud round a player.</summary>
internal static class SporeFx
{
    internal static readonly Color Spore = new(.72f, .9f, .3f, .4f);
    private static Material _material;
    private static Material Material => _material != null ? _material : _material = GlowTextures.Sprite(GlowTextures.Soft, "IHM Spores");

    private static ParticleSystem Make(Transform parent, Vector3 at, string name, bool world)
    {
        var go = new GameObject(name);
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.localPosition = parent != null ? at : Vector3.zero;
        if (parent == null) go.transform.position = at;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.simulationSpace = world ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
        var noise = ps.noise; noise.enabled = true; noise.strength = .35f; noise.frequency = .5f;
        var fade = ps.colorOverLifetime; fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .2f), new GradientAlphaKey(.8f, .6f), new GradientAlphaKey(0f, 1f) });
        fade.color = g;
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = Material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return ps;
    }

    internal static ParticleSystem Motes(Transform parent, Vector3 at)
    {
        var ps = Make(parent, at, "Spore Motes", true);
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 3f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(.05f, .2f);
        main.startSize = new ParticleSystem.MinMaxCurve(.03f, .07f);
        main.startColor = new Color(.8f, 1f, .35f, .8f);
        main.maxParticles = 40;
        main.gravityModifier = -.02f;
        var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = .35f;
        var emission = ps.emission; emission.rateOverTime = 6f;
        ps.Play();
        return ps;
    }

    internal static void Burst(Vector3 at)
    {
        var ps = Make(null, at, "Spore Burst", true);
        var main = ps.main;
        main.loop = false;
        main.duration = .5f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 4f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 3.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(.6f, 1.4f);
        main.startColor = Spore;
        main.maxParticles = 120;
        main.gravityModifier = -.03f;
        var drag = ps.limitVelocityOverLifetime; drag.enabled = true; drag.drag = 2.2f; drag.multiplyDragByParticleSize = false;
        var grow = ps.sizeOverLifetime; grow.enabled = true; grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, .6f, 1f, 2.2f));
        var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Hemisphere; shape.radius = .4f;
        shape.rotation = new Vector3(-90f, 0f, 0f);
        var emission = ps.emission; emission.rateOverTime = 0f; emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 90) });
        ps.Play();
        Object.Destroy(ps.gameObject, 5f);
    }

    internal static ParticleSystem Cloud(Transform avatar, bool local)
    {
        var ps = Make(avatar, new Vector3(0f, 1.1f, 0f), "Spore Cloud", true);
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(.05f, .3f);
        main.startSize = new ParticleSystem.MinMaxCurve(local ? .35f : .7f, local ? .8f : 1.5f);
        main.startColor = Spore;
        main.maxParticles = 90;
        var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = local ? 1.4f : 1f;
        var emission = ps.emission; emission.rateOverTime = local ? 10f : 28f;
        ps.Play();
        return ps;
    }
}

/// <summary>The spore cloud that follows a spored player (everyone sees it), stopped and cleaned up when it ends.</summary>
internal sealed class SporeCloud : MonoBehaviour
{
    private ParticleSystem _ps;

    internal static SporeCloud Attach(PlayerAvatar avatar, bool local)
    {
        var ps = SporeFx.Cloud(avatar.transform, local);
        var cloud = ps.gameObject.AddComponent<SporeCloud>();
        cloud._ps = ps;
        try { PlantSound.Make("plant_spore_hiss", local ? .35f : .45f).Play(avatar.transform.position + Vector3.up); } catch { }
        return cloud;
    }

    internal void Stop()
    {
        if (_ps != null) _ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        Destroy(gameObject, 3f);
    }
}

/// <summary>
/// Full-screen layers on the local player's own screen (no text): the drifting spore haze while spored and the dark
/// red vignette while inside a flytrap. They sit under every other overlay canvas so HUD text stays on top.
/// </summary>
internal static class SporeScreen
{
    private static RawImage _haze, _haze2;
    private static float _shown;

    internal static void Set(float amount)
    {
        if (amount <= 0f && _haze == null) return;
        if (_haze == null) Build();
        _shown = Mathf.MoveTowards(_shown, amount, Time.deltaTime * 2.5f);
        bool on = _shown > .001f;
        _haze.enabled = _haze2.enabled = on;
        if (!on) return;
        float t = Time.time;
        float a = _shown * (.62f + .06f * Mathf.Sin(t * 1.7f));
        _haze.color = new Color(.75f, .88f, .35f, a);
        _haze2.color = new Color(.55f, .75f, .25f, a * .75f);
        _haze.uvRect = new Rect(t * .03f, t * .017f, 1.4f, 1.1f);
        _haze2.uvRect = new Rect(-t * .021f, t * .026f + .3f, 1f, .8f);
    }

    private static void Build()
    {
        var canvas = ScreenLayer.Canvas();
        var noise = ScreenLayer.Noise();
        _haze = ScreenLayer.Image(canvas, "Spore Haze", noise);
        _haze2 = ScreenLayer.Image(canvas, "Spore Haze 2", noise);
    }
}

internal static class FlytrapScreen
{
    private static RawImage _vignette;

    internal static void Set(bool on)
    {
        if (!on && _vignette == null) return;
        if (_vignette == null) _vignette = ScreenLayer.Image(ScreenLayer.Canvas(), "Flytrap Mouth", ScreenLayer.Vignette());
        _vignette.enabled = on;
        _vignette.color = new Color(.45f, .02f, .04f, .92f);
    }
}

internal static class ScreenLayer
{
    private static Canvas _canvas;
    private static Texture2D _noise, _vignette;

    internal static Canvas Canvas()
    {
        if (_canvas != null) return _canvas;
        var go = new GameObject("IHM Plant Screen");
        Object.DontDestroyOnLoad(go);
        _canvas = go.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = -100;
        return _canvas;
    }

    internal static RawImage Image(Canvas canvas, string name, Texture2D texture)
    {
        var go = new GameObject(name);
        go.transform.SetParent(canvas.transform, false);
        var rt = go.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
        var image = go.AddComponent<RawImage>();
        image.texture = texture;
        image.raycastTarget = false;
        image.enabled = false;
        return image;
    }

    /// <summary>Soft blotchy value noise (tiles), brighter clumps of spores on a thinner haze.</summary>
    internal static Texture2D Noise()
    {
        if (_noise != null) return _noise;
        const int size = 256, cells = 8;
        var grid = new float[cells, cells];
        var rng = new System.Random(4242);
        for (int x = 0; x < cells; x++) for (int y = 0; y < cells; y++) grid[x, y] = (float)rng.NextDouble();
        float Sample(float u, float v, int c)
        {
            float fx = u * c, fy = v * c; int x0 = (int)fx, y0 = (int)fy; float tx = fx - x0, ty = fy - y0;
            tx = tx * tx * (3 - 2 * tx); ty = ty * ty * (3 - 2 * ty);
            float G(int x, int y) => grid[(((x % c) + c) % c) * (cells / c), (((y % c) + c) % c) * (cells / c)];
            return Mathf.Lerp(Mathf.Lerp(G(x0, y0), G(x0 + 1, y0), tx), Mathf.Lerp(G(x0, y0 + 1), G(x0 + 1, y0 + 1), tx), ty);
        }
        _noise = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "IHM Spore Noise", wrapMode = TextureWrapMode.Repeat };
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size, v = y / (float)size;
                float n = .55f * Sample(u, v, 4) + .3f * Sample(u, v, 8) + .15f * Sample(u * 2f, v * 2f, 8);
                byte a = (byte)(Mathf.Clamp01(.35f + (n - .5f) * 1.6f) * 255f);
                px[y * size + x] = new Color32(255, 255, 255, a);
            }
        _noise.SetPixels32(px);
        _noise.Apply();
        return _noise;
    }

    /// <summary>Dark edges closing in, a little light left in the middle.</summary>
    internal static Texture2D Vignette()
    {
        if (_vignette != null) return _vignette;
        const int size = 128;
        _vignette = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "IHM Flytrap Vignette", wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x - size / 2f) / (size / 2f), dy = (y - size / 2f) / (size / 2f);
                float d = Mathf.Sqrt(dx * dx * .8f + dy * dy * 1.4f);
                float a = Mathf.Clamp01(Mathf.SmoothStep(.25f, 1.05f, d));
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        _vignette.SetPixels32(px);
        _vignette.Apply();
        return _vignette;
    }
}
