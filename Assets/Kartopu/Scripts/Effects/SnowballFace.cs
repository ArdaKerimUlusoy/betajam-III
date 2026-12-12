using UnityEngine;

/// <summary>
/// Kartopunun yüzü: kömür gözler, havuç burun, kömür taneciklerinden ağız.
/// Yüz her zaman bu makinenin kamerasına döner (top yuvarlansa da görünür), sadece görüntüdür.
/// İfadeler: arada göz kırpar; çarpınca/yavaşlayınca gözlerini kısıp surat asar; büyüyünce ya da buff
/// kullanınca kocaman gülümser; küçülünce üzülür.
/// </summary>
[RequireComponent(typeof(SnowballController))]
public class SnowballFace : MonoBehaviour
{
    SnowballController ball;
    SnowballBuffs buffs;
    Transform face;
    Transform eyeL, eyeR, nose;
    Transform[] mouth;
    float yaw;
    float nextBlink, blinkUntil;
    float happyUntil, sadUntil, hurtUntil;
    SnowballTier lastTier;

    static Material coal, carrot;
    static Mesh coneMesh;

    const float Surface = 0.5f;          // top yarıçapı (kök ölçeğinde çap 1)
    const int MouthDots = 5;

    void Awake()
    {
        ball = GetComponent<SnowballController>();
        buffs = GetComponent<SnowballBuffs>();
    }

    void Start()
    {
        Build();
        lastTier = ball.Tier;
        ball.TierChanged += OnTierChanged;
        if (buffs) buffs.Used += OnBuffUsed;
        nextBlink = Time.time + Random.Range(1.5f, 4f);
    }

    void OnDestroy()
    {
        if (ball) ball.TierChanged -= OnTierChanged;
        if (buffs) buffs.Used -= OnBuffUsed;
    }

    void OnTierChanged(SnowballTier from, SnowballTier to)
    {
        if (to > from) happyUntil = Time.time + 1.6f;
        else sadUntil = Time.time + 1.6f;
    }

    void OnBuffUsed(BuffType t) => happyUntil = Time.time + 1.2f;

    /// <summary>Dışarıdan ifade: mood &gt; 0 mutlu, &lt; 0 acı çeken (yutulmak gibi).</summary>
    public void Express(int mood, float seconds)
    {
        float now = Time.time;
        if (mood > 0) { happyUntil = now + seconds; hurtUntil = sadUntil = 0f; }
        else { hurtUntil = now + seconds; happyUntil = 0f; }
    }

    // ---------------- Kurulum ----------------

    void Build()
    {
        if (!coal) coal = MakeMat(new Color(0.07f, 0.07f, 0.09f), 0.55f);
        if (!carrot)
        {
            carrot = MakeMat(new Color(1f, 0.5f, 0.12f), 0.3f);
            carrot.EnableKeyword("_EMISSION");
            carrot.SetColor("_EmissionColor", new Color(0.35f, 0.12f, 0.02f)); // gece de turuncu kalsın
        }

        face = new GameObject("Yuz").transform;
        face.SetParent(transform, false);

        eyeL = Dot("GozSol", OnSurface(-17f, 14f), 0.095f);
        eyeR = Dot("GozSag", OnSurface(17f, 14f), 0.095f);
        eyeL.localScale = new Vector3(0.095f, 0.115f, 0.06f);
        eyeR.localScale = new Vector3(0.095f, 0.115f, 0.06f);

        var n = new GameObject("Havuc");
        n.transform.SetParent(face, false);
        n.AddComponent<MeshFilter>().sharedMesh = Cone();
        n.AddComponent<MeshRenderer>().sharedMaterial = carrot;
        nose = n.transform;
        nose.localPosition = OnSurface(0f, 0f) * 0.96f;
        nose.localRotation = Quaternion.LookRotation(Vector3.forward) * Quaternion.Euler(90f, 0f, 0f);
        nose.localScale = new Vector3(0.09f, 0.26f, 0.09f);

        mouth = new Transform[MouthDots];
        for (int i = 0; i < MouthDots; i++) mouth[i] = Dot("Agiz" + i, Vector3.zero, 0.05f);
        SetMouth(0.4f);
    }

    static Material MakeMat(Color c, float smooth)
    {
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        if (!sh) sh = Shader.Find("Standard");
        var m = new Material(sh) { color = c };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        return m;
    }

    Transform Dot(string name, Vector3 pos, float size)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(go.GetComponent<Collider>());
        go.name = name;
        go.transform.SetParent(face, false);
        go.transform.localPosition = pos;
        go.transform.localScale = Vector3.one * size;
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = coal;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go.transform;
    }

    /// <summary>Yüzün önündeki küre yüzeyinde bir nokta (yatay/dikey açı, derece).</summary>
    static Vector3 OnSurface(float azimuth, float elevation)
    {
        float a = azimuth * Mathf.Deg2Rad, e = elevation * Mathf.Deg2Rad;
        return new Vector3(Mathf.Sin(a) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Cos(a) * Mathf.Cos(e)) * (Surface + 0.015f);
    }

    /// <summary>Ağız: +1 kocaman gülümseme, 0 düz, -1 surat asık.</summary>
    void SetMouth(float smile)
    {
        for (int i = 0; i < MouthDots; i++)
        {
            float t = i / (MouthDots - 1f) * 2f - 1f;           // -1..1
            float az = t * 20f * Mathf.Lerp(0.8f, 1.1f, Mathf.Abs(smile));
            float el = -15f + (t * t - 0.5f) * 10f * smile;       // uçlar yukarı = gülümseme
            mouth[i].localPosition = OnSurface(az, el);
        }
    }

    static Mesh Cone()
    {
        if (coneMesh) return coneMesh;
        const int n = 14;
        var v = new Vector3[n + 2];
        var tris = new int[n * 6];
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            v[i] = new Vector3(Mathf.Cos(a) * 0.5f, 0f, Mathf.Sin(a) * 0.5f);
        }
        v[n] = new Vector3(0f, 1f, 0f);
        v[n + 1] = Vector3.zero;
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            tris[i * 6] = i; tris[i * 6 + 1] = n; tris[i * 6 + 2] = j;
            tris[i * 6 + 3] = j; tris[i * 6 + 4] = n + 1; tris[i * 6 + 5] = i;
        }
        coneMesh = new Mesh { name = "Havuc", vertices = v, triangles = tris };
        coneMesh.RecalculateNormals();
        return coneMesh;
    }

    // ---------------- Kare kare ----------------

    void LateUpdate()
    {
        if (!face) return;
        float now = Time.time;
        float dt = Time.deltaTime;

        // Kameraya dön (yatayda), hafif yukarı bak
        var cam = Camera.main;
        float targetYaw = yaw;
        if (cam)
        {
            Vector3 to = cam.transform.position - transform.position;
            to.y = 0f;
            if (to.sqrMagnitude > 0.01f) targetYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
        }
        yaw = Mathf.LerpAngle(yaw, targetYaw, 1f - Mathf.Exp(-8f * dt));
        face.rotation = Quaternion.Euler(-8f, yaw, 0f);

        // İfade
        if (ball.IsSlowed) hurtUntil = now + 0.5f;
        bool hurt = now < hurtUntil;
        bool sad = now < sadUntil;
        bool happy = now < happyUntil;

        float smile = hurt || sad ? -1f : happy ? 1f : 0.45f;
        SetMouth(Mathf.MoveTowards(currentSmile, smile, dt * 6f));
        currentSmile = Mathf.MoveTowards(currentSmile, smile, dt * 6f);

        // Göz kırpma / kısma
        if (now > nextBlink) { blinkUntil = now + 0.12f; nextBlink = now + Random.Range(2.5f, 5f); }
        float eyeOpen = now < blinkUntil ? 0.12f : hurt ? 0.3f : happy ? 0.55f : 1f; // mutluyken gözler kısılır (^^)
        float eyeH = Mathf.Lerp(eyeL.localScale.y, 0.115f * eyeOpen, 1f - Mathf.Exp(-25f * dt));
        float eyeW = happy ? 0.11f : 0.095f;
        eyeL.localScale = new Vector3(eyeW, eyeH, 0.06f);
        eyeR.localScale = new Vector3(eyeW, eyeH, 0.06f);

        // Hızlıyken burun biraz titrer, yavaşlayınca durur (canlılık)
        float wob = Mathf.Clamp01(ball.Speed / 25f) * 4f;
        nose.localRotation = Quaternion.Euler(90f + Mathf.Sin(now * 21f) * wob, Mathf.Cos(now * 17f) * wob, 0f);
    }

    float currentSmile = 0.45f;

    /// <summary>Yüzün baktığı yatay açı (aksesuar da buna döner).</summary>
    public float Yaw => yaw;
}
