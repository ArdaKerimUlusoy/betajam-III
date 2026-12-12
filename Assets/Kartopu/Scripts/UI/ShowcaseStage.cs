using UnityEngine;

/// <summary>
/// Pistin uzağında (görünmeyen bir yerde) kurulan küçük 3B setler (ana menü 2B'dir, burada değil):
///  • Lobi portreleri: her oyuncunun kartopu ayrı bir kamerayla RenderTexture'a çekilir, lobi kartında döner.
///  • TV stüdyosu: perdeler, ampuller, 1-2-3 podyum, spot ışıkları, konfeti. Yarış bitince ilk üç kartopu çıkar.
/// Her şey çalışma anında kodla kurulur; sahneyi yeniden kurmak gerekmez. Kartopu görseli oyuncu prefab'ından alınır.
/// </summary>
public class ShowcaseStage : MonoBehaviour
{
    public enum Mode { Off, Lobby, Podium }

    public static ShowcaseStage Instance { get; private set; }

    [Tooltip("Kartopu görseli (çap 1 m, pivot merkezde). Boşsa oyuncu prefab'ındaki 'Gorsel' kullanılır.")]
    public GameObject ballVisualPrefab;
    [Tooltip("Setlerin dünyadaki yeri (pistten uzak olmalı).")]
    public Vector3 origin = new Vector3(0f, -800f, 0f);

    public Mode CurrentMode { get; private set; } = Mode.Off;

    Transform root, studioRoot;
    Camera studioCam;
    readonly Camera[] portraitCams = new Camera[4];
    readonly RenderTexture[] portraitTex = new RenderTexture[4];
    readonly Transform[] portraitBalls = new Transform[4];
    readonly Transform[] studioBalls = new Transform[4];
    readonly Renderer[] podiumStripes = new Renderer[3];
    readonly float[] podiumHeights = { 2.3f, 1.6f, 1.1f };   // 1., 2., 3.
    readonly float[] podiumX = { 0f, -2.55f, 2.55f };
    // Kamera podyumun sağına bakar: podyum ekranın solunda, puan tablosu sağında kalır.
    const float CamX = 1.7f;
    ParticleSystem confetti;
    Light[] studioSpots;
    float podiumStartTime;
    readonly int[] podiumSlots = { -1, -1, -1, -1 };
    readonly float[] podiumBallSize = new float[4];
    bool built;
    Shader lit, unlit;
    Material snowMat;

    public static ShowcaseStage Ensure()
    {
        if (Instance) return Instance;
        var found = FindFirstObjectByType<ShowcaseStage>();
        if (found) return found;
        return new GameObject("Vitrin_ve_Studyo").AddComponent<ShowcaseStage>();
    }

    void Awake()
    {
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        foreach (var rt in portraitTex) if (rt) rt.Release();
    }

    void Start() => Build();

    // ---------------- Dışarıya açık ----------------

    public void SetMode(Mode m)
    {
        if (!built) Build();
        if (m == CurrentMode) return;
        CurrentMode = m;
        for (int i = 0; i < 4; i++)
        {
            portraitCams[i].enabled = m == Mode.Lobby;
            portraitBalls[i].parent.gameObject.SetActive(m == Mode.Lobby);
        }
        studioRoot.gameObject.SetActive(m == Mode.Podium);
        studioCam.enabled = m == Mode.Podium;
        if (m == Mode.Podium) podiumStartTime = Time.time;
    }

    /// <summary>Lobi kartı için dönen kartopu görüntüsü.</summary>
    public Texture Portrait(int slot)
    {
        if (!built) Build();
        return slot >= 0 && slot < 4 ? portraitTex[slot] : null;
    }

    /// <summary>Podyum: sıralı oyuncu yuvaları (ilk 3 podyumda, 4. yerde yanda) ve bitişteki çapları.</summary>
    public void ShowPodium(int[] slotsInOrder, float[] sizes)
    {
        if (!built) Build();
        for (int i = 0; i < 4; i++)
        {
            podiumSlots[i] = i < slotsInOrder.Length ? slotsInOrder[i] : -1;
            podiumBallSize[i] = i < sizes.Length ? sizes[i] : 1f;
        }
        for (int s = 0; s < 4; s++) studioBalls[s].gameObject.SetActive(false);
        for (int place = 0; place < 4; place++)
        {
            int slot = podiumSlots[place];
            if (slot < 0 || slot > 3) continue;
            var b = studioBalls[slot];
            b.gameObject.SetActive(true);
            float d = Mathf.Lerp(1.05f, 1.85f, Mathf.InverseLerp(0.4f, 3f, podiumBallSize[place]));
            if (place >= 3) d = Mathf.Min(d, 1.1f);
            b.localScale = Vector3.one * d;
            if (place < 3)
            {
                b.localPosition = new Vector3(podiumX[place], podiumHeights[place] + d * 0.5f, 0f);
                var stripe = podiumStripes[place];
                if (stripe) stripe.material.color = KisUI.PlayerColor(slot);
            }
            else b.localPosition = new Vector3(-4.4f, d * 0.5f, 1.4f);
        }
        for (int place = 0; place < 3; place++)
            if (podiumSlots[place] < 0 && podiumStripes[place]) podiumStripes[place].material.color = KisUI.IceLine;
        if (confetti)
        {
            confetti.Clear();
            confetti.Play();
            confetti.Emit(220);
        }
        podiumStartTime = Time.time;
    }

    // ---------------- Kurulum ----------------

    void Build()
    {
        if (built) return;
        built = true;
        lit = Shader.Find("Universal Render Pipeline/Lit");
        if (!lit) lit = Shader.Find("Standard");
        unlit = Shader.Find("Universal Render Pipeline/Unlit");
        if (!unlit) unlit = Shader.Find("Unlit/Texture");
        snowMat = Mat(new Color(0.97f, 0.98f, 1f), 0.15f);

        if (!ballVisualPrefab) ballVisualPrefab = FindBallVisual();

        root = new GameObject("Setler").transform;
        root.SetParent(transform, false);
        root.position = origin;

        BuildPortraits();
        BuildStudio();

        studioRoot.gameObject.SetActive(false);
        studioCam.enabled = false;
        for (int i = 0; i < 4; i++)
        {
            portraitCams[i].enabled = false;
            portraitBalls[i].parent.gameObject.SetActive(false);
        }
    }

    static GameObject FindBallVisual()
    {
        var nm = Unity.Netcode.NetworkManager.Singleton;
        if (nm && nm.NetworkConfig != null && nm.NetworkConfig.PlayerPrefab)
        {
            var ctrl = nm.NetworkConfig.PlayerPrefab.GetComponent<SnowballController>();
            if (ctrl && ctrl.visual) return ctrl.visual.gameObject;
            var g = nm.NetworkConfig.PlayerPrefab.transform.Find("Gorsel");
            if (g) return g.gameObject;
        }
        var any = FindFirstObjectByType<SnowballController>();
        return any && any.visual ? any.visual.gameObject : null;
    }

    void BuildPortraits()
    {
        for (int s = 0; s < 4; s++)
        {
            var rig = Child(root, "Portre_P" + (s + 1), new Vector3(200f + s * 30f, 0f, 0f));
            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Strip(disc);
            disc.transform.SetParent(rig, false);
            disc.transform.localPosition = new Vector3(0f, -0.02f, 0f);
            disc.transform.localScale = new Vector3(1.5f, 0.02f, 1.5f);
            disc.GetComponent<Renderer>().sharedMaterial = Mat(KisUI.Hex("E3ECF8"), 0.1f);

            var b = MakeBall(rig, s);
            b.localScale = Vector3.one;
            b.localPosition = new Vector3(0f, 0.48f, 0f);
            portraitBalls[s] = b;

            var rt = new RenderTexture(384, 432, 24, RenderTextureFormat.ARGB32) { name = "Portre_P" + (s + 1), antiAliasing = 4 };
            rt.Create();
            portraitTex[s] = rt;
            var cam = MakeCamera(rig, "Kamera", new Vector3(0f, 1.05f, -3.5f), new Vector3(0f, 0.78f, 0f), 31f,
                                 KisUI.A(KisUI.Snow, 0f));
            cam.targetTexture = rt;
            // Kendi ışığı: sahne gece olsa da kartopu lobide aydınlık görünsün
            var key = new GameObject("PortreIsigi").AddComponent<Light>();
            key.transform.SetParent(rig, false);
            key.transform.localPosition = new Vector3(-1.2f, 2.2f, -2.2f);
            key.type = LightType.Point;
            key.range = 7f;
            key.intensity = 5f;
            key.color = new Color(1f, 0.97f, 0.92f);
            key.shadows = LightShadows.None;
            cam.farClipPlane = 12f;
            portraitCams[s] = cam;
        }
    }

    void BuildStudio()
    {
        studioRoot = Child(root, "TVStudyosu", new Vector3(0f, 0f, 400f));

        var floor = Box(studioRoot, "Zemin", new Vector3(0f, -0.1f, 2f), new Vector3(44f, 0.2f, 30f), Mat(KisUI.Hex("1E1840"), 0.35f));
        floor.name = "Zemin";
        Box(studioRoot, "Duvar", new Vector3(0f, 8f, 8f), new Vector3(44f, 16f, 0.5f), Mat(KisUI.Hex("2A2350"), 0.05f));
        var stripe = Mat(KisUI.Hex("33295E"), 0.05f);
        foreach (float x in new[] { -12f, -9f, 9f, 12f, -5.5f, 5.5f })
            Box(studioRoot, "Serit", new Vector3(x, 7f, 7.7f), new Vector3(0.7f, 14f, 0.1f), stripe);

        // Perdeler
        var curtain = Mat(KisUI.Hex("A8343A"), 0.25f);
        var curtainDark = Mat(KisUI.Hex("8C2A30"), 0.25f);
        for (int i = 0; i < 5; i++)
        {
            float x = 7.4f + i * 0.9f;
            Cyl(studioRoot, "Perde", new Vector3(-x, 7f, 6.6f - i * 0.15f), new Vector3(1.05f, 7f, 0.7f), i % 2 == 0 ? curtain : curtainDark);
            Cyl(studioRoot, "Perde", new Vector3(x, 7f, 6.6f - i * 0.15f), new Vector3(1.05f, 7f, 0.7f), i % 2 == 0 ? curtain : curtainDark);
        }
        Box(studioRoot, "Saçak", new Vector3(0f, 11.6f, 6.9f), new Vector3(30f, 1.6f, 0.6f), curtain);

        // Ampuller
        var bulbA = Mat(KisUI.Gold, 0.6f, KisUI.Gold * 2.2f);
        var bulbB = Mat(KisUI.Hex("FFF3D6"), 0.6f, KisUI.Hex("FFF3D6") * 2f);
        for (int i = 0; i < 19; i++)
        {
            float x = -9f + i * 1f;
            var bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Strip(bulb);
            bulb.transform.SetParent(studioRoot, false);
            bulb.transform.localPosition = new Vector3(x, 10.4f, 6.5f);
            bulb.transform.localScale = Vector3.one * 0.32f;
            bulb.GetComponent<Renderer>().sharedMaterial = i % 2 == 0 ? bulbA : bulbB;
        }

        // Parlak zemin halkası
        Cyl(studioRoot, "Sahne", new Vector3(0f, 0.01f, 0.2f), new Vector3(13f, 0.01f, 6.5f), Mat(KisUI.Hex("3C3170"), 0.5f));

        // Podyum blokları (1. ortada)
        var colors = new[] { KisUI.Gold, KisUI.IceLine, KisUI.Hex("E8C9A4") };
        for (int p = 0; p < 3; p++)
        {
            float h = podiumHeights[p];
            Box(studioRoot, "Podyum" + (p + 1), new Vector3(podiumX[p], h * 0.5f, 0f), new Vector3(2.4f, h, 2.1f), Mat(colors[p], 0.25f));
            var top = Box(studioRoot, "PodyumSerit" + (p + 1), new Vector3(podiumX[p], h + 0.04f, 0f), new Vector3(2.42f, 0.1f, 2.12f), Mat(KisUI.IceLine, 0.3f));
            podiumStripes[p] = top.GetComponent<Renderer>();
            Number(studioRoot, (p + 1).ToString(), new Vector3(podiumX[p], h * 0.55f, -1.07f), h >= 1.5f ? 0.16f : 0.12f);
        }

        // Işıklar
        studioSpots = new Light[3];
        for (int p = 0; p < 3; p++)
        {
            var go = new GameObject("Spot" + (p + 1));
            go.transform.SetParent(studioRoot, false);
            go.transform.localPosition = new Vector3(podiumX[p] * 1.4f, 9f, -5f);
            go.transform.LookAt(studioRoot.TransformPoint(new Vector3(podiumX[p], podiumHeights[p] + 0.7f, 0f)));
            var l = go.AddComponent<Light>();
            l.type = LightType.Spot;
            l.color = new Color(1f, 0.95f, 0.85f);
            l.intensity = p == 0 ? 120f : 80f;
            l.range = 22f;
            l.spotAngle = 30f;
            l.shadows = LightShadows.Soft;
            studioSpots[p] = l;
        }
        var fill = new GameObject("DolguIsik").AddComponent<Light>();
        fill.transform.SetParent(studioRoot, false);
        fill.transform.localPosition = new Vector3(0f, 6f, -8f);
        fill.type = LightType.Point;
        fill.color = KisUI.Hex("9DB6FF");
        fill.intensity = 25f;
        fill.range = 24f;

        // Kartopları
        for (int s = 0; s < 4; s++)
        {
            var b = MakeBall(studioRoot, s);
            b.gameObject.SetActive(false);
            studioBalls[s] = b;
        }

        // Konfeti
        confetti = MakeParticles(studioRoot, "Konfeti", new Vector3(0f, 10f, 0f), new Vector3(14f, 0.5f, 5f));
        var main = confetti.main;
        main.startLifetime = 7f;
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.09f, 0.18f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
        main.gravityModifier = 0.18f;
        main.maxParticles = 900;
        var grad = new ParticleSystem.MinMaxGradient(KisUI.Gold, KisUI.Players[1]);
        grad.mode = ParticleSystemGradientMode.RandomColor;
        var g = new Gradient();
        g.SetKeys(new[]
        {
            new GradientColorKey(KisUI.Gold, 0f), new GradientColorKey(KisUI.Players[0], 0.2f),
            new GradientColorKey(KisUI.Players[1], 0.4f), new GradientColorKey(KisUI.Players[2], 0.6f),
            new GradientColorKey(Color.white, 0.8f), new GradientColorKey(KisUI.Players[3], 1f)
        }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
        grad.gradient = g;
        main.startColor = grad;
        var em = confetti.emission;
        em.rateOverTime = 55f;
        var rot = confetti.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-3f, 3f);
        var noise = confetti.noise;
        noise.enabled = true;
        noise.strength = 0.6f;
        noise.frequency = 0.4f;
        var r = confetti.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = FxMaterials.Create(true, Color.white);
        r.sharedMaterial.mainTexture = Texture2D.whiteTexture;

        studioCam = MakeCamera(studioRoot, "StudyoKamera", new Vector3(CamX, 3.6f, -10.5f), new Vector3(CamX, 2.6f, 0f), 36f,
                               KisUI.Hex("141C33"));
    }

    // ---------------- Canlandırma ----------------

    void LateUpdate()
    {
        if (!built) return;
        float t = Time.time;
        if (CurrentMode == Mode.Lobby)
            for (int s = 0; s < 4; s++)
                portraitBalls[s].localRotation = Quaternion.Euler(0f, 180f + Mathf.Sin(t * 0.8f + s * 1.3f) * 35f, 0f);

        if (CurrentMode == Mode.Podium)
        {
            float since = t - podiumStartTime;
            for (int place = 0; place < 4; place++)
            {
                int slot = podiumSlots[place];
                if (slot < 0 || slot > 3) continue;
                var b = studioBalls[slot];
                float d = b.localScale.x;
                float baseY = place < 3 ? podiumHeights[place] + d * 0.5f : d * 0.5f;
                float hop = place == 0 ? Mathf.Abs(Mathf.Sin(since * 3.2f)) * 0.35f * Mathf.Clamp01(since - 0.5f) : 0f;
                var p = b.localPosition;
                p.y = baseY + hop;
                b.localPosition = p;
                b.localRotation = Quaternion.Euler(0f, 180f + Mathf.Sin(since * 0.9f + place) * 25f, 0f);
            }
            float zoom = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(since / 2.5f));
            studioCam.transform.localPosition = new Vector3(CamX + Mathf.Sin(t * 0.3f) * 0.5f, 3.6f + Mathf.Sin(t * 0.4f) * 0.1f,
                                                            Mathf.Lerp(-13.5f, -10.5f, zoom));
            studioCam.transform.LookAt(studioRoot.TransformPoint(new Vector3(CamX, 2.6f, 0f)));
        }
    }

    // ---------------- Yardımcılar ----------------

    Transform MakeBall(Transform parent, int slot)
    {
        var holder = new GameObject("Kartopu_P" + (slot + 1)).transform;
        holder.SetParent(parent, false);
        GameObject vis;
        if (ballVisualPrefab)
        {
            vis = Instantiate(ballVisualPrefab, holder);
            foreach (var c in vis.GetComponentsInChildren<Collider>()) Destroy(c);
            foreach (var mb in vis.GetComponentsInChildren<MonoBehaviour>()) Destroy(mb);
        }
        else
        {
            vis = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Strip(vis);
            vis.transform.SetParent(holder, false);
            vis.GetComponent<Renderer>().sharedMaterial = snowMat;
        }
        vis.name = "Gorsel";
        vis.transform.localPosition = Vector3.zero;
        vis.transform.localRotation = Quaternion.Euler(Random.Range(0f, 360f), Random.Range(0f, 360f), 0f);
        vis.transform.localScale = Vector3.one;
        Color tint = Color.white; // kartopları bembeyaz
        foreach (var r in vis.GetComponentsInChildren<Renderer>()) r.material.color = tint;

        var list = SnowballCosmetics.Catalog;
        if (list != null && list.Length > 0)
        {
            var acc = Instantiate(list[slot % list.Length], holder);
            acc.name = "Aksesuar";
            acc.transform.localPosition = Vector3.zero;
            acc.transform.localRotation = Quaternion.identity;
            foreach (var c in acc.GetComponentsInChildren<Collider>()) Destroy(c);
        }
        return holder;
    }

    Camera MakeCamera(Transform parent, string name, Vector3 localPos, Vector3 lookAtLocal, float fov, Color bg)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.LookAt(parent.TransformPoint(lookAtLocal));
        var cam = go.AddComponent<Camera>();
        cam.fieldOfView = fov;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = bg;
        cam.nearClipPlane = 0.2f;
        cam.farClipPlane = 70f;
        cam.depth = 40f;
        cam.allowHDR = false;
        return cam;
    }

    Transform Child(Transform parent, string name, Vector3 localPos)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = localPos;
        return t;
    }

    static void Strip(GameObject go)
    {
        var c = go.GetComponent<Collider>();
        if (c) Destroy(c);
    }

    Material Mat(Color c, float smooth, Color? emission = null)
    {
        var m = new Material(lit) { color = c };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smooth);
        if (emission.HasValue)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission.Value);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        return m;
    }

    GameObject Box(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Strip(go);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    GameObject Cyl(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Strip(go);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    void Number(Transform parent, string text, Vector3 pos, float size)
    {
        var go = new GameObject("Sayi_" + text);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        var tm = go.AddComponent<TextMesh>();
        tm.font = KisUI.Bold;
        tm.text = text;
        tm.fontSize = 120;
        tm.characterSize = size * 0.5f;
        tm.anchor = TextAnchor.MiddleCenter;
        tm.alignment = TextAlignment.Center;
        tm.color = KisUI.Navy;
        go.GetComponent<MeshRenderer>().sharedMaterial = KisUI.Bold.material;
    }

    ParticleSystem MakeParticles(Transform parent, string name, Vector3 pos, Vector3 box)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.loop = true;
        main.playOnAwake = true;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = box;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sharedMaterial = FxMaterials.Particle;
        return ps;
    }

    static Mesh cone;

    /// <summary>Taban yarıçapı 0.5, yüksekliği 1 olan koni (tabanı y=0'da).</summary>
    static Mesh Cone()
    {
        if (cone) return cone;
        const int n = 20;
        var v = new Vector3[n * 2 + 2];
        var tris = new int[n * 6];
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            v[i] = new Vector3(Mathf.Cos(a) * 0.5f, 0f, Mathf.Sin(a) * 0.5f);
            v[n + i] = v[i];
        }
        v[n * 2] = new Vector3(0f, 1f, 0f);
        v[n * 2 + 1] = Vector3.zero;
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            tris[i * 6 + 0] = i; tris[i * 6 + 1] = n * 2; tris[i * 6 + 2] = j;
            tris[i * 6 + 3] = n + j; tris[i * 6 + 4] = n * 2 + 1; tris[i * 6 + 5] = n + i;
        }
        cone = new Mesh { name = "Koni", vertices = v, triangles = tris };
        cone.RecalculateNormals();
        cone.RecalculateBounds();
        return cone;
    }
}
