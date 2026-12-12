using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Büyümenin görsel ödülü (her makinede, sadece görüntü):
/// - Top büyüdükçe üstüne dal, kozalak, kırmızı yemiş, hediye paketi, şeker baston yapışır;
///   küçülünce son yapışanlar kopup uçar.
/// - Kademe atlayınca: altın halka yükselir, ışık sütunu, yukarı parıltı, yükselen nota, top "boing" diye şişer.
/// - Kademe düşünce: tersi — gri halka aşağı iner, kar parçaları düşer, alçalan nota, top ezilir.
/// Yazı yok; his tamamen efektle.
/// </summary>
[RequireComponent(typeof(SnowballController))]
public class GrowthFX : MonoBehaviour
{
    [Tooltip("İlk süs bu boyutta yapışır, sonra her 'aralık' metrede bir tane daha.")]
    public float firstAt = 1.05f;
    public float interval = 0.22f;
    public int maxItems = 10;

    SnowballController ball;
    readonly List<Transform> items = new List<Transform>();
    System.Random rng;
    float popT = 1f, popDir = 1f;
    Vector3 visualBaseScale = Vector3.one;
    bool haveBase;

    class Flying { public Transform t; public Vector3 vel, spin; public float age; }
    readonly List<Flying> flying = new List<Flying>();

    class Pillar { public Transform t; public Material mat; public float age; public bool up; public Color color; }
    readonly List<Pillar> pillars = new List<Pillar>();

    static Material bark, cone, berry, gold, ribbonRed, ribbonGreen, white, leaf;

    void Awake()
    {
        ball = GetComponent<SnowballController>();
        rng = new System.Random(GetInstanceID());
    }

    void Start()
    {
        ball.TierChanged += OnTierChanged;
        if (!bark) BuildMaterials();
    }

    void OnDestroy()
    {
        if (ball) ball.TierChanged -= OnTierChanged;
        foreach (var p in pillars) if (p.t) { Destroy(p.mat); Destroy(p.t.gameObject); }
        foreach (var f in flying) if (f.t) Destroy(f.t.gameObject);
    }

    // ---------------- Kademe efekti ----------------

    void OnTierChanged(SnowballTier from, SnowballTier to)
    {
        // Yarış başında sıfırlanma, ışınlanma gibi ani sıçramalarda efekt yok
        var race = RaceManager.Instance;
        if (race && race.IsSpawned && race.State == RaceState.GeriSayim) return;
        if (Mathf.Abs((int)to - (int)from) > 1) return;
        if (ball.Consumed) return;

        bool up = to > from;
        Vector3 p = transform.position;
        float r = Mathf.Max(0.3f, ball.Radius);
        bool mine = SnowballCamera.Main && SnowballCamera.Main.target == ball;
        if (up)
        {
            Color goldC = new Color(1f, 0.82f, 0.35f);
            SpawnPillar(goldC, true);
            SnowFX.Burst(p + Vector3.up * r, r * 1.4f, 40, goldC);
            StartCoroutine(Notes(new[] { 1f, 1.26f, 1.5f, 2f }, 0.07f, SoundBank.Sfx.Pickup, 0.55f));
            popT = 0f; popDir = 1f;
            if (mine && SnowballCamera.Main) { SnowballCamera.Main.FovKick(7f); SnowballCamera.Main.AddShake(0.12f); }
        }
        else
        {
            Color grayC = new Color(0.62f, 0.72f, 0.86f);
            SpawnPillar(grayC, false);
            SnowFX.Chunks(p, r, 16);
            StartCoroutine(Notes(new[] { 1.2f, 0.95f, 0.75f }, 0.09f, SoundBank.Sfx.Beep, 0.45f));
            SoundBank.Play(SoundBank.Sfx.Splat, p, 0.7f, 0.7f);
            popT = 0f; popDir = -1f;
            if (mine && SnowballCamera.Main) SnowballCamera.Main.AddShake(0.2f);
        }
    }

    IEnumerator Notes(float[] pitches, float gap, SoundBank.Sfx sfx, float volume)
    {
        foreach (float pt in pitches)
        {
            SoundBank.Play(sfx, transform.position, volume, pt);
            yield return new WaitForSeconds(gap);
        }
    }

    /// <summary>Dışarıdan zıplatma: up = şişip büyüme, değilse ezilme.</summary>
    public void Pop(bool up) { popT = 0f; popDir = up ? 1f : -1f; }

    void SpawnPillar(Color color, bool up)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(go.GetComponent<Collider>());
        go.name = up ? "YukselmeHalkasi" : "DusmeHalkasi";
        var mat = new Material(FxMaterials.Aura) { color = color };
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pillars.Add(new Pillar { t = go.transform, mat = mat, up = up, color = color });
    }

    // ---------------- Yapışan süsler ----------------

    int WantedItems()
    {
        if (ball.CurrentSize < firstAt) return 0;
        return Mathf.Min(maxItems, 1 + Mathf.FloorToInt((ball.CurrentSize - firstAt) / interval));
    }

    void AddItem()
    {
        var vis = ball.visual ? ball.visual : transform;
        int kind = rng.Next(6);
        var holder = new GameObject("Sus").transform;
        holder.SetParent(vis, false);
        // Topun yüzeyinde rastgele bir yön (görsel uzayında çap 1)
        Vector3 dir = new Vector3((float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f);
        if (dir.sqrMagnitude < 0.01f) dir = Vector3.up;
        dir.Normalize();
        holder.localPosition = dir * 0.47f;
        holder.localRotation = Quaternion.FromToRotation(Vector3.up, dir) * Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
        float s = Mathf.Lerp(0.9f, 1.2f, (float)rng.NextDouble());
        switch (kind)
        {
            case 0: // dal
                Part(holder, PrimitiveType.Cylinder, new Vector3(0f, 0.04f, 0f), new Vector3(0.025f, 0.13f, 0.025f) * s, bark, new Vector3(0f, 0f, 70f));
                Part(holder, PrimitiveType.Cylinder, new Vector3(0.05f, 0.06f, 0f), new Vector3(0.015f, 0.05f, 0.015f) * s, bark, new Vector3(0f, 0f, 20f));
                break;
            case 1: // kozalak
                Part(holder, PrimitiveType.Sphere, new Vector3(0f, 0.04f, 0f), new Vector3(0.07f, 0.1f, 0.07f) * s, cone, Vector3.zero);
                break;
            case 2: // kırmızı yemiş + yaprak
                Part(holder, PrimitiveType.Sphere, new Vector3(-0.02f, 0.025f, 0f), Vector3.one * 0.04f * s, berry, Vector3.zero);
                Part(holder, PrimitiveType.Sphere, new Vector3(0.025f, 0.025f, 0.01f), Vector3.one * 0.04f * s, berry, Vector3.zero);
                Part(holder, PrimitiveType.Sphere, new Vector3(0f, 0.03f, -0.04f), new Vector3(0.07f, 0.015f, 0.04f) * s, leaf, Vector3.zero);
                break;
            case 3: // hediye paketi
            {
                var m = rng.Next(2) == 0 ? ribbonRed : ribbonGreen;
                Part(holder, PrimitiveType.Cube, new Vector3(0f, 0.04f, 0f), Vector3.one * 0.085f * s, m, Vector3.zero);
                Part(holder, PrimitiveType.Cube, new Vector3(0f, 0.04f, 0f), new Vector3(0.09f, 0.088f, 0.02f) * s, gold, Vector3.zero);
                Part(holder, PrimitiveType.Cube, new Vector3(0f, 0.04f, 0f), new Vector3(0.02f, 0.088f, 0.09f) * s, gold, Vector3.zero);
                break;
            }
            case 4: // şeker baston
                Part(holder, PrimitiveType.Cylinder, new Vector3(0f, 0.06f, 0f), new Vector3(0.022f, 0.06f, 0.022f) * s, white, Vector3.zero);
                Part(holder, PrimitiveType.Cylinder, new Vector3(0f, 0.05f, 0f), new Vector3(0.024f, 0.012f, 0.024f) * s, berry, Vector3.zero);
                Part(holder, PrimitiveType.Cylinder, new Vector3(0f, 0.09f, 0f), new Vector3(0.024f, 0.012f, 0.024f) * s, berry, Vector3.zero);
                Part(holder, PrimitiveType.Cylinder, new Vector3(0.025f, 0.125f, 0f), new Vector3(0.022f, 0.025f, 0.022f) * s, berry, new Vector3(0f, 0f, 80f));
                break;
            default: // çam dalı (yaprak demeti)
                Part(holder, PrimitiveType.Sphere, new Vector3(0f, 0.03f, 0f), new Vector3(0.12f, 0.03f, 0.05f) * s, leaf, new Vector3(0f, 30f, 0f));
                Part(holder, PrimitiveType.Sphere, new Vector3(0.02f, 0.035f, 0.02f), new Vector3(0.1f, 0.03f, 0.04f) * s, leaf, new Vector3(0f, -40f, 0f));
                break;
        }
        holder.localScale = Vector3.zero; // büyüyerek belirsin
        items.Add(holder);
    }

    void Part(Transform parent, PrimitiveType type, Vector3 pos, Vector3 scale, Material m, Vector3 euler)
    {
        var go = GameObject.CreatePrimitive(type);
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(euler);
        go.transform.localScale = scale;
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    void DropItem()
    {
        var t = items[items.Count - 1];
        items.RemoveAt(items.Count - 1);
        if (!t) return;
        Vector3 worldScale = t.lossyScale;
        t.SetParent(null, true);
        t.localScale = worldScale;
        Vector3 outDir = (t.position - transform.position).normalized;
        flying.Add(new Flying
        {
            t = t,
            vel = outDir * Random.Range(3f, 6f) + Vector3.up * Random.Range(3f, 6f),
            spin = Random.insideUnitSphere * 500f
        });
    }

    static void BuildMaterials()
    {
        bark = Mat(new Color(0.38f, 0.24f, 0.14f), 0.1f);
        cone = Mat(new Color(0.5f, 0.32f, 0.17f), 0.15f);
        berry = Mat(new Color(0.85f, 0.12f, 0.15f), 0.6f);
        gold = Mat(new Color(1f, 0.78f, 0.3f), 0.7f, new Color(0.25f, 0.18f, 0.03f));
        ribbonRed = Mat(new Color(0.85f, 0.2f, 0.22f), 0.4f);
        ribbonGreen = Mat(new Color(0.2f, 0.55f, 0.35f), 0.4f);
        white = Mat(new Color(0.97f, 0.97f, 0.97f), 0.5f);
        leaf = Mat(new Color(0.16f, 0.42f, 0.27f), 0.2f);
    }

    static Material Mat(Color c, float smooth, Color? emission = null)
    {
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        if (!sh) sh = Shader.Find("Standard");
        var m = new Material(sh) { color = c };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (emission.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value); }
        return m;
    }

    // ---------------- Kare kare ----------------

    void LateUpdate()
    {
        float dt = Time.deltaTime;

        // Süs sayısı boyuta uysun (yarış başında sıfırlanınca hepsi uçar)
        if (!ball.Consumed)
        {
            int want = WantedItems();
            if (items.Count < want) AddItem();
            else if (items.Count > want) DropItem();
        }
        else while (items.Count > 0) DropItem();
        foreach (var t in items)
            if (t && t.localScale.x < 0.999f)
                t.localScale = Vector3.one * Mathf.MoveTowards(t.localScale.x, 1f, dt * 4f);

        // Kopan süsler uçup kaybolur
        for (int i = flying.Count - 1; i >= 0; i--)
        {
            var f = flying[i];
            f.age += dt;
            if (!f.t || f.age > 1.4f) { if (f.t) Destroy(f.t.gameObject); flying.RemoveAt(i); continue; }
            f.vel += Physics.gravity * dt;
            f.t.position += f.vel * dt;
            f.t.rotation = Quaternion.Euler(f.spin * dt) * f.t.rotation;
            if (f.age > 1f) f.t.localScale *= 0.85f;
        }

        // Halka/ışık sütunu: yükselirken yukarı, düşerken aşağı
        float r = Mathf.Max(0.3f, ball.Radius);
        for (int i = pillars.Count - 1; i >= 0; i--)
        {
            var p = pillars[i];
            p.age += dt;
            float k = p.age / 0.7f;
            if (!p.t || k >= 1f) { if (p.t) Destroy(p.t.gameObject); Destroy(p.mat); pillars.RemoveAt(i); continue; }
            float ease = 1f - (1f - k) * (1f - k);
            float y = p.up ? Mathf.Lerp(-r, r * 2.2f, ease) : Mathf.Lerp(r * 1.6f, -r, ease);
            float width = r * 2f * Mathf.Lerp(1.5f, p.up ? 1.05f : 2.2f, ease);
            float height = p.up ? Mathf.Lerp(0.05f, r * 1.6f, Mathf.Sin(k * Mathf.PI)) : 0.03f;
            p.t.position = transform.position + Vector3.up * y;
            p.t.localScale = new Vector3(width, Mathf.Max(0.02f, height), width);
            var c = p.color;
            c.a = 0.7f * (1f - k);
            p.mat.color = c;
        }

        // Görselde "boing" (yükselme: şişip oturur) ya da "ezilme" (düşme)
        var vis = ball.visual;
        if (vis)
        {
            if (!haveBase) { visualBaseScale = vis.localScale; haveBase = true; }
            if (popT < 1f)
            {
                popT = Mathf.Min(1f, popT + dt / 0.45f);
                float wave = Mathf.Sin(popT * Mathf.PI * 2.5f) * (1f - popT);
                float a = 0.22f * wave * popDir;
                vis.localScale = new Vector3(visualBaseScale.x * (1f - a * 0.5f), visualBaseScale.y * (1f + a), visualBaseScale.z * (1f - a * 0.5f));
                if (popT >= 1f) vis.localScale = visualBaseScale;
            }
        }
    }
}
