using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Gece gökyüzüne ek: hafifçe titreşen doğal yıldızlar ve belli aralıklarla belli noktalardan kayan yıldızlar.
/// NightAtmosphere kurar; gökyüzü objesinin çocuğudur, o yüzden hep kameranın etrafında kalır.
/// Kar fırtınasında söner, fırtına geçince geri gelir. Sadece görüntüdür.
/// </summary>
public class NightSkyFX : MonoBehaviour
{
    [Header("Yıldızlar")]
    public int stars = 320;

    [Header("Kayan yıldızlar")]
    [Tooltip("İki kayan yıldız arası (sn).")]
    public float shootEvery = 6f;

    /// <summary>
    /// Kayan yıldızların çıktığı noktalar (kameranın baktığı yöne göre): x = sağa açı, y = yükseklik açısı,
    /// z = gidiş yönü (+1 sağa, -1 sola). Sırayla kullanılır.
    /// </summary>
    public Vector3[] shootPoints =
    {
        new Vector3(-38f, 46f, 1f),
        new Vector3(32f, 52f, -1f),
        new Vector3(-12f, 60f, 1f),
        new Vector3(44f, 40f, -1f),
    };

    float radius;

    Mesh starMesh;
    Color[] starColors, starBase;
    float[] starPhase, starSpeed;

    class Shooter { public LineRenderer line; public Vector3 from, axis; public float age, life, arc; public bool active; }
    readonly List<Shooter> shooters = new List<Shooter>();
    Material shootMat;
    float nextShoot;
    int nextPoint;

    readonly List<Object> owned = new List<Object>();

    public void Init(float radius, float trackYaw)
    {
        this.radius = radius;
        BuildStars();
        shootMat = Additive(StreakTexture(), new Color(1.6f, 1.7f, 2f, 1f));
        nextShoot = Time.time + 3f;
    }

    void OnDestroy()
    {
        foreach (var o in owned) if (o) Destroy(o);
    }

    // ---------------- Yardımcılar ----------------

    static Vector3 Dir(float yawDeg, float elevDeg)
    {
        float y = yawDeg * Mathf.Deg2Rad, e = elevDeg * Mathf.Deg2Rad;
        return new Vector3(Mathf.Sin(y) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Cos(y) * Mathf.Cos(e));
    }

    /// <summary>Toplamalı (parlayan), derinlik yazmayan, en önce çizilen gökyüzü malzemesi.</summary>
    Material Additive(Texture2D tex, Color tint)
    {
        var m = FxMaterials.Create(true, tint);
        m.mainTexture = tex;
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);
        if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 2f);
        if (m.HasProperty("_ColorMode")) m.SetFloat("_ColorMode", 0f);
        m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)BlendMode.One);
        m.SetInt("_ZWrite", 0);
        m.EnableKeyword("_VERTEXCOLOR");
        m.renderQueue = 1000; // arazi her zaman önünde kalsın
        owned.Add(m);
        return m;
    }

    Texture2D StreakTexture()
    {
        const int w = 64, h = 16;
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "KayanYildiz" };
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float v = (y + 0.5f) / h * 2f - 1f;
                t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Exp(-v * v * 6f)));
            }
        t.Apply();
        owned.Add(t);
        return t;
    }

    // ---------------- Yıldızlar ----------------

    void BuildStars()
    {
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var c = new List<Color>(); var tris = new List<int>();
        var rng = new System.Random(77);
        float R() => (float)rng.NextDouble();
        int n = stars;
        starBase = new Color[n];
        starPhase = new float[n]; starSpeed = new float[n];
        for (int i = 0; i < n; i++)
        {
            float yaw = R() * 360f;
            float elev = Mathf.Lerp(10f, 85f, Mathf.Sqrt(R()));
            float size = Mathf.Lerp(0.07f, 0.2f, R() * R());
            Color col = Color.Lerp(new Color(0.82f, 0.88f, 1f), new Color(1f, 0.96f, 0.86f), R()) * Mathf.Lerp(0.6f, 1.3f, R());
            starBase[i] = col;
            starPhase[i] = R() * 100f;
            starSpeed[i] = Mathf.Lerp(0.8f, 2.5f, R());

            Vector3 d = Dir(yaw, elev);
            Vector3 center = d * radius;
            Vector3 a = Vector3.Cross(d, Vector3.up).normalized;
            Vector3 b = Vector3.Cross(d, a).normalized;
            int k = v.Count;
            v.Add(center - a * size - b * size); v.Add(center + a * size - b * size);
            v.Add(center + a * size + b * size); v.Add(center - a * size + b * size);
            uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(1, 0)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(0, 1));
            for (int q = 0; q < 4; q++) c.Add(col);
            tris.AddRange(new[] { k, k + 2, k + 1, k, k + 3, k + 2, k, k + 1, k + 2, k, k + 2, k + 3 });
        }
        starMesh = new Mesh { name = "TitresenYildizlar", indexFormat = IndexFormat.UInt32 };
        starMesh.MarkDynamic();
        starMesh.SetVertices(v); starMesh.SetUVs(0, uv); starMesh.SetColors(c); starMesh.SetTriangles(tris, 0);
        starMesh.bounds = new Bounds(Vector3.zero, Vector3.one * radius * 3f);
        owned.Add(starMesh);
        starColors = c.ToArray();

        var go = new GameObject("TitresenYildizlar");
        go.transform.SetParent(transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = starMesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = Additive(FxMaterials.SoftDot, new Color(1.5f, 1.5f, 1.6f, 1f));
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
    }

    void UpdateStars(float t, float vis)
    {
        if (!starMesh) return;
        for (int i = 0; i < starBase.Length; i++)
        {
            // Hafif titreşim (gerçek yıldız gibi), göz yormayan
            float s = 0.5f + 0.5f * Mathf.Sin(t * starSpeed[i] + starPhase[i]);
            float b = Mathf.Lerp(0.55f, 1f, s) * vis;
            Color col = starBase[i] * b;
            col.a = Mathf.Clamp01(b);
            int k = i * 4;
            starColors[k] = starColors[k + 1] = starColors[k + 2] = starColors[k + 3] = col;
        }
        starMesh.colors = starColors;
    }

    // ---------------- Kayan yıldızlar ----------------

    Shooter GetShooter()
    {
        foreach (var sh in shooters) if (!sh.active) return sh;
        var go = new GameObject("KayanYildiz");
        go.transform.SetParent(transform, false);
        var line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.positionCount = 12;
        line.sharedMaterial = shootMat;
        line.textureMode = LineTextureMode.Stretch;
        line.alignment = LineAlignment.View;
        line.numCapVertices = 2;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.widthCurve = new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.85f, 0.1f), new Keyframe(1f, 0.16f));
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(new Color(0.8f, 0.9f, 1f), 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.6f, 0.7f), new GradientAlphaKey(1f, 1f) });
        line.colorGradient = g;
        var s = new Shooter { line = line };
        shooters.Add(s);
        return s;
    }

    void Launch(Vector3 point)
    {
        var s = GetShooter();
        s.active = true;
        s.age = 0f;
        s.life = 0.9f;
        s.arc = 22f;

        float camYaw = 0f;
        var cam = Camera.main;
        if (cam)
        {
            Vector3 f = cam.transform.forward;
            if (new Vector2(f.x, f.z).sqrMagnitude > 0.01f) camYaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
        }
        s.from = Dir(camYaw + point.x, point.y);
        // Yana ve aşağı doğru süzülsün
        Vector3 side = Vector3.Cross(Vector3.up, s.from).normalized * point.z;
        Vector3 down = Vector3.Cross(s.from, side).normalized;
        if (Vector3.Dot(down, Vector3.up) > 0f) down = -down;
        Vector3 dir = (side + down * 0.55f).normalized;
        s.axis = Vector3.Cross(s.from, dir).normalized;
        s.line.enabled = true;
    }

    void UpdateShooters(float dt, float vis)
    {
        if (Time.time >= nextShoot && shootPoints.Length > 0)
        {
            nextShoot = Time.time + shootEvery;
            if (vis > 0.5f) Launch(shootPoints[nextPoint++ % shootPoints.Length]);
        }

        foreach (var s in shooters)
        {
            if (!s.active) continue;
            s.age += dt;
            float k = s.age / s.life;
            if (k >= 1f) { s.active = false; s.line.enabled = false; continue; }
            float headAng = s.arc * (1f - (1f - k) * (1f - k));
            float tailAng = Mathf.Max(0f, headAng - s.arc * 0.35f * Mathf.Clamp01(k * 3f));
            int n = s.line.positionCount;
            for (int i = 0; i < n; i++)
            {
                float a = Mathf.Lerp(tailAng, headAng, i / (float)(n - 1));
                s.line.SetPosition(i, Quaternion.AngleAxis(a, s.axis) * s.from * radius * 0.98f);
            }
            float fade = Mathf.Clamp01(k * 8f) * Mathf.Clamp01((1f - k) * 4f) * vis;
            s.line.widthMultiplier = Mathf.Lerp(0.3f, 1f, fade);
        }
    }

    void Update()
    {
        float vis = 1f - SnowStorm.Intensity;   // kar fırtınasında gökyüzü kapanır
        UpdateStars(Time.time, vis);
        UpdateShooters(Time.deltaTime, vis);
    }
}
