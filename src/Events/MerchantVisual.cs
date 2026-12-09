using TMPro;
using UnityEngine;

namespace IncreaseHardMod.Events;

/// <summary>Local merchant prop: a hooded trader with glowing eyes, a huge pack, a lantern on a staff and a rug in
/// front of him where the team lays the wanted valuables. Built from primitives; destroyed with the level scene.</summary>
internal sealed class MerchantVisual : MonoBehaviour
{
    private Transform _body, _label;
    private Light _lantern;
    private TextMeshPro _text;
    private float _thanksAt = -10f, _leftAt = -10f, _flareUntil = -10f;
    private bool _gone;

    internal static MerchantVisual Create(Vector3 floor, float yaw, bool gone)
    {
        var root = new GameObject("IHM Wandering Merchant");
        root.transform.SetPositionAndRotation(floor, Quaternion.Euler(0f, yaw, 0f));
        var v = root.AddComponent<MerchantVisual>();
        v.Build();
        if (gone) { v._gone = true; root.SetActive(false); }
        else v.Sound("courier_poof", .7f);
        return v;
    }

    internal void Flare(float seconds) => _flareUntil = Mathf.Max(_flareUntil, Time.time + Mathf.Max(.5f, seconds));

    private void Build()
    {
        var robe = EventProps.Mat(new Color(.28f, .16f, .32f), 0f, .15f, 0f);
        var hood = EventProps.Mat(new Color(.18f, .1f, .2f), 0f, .1f, 0f);
        var leather = EventProps.Mat(new Color(.42f, .27f, .14f), 0f, .25f, 0f);
        var cloth = EventProps.Mat(new Color(.6f, .48f, .3f), 0f, .1f, 0f);
        var wood = EventProps.Mat(new Color(.35f, .22f, .12f), 0f, .2f, 0f);
        var brass = EventProps.Mat(new Color(.85f, .65f, .25f), .2f, .7f, .9f);
        var eyes = EventProps.Mat(new Color(1f, .85f, .3f), 3f);
        var flame = EventProps.Mat(new Color(1f, .7f, .3f), 3f);
        var rugRed = EventProps.Mat(new Color(.55f, .1f, .12f), 0f, .05f, 0f);
        var rugGold = EventProps.Mat(new Color(.9f, .7f, .25f), .25f, .1f, 0f);

        // The rug in front: flat, no collider, so valuables and carts can be brought right onto it.
        var r = WanderingMerchant.RugSize;
        var rug = new GameObject("Rug").transform;
        rug.SetParent(transform, false);
        rug.localPosition = new Vector3(0f, .01f, .4f);
        EventProps.Part(rug, PrimitiveType.Cube, "Cloth", Vector3.zero, new Vector3(r.x, .02f, r.z), rugRed, false);
        EventProps.Part(rug, PrimitiveType.Cube, "TrimN", new Vector3(0f, .012f, r.z * .42f), new Vector3(r.x * .9f, .01f, .05f), rugGold, false);
        EventProps.Part(rug, PrimitiveType.Cube, "TrimS", new Vector3(0f, .012f, -r.z * .42f), new Vector3(r.x * .9f, .01f, .05f), rugGold, false);
        EventProps.Part(rug, PrimitiveType.Cube, "Diamond", new Vector3(0f, .012f, 0f), new Vector3(.32f, .01f, .32f), rugGold, false, new Vector3(0f, 45f, 0f));

        // The merchant himself, behind the rug, facing it.
        _body = new GameObject("Body").transform;
        _body.SetParent(transform, false);
        _body.localPosition = new Vector3(0f, 0f, -.5f);
        EventProps.Part(_body, PrimitiveType.Cylinder, "Robe", new Vector3(0f, .6f, 0f), new Vector3(.62f, .6f, .58f), robe, true);
        EventProps.Part(_body, PrimitiveType.Capsule, "Torso", new Vector3(0f, 1.25f, 0f), new Vector3(.52f, .4f, .46f), robe, false);
        EventProps.Part(_body, PrimitiveType.Cube, "Belt", new Vector3(0f, 1.02f, 0f), new Vector3(.56f, .07f, .5f), leather, false);
        EventProps.Part(_body, PrimitiveType.Sphere, "Purse", new Vector3(.2f, .95f, .22f), new Vector3(.14f, .16f, .1f), leather, false);
        EventProps.Part(_body, PrimitiveType.Sphere, "Hood", new Vector3(0f, 1.66f, -.03f), new Vector3(.44f, .48f, .46f), hood, false);
        EventProps.Part(_body, PrimitiveType.Sphere, "Face", new Vector3(0f, 1.63f, .1f), new Vector3(.26f, .28f, .24f), EventProps.Mat(new Color(.05f, .04f, .05f)), false);
        EventProps.Part(_body, PrimitiveType.Sphere, "EyeL", new Vector3(-.055f, 1.66f, .21f), Vector3.one * .045f, eyes, false);
        EventProps.Part(_body, PrimitiveType.Sphere, "EyeR", new Vector3(.055f, 1.66f, .21f), Vector3.one * .045f, eyes, false);
        // Arms folded over the belly, sleeves wide.
        EventProps.Part(_body, PrimitiveType.Capsule, "Sleeves", new Vector3(0f, 1.15f, .2f), new Vector3(.18f, .3f, .18f), robe, false, new Vector3(0f, 0f, 90f));

        // The pack: a tall crate on his back with a bedroll, a pot and dangling trinkets.
        EventProps.Part(_body, PrimitiveType.Cube, "Pack", new Vector3(0f, 1.15f, -.42f), new Vector3(.66f, 1f, .42f), leather, true);
        EventProps.Part(_body, PrimitiveType.Cube, "Strap", new Vector3(0f, 1.15f, -.2f), new Vector3(.68f, .08f, .05f), wood, false);
        EventProps.Part(_body, PrimitiveType.Cylinder, "Bedroll", new Vector3(0f, 1.75f, -.42f), new Vector3(.24f, .38f, .24f), cloth, false, new Vector3(0f, 0f, 90f));
        EventProps.Part(_body, PrimitiveType.Cylinder, "Pot", new Vector3(.38f, .95f, -.42f), new Vector3(.2f, .1f, .2f), brass, false, new Vector3(0f, 0f, 90f));
        EventProps.Part(_body, PrimitiveType.Sphere, "Charm", new Vector3(-.36f, .85f, -.35f), Vector3.one * .1f, brass, false);

        // Staff with a lantern.
        EventProps.Part(_body, PrimitiveType.Cylinder, "Staff", new Vector3(.5f, 1f, .1f), new Vector3(.05f, 1f, .05f), wood, true);
        EventProps.Part(_body, PrimitiveType.Cube, "Lantern", new Vector3(.5f, 2.02f, .1f), new Vector3(.14f, .18f, .14f), brass, false);
        EventProps.Part(_body, PrimitiveType.Sphere, "Flame", new Vector3(.5f, 2.02f, .1f), Vector3.one * .1f, flame, false);
        _lantern = EventProps.Lamp(_body, new Vector3(.5f, 2.02f, .2f), new Color(1f, .75f, .35f), 6f, 1.3f);

        _text = EventProps.Label(transform, new Vector3(0f, 2.45f, -.5f), "", 3.2f, new Color(1f, .85f, .45f));
        _label = _text.transform;
        EventProps.Obstacle(_body.gameObject, new Vector3(.8f, 2f, 1.1f));
    }

    internal void Thanks()
    {
        _thanksAt = Time.time;
        Sound("valuable_spell", .7f);
    }

    internal void Leave()
    {
        if (_gone) return;
        _gone = true;
        _leftAt = Time.time;
        Sound("courier_poof", .8f);
    }

    private void Sound(string key, float volume)
    {
        try { Visuals.ItemAudio.Cue(key, volume).Play(transform.position + Vector3.up); }
        catch (System.Exception e) { Plugin.Log.LogWarning("[Merchant] Sound failed: " + e.Message); }
    }

    private void Update()
    {
        if (_body == null) return;
        float now = Time.time;
        if (_gone)
        {
            float k = Mathf.Clamp01((now - _leftAt) / 1.2f);
            transform.localScale = Vector3.one * (1f - k);
            if (k >= 1f) gameObject.SetActive(false);
            return;
        }
        // Idle sway, and a deep bow after a trade.
        float bow = now - _thanksAt < 1.4f ? Mathf.Sin(Mathf.Clamp01((now - _thanksAt) / 1.4f) * Mathf.PI) * 28f : 0f;
        _body.localRotation = Quaternion.Euler(bow, Mathf.Sin(now * .7f) * 4f, Mathf.Sin(now * 1.1f) * 1.5f);
        bool flaring = now < _flareUntil;
        _lantern.intensity = (flaring ? 2.4f + Patches.Effects.PingTargets.FlarePulse(_flareUntil) : 1.2f) + Mathf.PerlinNoise(now * 3f, 0f) * .4f;
        _text.text = Localization.GameLanguage.Russian ? "ТОРГОВЕЦ" : "MERCHANT";
        EventProps.Face(_label);
    }
}

/// <summary>Local gold shimmer on a valuable the merchant wants, so the team can find it. Removed once traded.</summary>
internal sealed class MerchantMark : MonoBehaviour
{
    private Light _light;

    internal static MerchantMark Attach(ValuableObject valuable)
    {
        var mark = valuable.gameObject.AddComponent<MerchantMark>();
        var go = new GameObject("IHM Merchant Mark");
        go.transform.SetParent(valuable.transform, false);
        go.transform.localPosition = Vector3.up * .35f;
        mark._light = go.AddComponent<Light>();
        mark._light.type = LightType.Point;
        mark._light.color = new Color(1f, .8f, .3f);
        mark._light.range = 2.4f;
        mark._light.shadows = LightShadows.None;
        return mark;
    }

    private void Update()
    {
        if (_light != null) _light.intensity = .7f + .5f * Mathf.Abs(Mathf.Sin(Time.time * 2.2f));
    }

    private void OnDestroy()
    {
        if (_light != null) Destroy(_light.gameObject);
    }
}
