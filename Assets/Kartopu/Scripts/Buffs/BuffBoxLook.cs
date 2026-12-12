using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Buff kutusunun görünümü: parlayan altın sarısı gizem kutusu. Turuncu çerçeve ve köşe perçinleri, dört yanda ve
/// üstte piksel tarzı ışıldayan "?" işareti, etrafında nabız gibi atan ışık halesi, yükselen altın kıvılcımlar ve
/// yere vuran sarı ışık. BuffBox açılışta kurar (prefab'daki eski küpün yerine). Sadece görüntü.
/// </summary>
public static class BuffBoxLook
{
    const float S = 1.5f;   // kutunun kenarı (m)

    static readonly string[] Glyph =
    {
        ".###.",
        "#...#",
        "....#",
        "...#.",
        "..#..",
        ".....",
        "..#..",
    };

    static Mesh bodyMesh, frameMesh, glyphMesh, shadowMesh;
    static Material bodyMat, frameMat, glyphMat, shadowMat, haloMat;

    public static readonly Color Gold = new Color(1f, 0.76f, 0.12f);

    /// <summary>parent altında, local konumda yeni görseli kurar ve döndürür (BuffBox bunu döndürüp sallar).</summary>
    public static Transform Build(Transform parent, Vector3 localPos)
    {
        EnsureAssets();
        var root = new GameObject("GizemKutusu").transform;
        root.SetParent(parent, false);
        root.localPosition = localPos;

        Piece(root, "Govde", bodyMesh, bodyMat);
        Piece(root, "Cerceve", frameMesh, frameMat);
        Piece(root, "SoruGolge", shadowMesh, shadowMat);
        Piece(root, "Soru", glyphMesh, glyphMat);

        // Hale: hep kameraya bakan yumuşak parıltı
        var halo = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Object.Destroy(halo.GetComponent<Collider>());
        halo.name = "Hale";
        halo.transform.SetParent(root, false);
        halo.transform.localScale = Vector3.one * 3.6f;
        var hr = halo.GetComponent<Renderer>();
        hr.sharedMaterial = haloMat;
        hr.shadowCastingMode = ShadowCastingMode.Off;
        hr.receiveShadows = false;

        // Altın kıvılcımlar
        var sparkGo = new GameObject("Kivilcim");
        sparkGo.transform.SetParent(root, false);
        var ps = sparkGo.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.6f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.16f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.3f), new Color(1f, 1f, 0.8f));
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 60;
        var em = ps.emission;
        em.rateOverTime = 10f;
        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Sphere;
        sh.radius = S * 0.65f;
        var vel = ps.velocityOverLifetime;
        // Not: x/y/z eğrileri aynı modda olmalı (hepsi iki sabit arası) ve modül eğriler kurulduktan sonra açılmalı,
        // yoksa Unity "Particle Velocity curves must all be in the same mode" hatası verir.
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(0f, 0f);
        vel.y = new ParticleSystem.MinMaxCurve(0.6f, 1.2f);
        vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
        vel.enabled = true;
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var pr = sparkGo.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = haloMat;
        pr.shadowCastingMode = ShadowCastingMode.Off;
        ps.Play();

        // Yere sarı ışık
        var lightGo = new GameObject("KutuIsigi");
        lightGo.transform.SetParent(root, false);
        lightGo.transform.localPosition = Vector3.up * 0.4f;
        var l = lightGo.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(1f, 0.78f, 0.3f);
        l.range = 6f;
        l.intensity = 2.2f;
        l.shadows = LightShadows.None;

        var glow = root.gameObject.AddComponent<BuffBoxGlow>();
        glow.halo = halo.transform;
        glow.haloRenderer = hr;
        glow.light = l;
        return root;
    }

    static void Piece(Transform parent, string name, Mesh mesh, Material mat)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
    }

    /// <summary>Gövdenin parlaması nabız gibi (tüm kutular birlikte).</summary>
    internal static void Pulse(float t)
    {
        if (!bodyMat) return;
        float k = 0.5f + 0.5f * Mathf.Sin(t * 3f);
        bodyMat.SetColor("_EmissionColor", Gold * Mathf.Lerp(0.9f, 1.8f, k));
        glyphMat.SetColor("_EmissionColor", new Color(1f, 0.97f, 0.85f) * Mathf.Lerp(2.4f, 3.6f, k));
    }

    // ---------------- Kurulum (bir kez) ----------------

    static void EnsureAssets()
    {
        if (bodyMesh) return;
        bodyMat = Emissive(Gold, Gold * 1.2f, 0.55f);
        frameMat = Emissive(new Color(0.95f, 0.5f, 0.06f), new Color(0.95f, 0.45f, 0.05f) * 0.45f, 0.6f);
        glyphMat = Emissive(new Color(1f, 0.98f, 0.9f), new Color(1f, 0.97f, 0.85f) * 3f, 0.3f);
        shadowMat = Emissive(new Color(0.55f, 0.28f, 0.04f), Color.black, 0.3f);
        haloMat = HaloMaterial();

        var cube = CubeMesh();
        bodyMesh = Combine(new List<CombineInstance> { Ci(cube, Matrix4x4.Scale(Vector3.one * S)) });

        // Çerçeve: 12 kenar çubuğu + yüzlerin köşelerinde perçinler
        var fr = new List<CombineInstance>();
        float h = S * 0.5f, t = 0.16f;
        for (int a = 0; a < 3; a++)
            foreach (int s1 in new[] { -1, 1 })
                foreach (int s2 in new[] { -1, 1 })
                {
                    Vector3 pos = Vector3.zero, scale = Vector3.one * t;
                    if (a == 0) { pos = new Vector3(0f, s1 * h, s2 * h); scale.x = S + t; }
                    if (a == 1) { pos = new Vector3(s1 * h, 0f, s2 * h); scale.y = S + t; }
                    if (a == 2) { pos = new Vector3(s1 * h, s2 * h, 0f); scale.z = S + t; }
                    fr.Add(Ci(cube, Matrix4x4.TRS(pos, Quaternion.identity, scale)));
                }
        foreach (var (n, up) in Faces())
        {
            Vector3 r = Vector3.Cross(n, up);   // yüze bakanın sağı (işaret ters görünmesin)
            foreach (int sx in new[] { -1, 1 })
                foreach (int sy in new[] { -1, 1 })
                {
                    Vector3 p = n * (h + 0.02f) + r * sx * (h - 0.2f) + up * sy * (h - 0.2f);
                    fr.Add(Ci(cube, Matrix4x4.TRS(p, Quaternion.LookRotation(n, up), new Vector3(0.12f, 0.12f, 0.05f))));
                }
        }
        frameMesh = Combine(fr);

        // "?" işareti (piksel), gölgesiyle
        var gl = new List<CombineInstance>();
        var sd = new List<CombineInstance>();
        float px = S * 0.105f;
        foreach (var (n, up) in Faces())
        {
            Vector3 r = Vector3.Cross(n, up);   // yüze bakanın sağı (işaret ters görünmesin)
            Quaternion q = Quaternion.LookRotation(n, up);
            for (int y = 0; y < Glyph.Length; y++)
                for (int x = 0; x < Glyph[y].Length; x++)
                {
                    if (Glyph[y][x] != '#') continue;
                    Vector3 c = r * ((x - 2f) * px) + up * ((3f - y) * px);
                    gl.Add(Ci(cube, Matrix4x4.TRS(n * (h + 0.04f) + c, q, new Vector3(px, px, 0.07f))));
                    sd.Add(Ci(cube, Matrix4x4.TRS(n * (h + 0.015f) + c + (r - up) * px * 0.22f, q, new Vector3(px, px, 0.05f))));
                }
        }
        glyphMesh = Combine(gl);
        shadowMesh = Combine(sd);
    }

    /// <summary>Dört yan ve üst yüz: (yüz normali, yüzün "yukarı"sı).</summary>
    static IEnumerable<(Vector3, Vector3)> Faces()
    {
        yield return (Vector3.forward, Vector3.up);
        yield return (Vector3.back, Vector3.up);
        yield return (Vector3.left, Vector3.up);
        yield return (Vector3.right, Vector3.up);
        yield return (Vector3.up, Vector3.forward);
    }

    static CombineInstance Ci(Mesh m, Matrix4x4 t) => new CombineInstance { mesh = m, transform = t };

    static Mesh Combine(List<CombineInstance> list)
    {
        var m = new Mesh { name = "GizemKutusu", indexFormat = IndexFormat.UInt32 };
        m.CombineMeshes(list.ToArray(), true, true);
        return m;
    }

    static Mesh cubeMesh;
    static Mesh CubeMesh()
    {
        if (cubeMesh) return cubeMesh;
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cubeMesh = go.GetComponent<MeshFilter>().sharedMesh;
        Object.Destroy(go);
        return cubeMesh;
    }

    static Material Emissive(Color baseColor, Color emission, float smooth)
    {
        var sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var m = new Material(sh) { color = baseColor, name = "GizemKutusu" };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseColor);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (emission.maxColorComponent > 0f)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        return m;
    }

    static Material HaloMaterial()
    {
        var m = FxMaterials.Create(true, new Color(1f, 0.75f, 0.2f, 0.55f));
        var tex = FxMaterials.SoftDot;
        m.mainTexture = tex;
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", new Color(1f, 0.75f, 0.2f, 0.55f));
        if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 2f);   // toplamalı: parlasın
        m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)BlendMode.One);
        m.SetInt("_ZWrite", 0);
        m.EnableKeyword("_VERTEXCOLOR");
        m.renderQueue = 3100;
        return m;
    }
}

/// <summary>Gizem kutusunun halesini kameraya çevirir, nabız gibi büyütür; kutu alınınca ışığını da söndürür.</summary>
public class BuffBoxGlow : MonoBehaviour
{
    public Transform halo;
    public Renderer haloRenderer;
    public new Light light;
    static int lastPulseFrame = -1;

    void LateUpdate()
    {
        float t = Time.time;
        if (lastPulseFrame != Time.frameCount)
        {
            lastPulseFrame = Time.frameCount;
            BuffBoxLook.Pulse(t);
        }
        bool on = haloRenderer && haloRenderer.enabled;
        if (light) light.enabled = on;
        if (!halo || !on) return;
        var cam = Camera.main;
        if (cam) halo.rotation = Quaternion.LookRotation(halo.position - cam.transform.position, cam.transform.up);
        float k = 0.5f + 0.5f * Mathf.Sin(t * 3f + transform.position.x);
        halo.localScale = Vector3.one * Mathf.Lerp(3.2f, 4.1f, k);
        if (light) light.intensity = Mathf.Lerp(1.6f, 2.8f, k);
    }
}
