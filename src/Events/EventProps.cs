using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.AI;

namespace IncreaseHardMod.Events;

/// <summary>Shared building blocks for the level-event props (safe, levers, merchant): primitive parts, materials,
/// the game's own TMP font for world labels, placement on level points and the level key.</summary>
internal static class EventProps
{
    internal static string LevelKey() => RunManager.instance != null && RunManager.instance.levelCurrent != null
        ? RunManager.instance.levelsCompleted + ":" + RunManager.instance.levelCurrent.name : "";

    internal static Material Mat(Color color, float emission = 0f, float gloss = .35f, float metal = .4f)
    {
        var m = new Material(Shader.Find("Standard")) { name = "IHM Event Prop", color = color };
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", gloss);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
        if (emission > 0f)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", color * emission);
        }
        return m;
    }

    internal static void Glow(Material m, Color color, float emission)
    {
        m.color = color;
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", color * emission);
    }

    internal static Transform Part(Transform parent, PrimitiveType shape, string name, Vector3 pos, Vector3 size, Material mat,
        bool solid, Vector3 euler = default)
    {
        var go = GameObject.CreatePrimitive(shape);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(euler);
        go.transform.localScale = size;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        if (!solid) Object.Destroy(go.GetComponent<Collider>());
        return go.transform;
    }

    internal static void Obstacle(GameObject go, Vector3 size)
    {
        var obstacle = go.AddComponent<NavMeshObstacle>();
        obstacle.shape = NavMeshObstacleShape.Box;
        obstacle.center = new Vector3(0f, size.y * .5f, 0f);
        obstacle.size = size;
        obstacle.carving = true;
        obstacle.carveOnlyStationary = true;
    }

    internal static Light Lamp(Transform parent, Vector3 pos, Color color, float range, float intensity)
    {
        var go = new GameObject("Light");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        var light = go.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = color;
        light.range = range;
        light.intensity = intensity;
        light.shadows = LightShadows.None;
        return light;
    }

    /// <summary>A world label in the HUD's own font (Teko), built on a RectTransform (see MysteryBoxVisual).</summary>
    internal static TextMeshPro Label(Transform parent, Vector3 pos, string text, float size, Color color)
    {
        var go = new GameObject("Label", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        var tmp = go.AddComponent<TextMeshPro>();
        var font = Patches.Effects.MysteryBoxVisual.NativeFont();
        if (font != null) tmp.font = font;
        tmp.text = text;
        tmp.fontSize = size;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = color;
        tmp.rectTransform.sizeDelta = new Vector2(2f, 1f);
        return tmp;
    }

    /// <summary>Turn a world label to face the camera (yaw only).</summary>
    internal static void Face(Transform label)
    {
        var cam = Camera.main;
        if (label == null || cam == null) return;
        var to = label.position - cam.transform.position;
        to.y = 0f;
        if (to.sqrMagnitude > .01f) label.rotation = Quaternion.LookRotation(to);
    }

    internal struct Spot
    {
        public Vector3 Floor;
        public float Yaw;
        public RoomVolume Room;
    }

    /// <summary>Floor spots on level points outside the truck, start and extraction rooms, with room for a prop of
    /// <paramref name="size"/>, at least 6 m from every position in <paramref name="avoid"/>.</summary>
    internal static List<Spot> Spots(Vector3 size, IEnumerable<Vector3> avoid)
    {
        var spots = new List<Spot>();
        var points = SemiFunc.LevelPointsGetAll();
        if (points == null) return spots;
        var keepClear = new List<Vector3>(avoid);
        foreach (var p in points)
        {
            if (p == null || p.Truck || p.inStartRoom || (p.Room != null && (p.Room.Truck || p.Room.Extraction))) continue;
            if (!Patches.Effects.MysteryBoxEffect.TryFloor(p.transform.position, size, out var floor, out float yaw)) continue;
            bool clear = true;
            foreach (var a in keepClear) if ((a - floor).sqrMagnitude < 36f) { clear = false; break; }
            if (clear) spots.Add(new Spot { Floor = floor, Yaw = yaw, Room = p.Room });
        }
        return spots;
    }

    /// <summary>Where the truck stands (the first truck or start-room level point), if the level has one.</summary>
    internal static Vector3? Truck()
    {
        var points = SemiFunc.LevelPointsGetAll();
        if (points == null) return null;
        foreach (var p in points)
            if (p != null && (p.Truck || p.inStartRoom)) return p.transform.position;
        return null;
    }

    /// <summary>Everything other props already stand on, so a new prop keeps clear of them.</summary>
    internal static List<Vector3> Occupied()
    {
        var list = new List<Vector3>(Patches.Effects.MysteryBoxEffect.Positions());
        list.AddRange(Patches.Effects.SkillBoxEffect.Positions());
        list.AddRange(Challenges.ChallengeManager.Positions());
        list.AddRange(TwinLeverSafe.Positions());
        list.AddRange(WanderingMerchant.Positions());
        list.AddRange(Plants.LevelPlants.Positions());
        list.AddRange(WinterEvent.Positions());
        return list;
    }

    internal static string InteractKey()
    {
        try { return SemiFunc.InputDisplayReplaceTags("[interact]", "", ""); }
        catch { return "E"; }
    }

    internal static bool Near(PlayerAvatar p, Vector3 at, float radius)
    {
        if (p == null || p.isDisabled) return false;
        var d = p.transform.position - at;
        return Mathf.Abs(d.y) < 1.8f && d.x * d.x + d.z * d.z <= radius * radius;
    }

    /// <summary>Living players in the run.</summary>
    internal static int Living()
    {
        int n = 0;
        var players = SemiFunc.PlayerGetList();
        if (players != null) foreach (var p in players) if (p != null && !p.isDisabled) n++;
        return n;
    }

    /// <summary>The game's focus text (native font, glow and placement) for a big moment.</summary>
    internal static void Focus(string text, Color color) => SemiFunc.UIFocusText(text, color, Color.white, 3f);
}
