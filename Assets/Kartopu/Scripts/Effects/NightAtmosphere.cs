using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Gece atmosferi: ay ışığı, gece sisi ve gökyüzü, yıldızlar, ay, pist boyunca yılbaşı ışık dizileri,
/// fenerler (yere sarı ışık havuzu düşürür), her topun altında oyuncu renginde parıltı ve post processing
/// (bloom, renk ayarı, kenar karartma). Sahneye bir şey eklemek gerekmez: pisti (TrackPath) olan sahne
/// açılınca kendiliğinden kurulur. Kapatmak için: NightAtmosphere.Enabled = false (ya da Inspector'da objeyi sil).
/// Sadece görüntüdür: çarpışma yok, oynanışa dokunmaz.
/// </summary>
public class NightAtmosphere : MonoBehaviour
{
    public static bool Enabled = true;
    public static NightAtmosphere Instance { get; private set; }

    [Header("Gece rengi")]
    public Color skyTop = new Color(0.035f, 0.05f, 0.12f);
    public Color skyHorizon = new Color(0.12f, 0.16f, 0.3f);
    public Color moonLight = new Color(0.62f, 0.72f, 1f);
    public float moonIntensity = 0.55f;

    [Header("Pist ışıkları")]
    public float stringSpacing = 1.6f;   // ışık dizisindeki ampuller arası (m)
    public float lampSpacing = 34f;      // fenerler arası (m)

    [Header("Post processing")]
    public float bloomIntensity = 1.3f;

    static readonly Color[] BulbColors =
    {
        new Color(1f, 0.32f, 0.3f), new Color(1f, 0.78f, 0.3f), new Color(0.35f, 0.95f, 0.45f), new Color(0.35f, 0.65f, 1f)
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, m) => TryBuild();
        TryBuild();
    }

    static void TryBuild()
    {
        if (!Enabled || Instance) return;
        var path = FindFirstObjectByType<TrackPath>();
        if (!path || path.points == null || path.points.Length < 20) return;
        new GameObject("GeceAtmosferi").AddComponent<NightAtmosphere>().Build(path);
    }

    // Gökyüzü kameraya yakın (sis başlamadan önce) ama arka plan kuyruğunda çizilir.
    const float SkyRadius = 36f;

    TrackPath path;
    Transform root, sky;
    Material[] bulbMats;
    Material poolMat, poleMat;
    readonly Dictionary<SnowballController, Light> ballLights = new Dictionary<SnowballController, Light>();
    float nextCamScan;

    void Awake() => Instance = this;

    void OnEnable() => RenderPipelineManager.beginCameraRendering += FollowCamera;
    void OnDisable() => RenderPipelineManager.beginCameraRendering -= FollowCamera;
    void OnDestroy() { if (Instance == this) Instance = null; }

    /// <summary>Gökyüzü her kameranın çiziminden hemen önce onun konumuna taşınır (titreme olmaz).</summary>
    void FollowCamera(ScriptableRenderContext ctx, Camera cam)
    {
        if (sky && cam && !cam.targetTexture) sky.position = cam.transform.position;
    }

    void Build(TrackPath p)
    {
        path = p;
        root = transform;
        SetupLighting();
        SetupPostProcessing();
        BuildSky();
        BuildMaterials();
        BuildTrackLights();
    }

    // ---------------- Işık / sis ----------------

    void SetupLighting()
    {
        foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (l.type != LightType.Directional) continue;
            l.color = moonLight;
            l.intensity = moonIntensity;
            l.shadows = LightShadows.Soft;
            l.shadowStrength = 0.7f;
            l.transform.rotation = Quaternion.Euler(42f, -30f, 0f);
        }
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.2f, 0.26f, 0.48f);
        RenderSettings.ambientEquatorColor = new Color(0.17f, 0.2f, 0.35f);
        RenderSettings.ambientGroundColor = new Color(0.22f, 0.24f, 0.36f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = skyHorizon;
        RenderSettings.fogStartDistance = 45f;
        RenderSettings.fogEndDistance = 300f;
        RenderSettings.skybox = null;
        foreach (var cam in FindObjectsByType<Camera>(FindObjectsSortMode.None))
        {
            if (cam.targetTexture) continue;
            if (cam.GetComponentInParent<ShowcaseStage>()) continue;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = skyHorizon;
        }
    }

    void SetupPostProcessing()
    {
        var go = new GameObject("GecePostProcessing");
        go.transform.SetParent(root, false);
        var vol = go.AddComponent<Volume>();
        vol.isGlobal = true;
        vol.priority = 10f;
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        vol.sharedProfile = profile;

        var bloom = profile.Add<Bloom>(true);
        bloom.threshold.Override(0.85f);
        bloom.intensity.Override(bloomIntensity);
        bloom.scatter.Override(0.72f);
        bloom.tint.Override(new Color(1f, 0.92f, 0.85f));

        var tone = profile.Add<Tonemapping>(true);
        tone.mode.Override(TonemappingMode.Neutral);

        var color = profile.Add<ColorAdjustments>(true);
        color.postExposure.Override(0.25f);
        color.contrast.Override(14f);
        color.saturation.Override(12f);

        var wb = profile.Add<WhiteBalance>(true);
        wb.temperature.Override(-8f);

        var vig = profile.Add<Vignette>(true);
        vig.intensity.Override(0.3f);
        vig.smoothness.Override(0.45f);
        vig.color.Override(new Color(0.02f, 0.03f, 0.1f));

        // Post processing'i kameralarda aç (oyun + stüdyo; portre kameraları saydam kalsın diye hariç)
        EnablePostOnCameras();
    }

    public static void EnablePostOnCameras()
    {
        foreach (var cam in FindObjectsByType<Camera>(FindObjectsSortMode.None))
        {
            if (cam.targetTexture) continue;
            var data = cam.GetUniversalAdditionalCameraData();
            if (data == null) continue;
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
        }
    }

    // ---------------- Gökyüzü: yıldızlar + ay ----------------

    void BuildSky()
    {
        sky = new GameObject("GeceGokyuzu").transform;
        sky.SetParent(root, false);

        // Canlı gökyüzü: parlayan yıldızlar, kayan yıldızlar, samanyolu, kuzey ışıkları (pistin ilerisinde)
        float trackYaw = 0f;
        float far = path.finishDistance > 0f ? path.finishDistance : path.Length;
        Vector3 along = path.PointAt(far) - path.PointAt(0f);
        if (new Vector2(along.x, along.z).sqrMagnitude > 1f) trackYaw = Mathf.Atan2(along.x, along.z) * Mathf.Rad2Deg;
        sky.gameObject.AddComponent<NightSkyFX>().Init(SkyRadius, trackYaw);

        // Yıldızlar: büyük bir küre üzerinde küçük parlak kareler (tek mesh)
        var verts = new List<Vector3>(); var cols = new List<Color>(); var tris = new List<int>();
        var rng = new System.Random(7);
        for (int i = 0; i < 900; i++)
        {
            float u = (float)rng.NextDouble(), v = (float)rng.NextDouble();
            float theta = u * Mathf.PI * 2f, y = Mathf.Lerp(0.06f, 1f, Mathf.Sqrt(v));
            float r = Mathf.Sqrt(1f - y * y);
            Vector3 dir = new Vector3(Mathf.Cos(theta) * r, y, Mathf.Sin(theta) * r);
            float size = Mathf.Lerp(0.6f, 2.2f, (float)rng.NextDouble() * (float)rng.NextDouble()) * 0.12f;
            Vector3 c = dir * SkyRadius;
            Vector3 a = Vector3.Cross(dir, Vector3.up).normalized; if (a.sqrMagnitude < 0.01f) a = Vector3.right;
            Vector3 b = Vector3.Cross(dir, a).normalized;
            int k = verts.Count;
            verts.Add(c - a * size - b * size); verts.Add(c + a * size - b * size);
            verts.Add(c + a * size + b * size); verts.Add(c - a * size + b * size);
            float bright = Mathf.Lerp(0.5f, 1.6f, (float)rng.NextDouble());
            Color sc = Color.Lerp(new Color(0.8f, 0.88f, 1f), new Color(1f, 0.95f, 0.85f), (float)rng.NextDouble()) * bright;
            for (int q = 0; q < 4; q++) cols.Add(sc);
            tris.AddRange(new[] { k, k + 2, k + 1, k, k + 3, k + 2, k, k + 1, k + 2, k, k + 2, k + 3 });
        }
        var mesh = new Mesh { name = "Yildizlar", indexFormat = IndexFormat.UInt32 };
        mesh.SetVertices(verts); mesh.SetColors(cols); mesh.SetTriangles(tris, 0);
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2000f);
        var stars = new GameObject("Yildizlar");
        stars.transform.SetParent(sky, false);
        stars.AddComponent<MeshFilter>().sharedMesh = mesh;
        var sr = stars.AddComponent<MeshRenderer>();
        sr.sharedMaterial = VertexColorUnlit();
        sr.shadowCastingMode = ShadowCastingMode.Off;
        sr.receiveShadows = false;

        // Ay: parlayan disk + hale
        var moon = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Destroy(moon.GetComponent<Collider>());
        moon.name = "Ay";
        moon.transform.SetParent(sky, false);
        Vector3 md = Quaternion.Euler(-28f, 150f, 0f) * Vector3.forward;
        moon.transform.localPosition = md * SkyRadius;
        moon.transform.localRotation = Quaternion.LookRotation(md);
        moon.transform.localScale = Vector3.one * SkyRadius * 0.09f;
        moon.GetComponent<Renderer>().sharedMaterial = GlowSprite(new Color(1f, 0.97f, 0.88f) * 2.2f, 0.47f, 0.5f, 1002);
        moon.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        var halo = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Destroy(halo.GetComponent<Collider>());
        halo.name = "AyHalesi";
        halo.transform.SetParent(sky, false);
        halo.transform.localPosition = md * SkyRadius * 1.01f;
        halo.transform.localRotation = Quaternion.LookRotation(md);
        halo.transform.localScale = Vector3.one * SkyRadius * 0.33f;
        halo.GetComponent<Renderer>().sharedMaterial = GlowSprite(new Color(0.55f, 0.65f, 1f) * 0.6f, 0.05f, 0.5f, 1001);
        halo.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
    }

    static Material VertexColorUnlit()
    {
        var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (!sh) sh = Shader.Find("Sprites/Default");
        var m = new Material(sh) { name = "Yildiz" };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
        if (m.HasProperty("_ColorMode")) m.SetFloat("_ColorMode", 0f); // çarp
        m.EnableKeyword("_VERTEXCOLOR");
        // Gökyüzü: her şeyden önce, derinlik yazmadan çizilir → arazi her zaman önünde kalır.
        m.SetInt("_ZWrite", 0);
        m.renderQueue = 1000;
        return m;
    }

    /// <summary>Ortası dolu, kenarı yumuşak daire (ay, ışık havuzu, hale).</summary>
    static Material GlowSprite(Color color, float solid, float edge, int queue = 3100)
    {
        const int n = 128;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Parilti" };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n - 0.5f, dy = (y + 0.5f) / n - 0.5f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = 1f - Mathf.SmoothStep(solid, edge, d);
                px[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
            }
        tex.SetPixels32(px);
        tex.Apply();
        var m = FxMaterials.Create(true, color);
        m.mainTexture = tex;
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        // Toplamalı karışım: parlak görünsün
        if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 2f);
        m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)BlendMode.One);
        m.SetInt("_ZWrite", 0);
        m.renderQueue = queue;
        return m;
    }

    // ---------------- Pist ışıkları ----------------

    void BuildMaterials()
    {
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        bulbMats = new Material[BulbColors.Length];
        for (int i = 0; i < BulbColors.Length; i++)
        {
            var m = new Material(lit) { name = "Ampul" + i, color = BulbColors[i] };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", BulbColors[i]);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", BulbColors[i] * 3.2f);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            bulbMats[i] = m;
        }
        poleMat = new Material(lit) { color = new Color(0.12f, 0.12f, 0.16f) };
        if (poleMat.HasProperty("_BaseColor")) poleMat.SetColor("_BaseColor", new Color(0.12f, 0.12f, 0.16f));
        poolMat = GlowSprite(new Color(1f, 0.7f, 0.35f) * 0.55f, 0.08f, 0.5f);
    }

    void BuildTrackLights()
    {
        float len = path.Length;
        float end = path.finishDistance > 0f ? path.finishDistance + 300f : len;
        end = Mathf.Min(end, len);
        // Her yan için ampul konumları: duvar tepesini ışınla bul (uçurum tarafında duvar yok → ampul yok).
        var perColor = new List<CombineInstance>[BulbColors.Length];
        for (int c = 0; c < perColor.Length; c++) perColor[c] = new List<CombineInstance>();
        var bulbMesh = BulbMesh();
        int count = 0, colorIdx = 0;
        var chunkRoot = new GameObject("IsikDizileri").transform;
        chunkRoot.SetParent(root, false);
        float chunkStart = 0f;

        for (float d = 45f; d < end; d += stringSpacing)
        {
            Vector3 center = path.PointAt(d);
            int i = Mathf.Clamp(Mathf.RoundToInt(d / path.step), 0, path.points.Length - 1);
            Vector3 right = path.rights[i];
            float half = path.widths[i] * 0.5f + 0.3f;
            // girland gibi hafif sarkma
            float sag = Mathf.Sin(d / 6f * Mathf.PI) * 0.18f;
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 top = center + right * side * half + Vector3.up * 6f;
                if (!Physics.Raycast(top, Vector3.down, out RaycastHit hit, 9f, ~0, QueryTriggerInteraction.Ignore)) continue;
                float wallH = Vector3.Dot(hit.point - center, Vector3.up);
                if (wallH < 1.2f || wallH > 12f) continue; // duvar değil (zemin ya da uçurum)
                Vector3 pos = hit.point + Vector3.up * (0.22f - Mathf.Abs(sag));
                var ci = new CombineInstance { mesh = bulbMesh, transform = Matrix4x4.TRS(pos, Quaternion.identity, Vector3.one * 0.2f) };
                perColor[(colorIdx + (side > 0 ? 2 : 0)) % BulbColors.Length].Add(ci);
                count++;
            }
            colorIdx++;
            if (d - chunkStart > 120f) { FlushBulbs(perColor, chunkRoot); chunkStart = d; }
        }
        FlushBulbs(perColor, chunkRoot);

        // Fenerler: iki yanda sırayla, yere ışık havuzu
        var lamps = new GameObject("Fenerler").transform;
        lamps.SetParent(root, false);
        int s = 1;
        for (float d = 60f; d < end; d += lampSpacing)
        {
            int i = Mathf.Clamp(Mathf.RoundToInt(d / path.step), 0, path.points.Length - 1);
            Vector3 center = path.PointAt(d);
            Vector3 right = path.rights[i];
            float half = path.widths[i] * 0.5f - 1.2f;
            Vector3 basePos = center + right * s * half;
            if (Physics.Raycast(basePos + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 8f, ~0, QueryTriggerInteraction.Ignore))
                basePos = hit.point;
            // Bir yapının (üst yol platformu vb.) içinde kaldıysa koyma
            if (Physics.CheckSphere(basePos + Vector3.up * 1.2f, 0.3f, ~0, QueryTriggerInteraction.Ignore)) { s = -s; continue; }
            // Tünelin içinde direk tavana çarpmasın
            if (Physics.Raycast(basePos + Vector3.up * 0.5f, Vector3.up, 6f, ~0, QueryTriggerInteraction.Ignore)) { s = -s; continue; }
            Lamp(lamps, basePos, center, s);
            s = -s;
        }
    }

    void FlushBulbs(List<CombineInstance>[] perColor, Transform parent)
    {
        for (int c = 0; c < perColor.Length; c++)
        {
            if (perColor[c].Count == 0) continue;
            var m = new Mesh { name = "AmpulDizisi", indexFormat = IndexFormat.UInt32 };
            m.CombineMeshes(perColor[c].ToArray(), true, true);
            var go = new GameObject("Ampuller");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = bulbMats[c];
            r.shadowCastingMode = ShadowCastingMode.Off;
            perColor[c].Clear();
        }
    }

    static Mesh bulb;
    static Mesh BulbMesh()
    {
        if (bulb) return bulb;
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        bulb = go.GetComponent<MeshFilter>().sharedMesh;
        Destroy(go);
        return bulb;
    }

    void Lamp(Transform parent, Vector3 basePos, Vector3 trackCenter, int side)
    {
        var lamp = new GameObject("Fener").transform;
        lamp.SetParent(parent, false);
        lamp.position = basePos;
        Vector3 toCenter = trackCenter - basePos; toCenter.y = 0f;
        lamp.rotation = Quaternion.LookRotation(toCenter.sqrMagnitude > 0.01f ? toCenter.normalized : Vector3.forward);

        var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(pole.GetComponent<Collider>());
        pole.transform.SetParent(lamp, false);
        pole.transform.localPosition = new Vector3(0f, 2.2f, 0f);
        pole.transform.localScale = new Vector3(0.16f, 2.2f, 0.16f);
        pole.GetComponent<Renderer>().sharedMaterial = poleMat;

        var arm = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(arm.GetComponent<Collider>());
        arm.transform.SetParent(lamp, false);
        arm.transform.localPosition = new Vector3(0f, 4.3f, 0.45f);
        arm.transform.localScale = new Vector3(0.1f, 0.1f, 1f);
        arm.GetComponent<Renderer>().sharedMaterial = poleMat;

        var bulbGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(bulbGo.GetComponent<Collider>());
        bulbGo.transform.SetParent(lamp, false);
        bulbGo.transform.localPosition = new Vector3(0f, 4.05f, 0.9f);
        bulbGo.transform.localScale = Vector3.one * 0.42f;
        bulbGo.GetComponent<Renderer>().sharedMaterial = bulbMats[1];

        // Yere düşen sıcak ışık havuzu (gerçek ışık yerine: yüzlerce ışık performansı düşürür)
        var pool = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Destroy(pool.GetComponent<Collider>());
        pool.name = "IsikHavuzu";
        pool.transform.SetParent(lamp, false);
        pool.transform.localPosition = new Vector3(0f, 0.06f, 1.6f);
        pool.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        pool.transform.localScale = Vector3.one * 9f;
        var pr = pool.GetComponent<Renderer>();
        pr.sharedMaterial = poolMat;
        pr.shadowCastingMode = ShadowCastingMode.Off;
    }

    // ---------------- Kare kare ----------------

    void LateUpdate()
    {
        // Sonradan açılan kameralarda (stüdyo vb.) da post processing olsun
        if (Time.unscaledTime > nextCamScan)
        {
            nextCamScan = Time.unscaledTime + 2f;
            EnablePostOnCameras();
        }

        // Her topun altında oyuncu renginde parıltı (top artık bembeyaz; kim kim belli olsun)
        foreach (var ball in SnowballController.All)
        {
            if (!ball) continue;
            Light l;
            if (!ballLights.TryGetValue(ball, out l) || !l)
            {
                var go = new GameObject("TopIsigi");
                go.transform.SetParent(ball.transform, false);
                l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.shadows = LightShadows.None;
                ballLights[ball] = l;
            }
            var net = ball.GetComponent<SnowballNetwork>();
            int slot = net ? net.Slot : 0;
            Color pc = slot >= 0 && slot < KisUI.Players.Length ? KisUI.Players[slot] : Color.white;
            l.color = Color.Lerp(pc, Color.white, 0.35f);
            float r = ball.Radius;
            l.enabled = !ball.Consumed;
            l.range = Mathf.Max(4f, r * 7f);
            l.intensity = 2.2f + r * 1.5f;
            l.transform.position = ball.transform.position + Vector3.up * (r + 0.8f);
        }
    }
}
