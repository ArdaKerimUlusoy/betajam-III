using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Başlangıç alanını "Uludağ zirvesi, kayak pistinin tepesi" gibi süsler. Sahneye bir şey eklemek
/// gerekmez: parkur (TrackPath) olan sahne açılınca kendiliğinden kurulur, sadece görüntüdür
/// (çarpışma yok, oynanışa dokunmaz).
/// - Karlı zirve platosu + arkada kayalık tepeler (Kartaltepe)
/// - Kırmızı kabinli teleferik: üst istasyon + pist boyunca direkler + hareket eden kabinler
/// - Ahşap dağ evi (bacasından duman tüter), kayaklar, kardan adamlar, çam ağaçları
/// - Başlangıç kapısı "ULUDAĞ ZİRVE · 2543 m", duvarlarda dalgalanan bayraklar, tabela
/// </summary>
public class UludagStart : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, m) => TryBuild();
        TryBuild();
    }

    static void TryBuild()
    {
        var path = FindFirstObjectByType<TrackPath>();
        if (!path || path.points == null || path.points.Length < 40) return;
        if (GameObject.Find("UludagZirve")) return;
        new GameObject("UludagZirve").AddComponent<UludagStart>().Build(path);
    }

    // ---------------- Durum ----------------

    TrackPath path;
    Transform root;
    readonly List<Transform> flags = new List<Transform>();
    readonly List<float> flagPhase = new List<float>();
    Transform bullWheel;
    Vector3[] cableUp, cableDown;   // dünya koordinatı
    float[] upLen, downLen;
    readonly List<Transform> cabins = new List<Transform>();
    readonly List<float> cabinU = new List<float>();
    readonly List<bool> cabinOnUp = new List<bool>();
    System.Random rng = new System.Random(2543);

    // ---------------- Malzemeler ----------------

    static Shader lit;
    readonly Dictionary<Color, Material> mats = new Dictionary<Color, Material>();

    Material M(Color c, float smooth = 0.15f)
    {
        if (mats.TryGetValue(c, out var m)) return m;
        if (!lit) lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        m = new Material(lit) { color = c };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        mats[c] = m;
        return m;
    }

    Material Glow(Color c)
    {
        var m = M(c, 0.1f);
        if (m.HasProperty("_EmissionColor"))
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", c * 1.4f);
        }
        return m;
    }

    static readonly Color Snow = new Color(0.95f, 0.97f, 1f);
    static readonly Color SnowShade = new Color(0.82f, 0.88f, 0.97f);
    static readonly Color Rock = new Color(0.42f, 0.44f, 0.5f);
    static readonly Color RockDark = new Color(0.32f, 0.33f, 0.4f);
    static readonly Color Pine = new Color(0.18f, 0.42f, 0.31f);
    static readonly Color PineDark = new Color(0.14f, 0.34f, 0.25f);
    static readonly Color Wood = new Color(0.48f, 0.3f, 0.18f);
    static readonly Color WoodDark = new Color(0.33f, 0.2f, 0.12f);
    static readonly Color Red = new Color(0.86f, 0.16f, 0.17f);
    static readonly Color Steel = new Color(0.55f, 0.58f, 0.64f);
    static readonly Color Window = new Color(1f, 0.82f, 0.45f);

    // ---------------- Kurulum ----------------

    float Ground(float z) => path.PointAt(Mathf.Max(0f, z)).y - path.points[0].y;

    void Build(TrackPath p)
    {
        path = p;
        root = transform;
        Vector3 fwd = path.points[5] - path.points[0];
        fwd.y = 0f;
        root.SetPositionAndRotation(path.points[0], Quaternion.LookRotation(fwd.normalized, Vector3.up));
        float halfW = path.widths.Length > 0 ? path.widths[0] * 0.5f : 18f;

        BuildPlateau(halfW);
        BuildSummits();
        BuildChalet(new Vector3(-halfW - 14f, 0f, 6f));
        BuildGate(halfW, 17f);
        BuildWallFlags(halfW);
        BuildLift(halfW);
        BuildSign(new Vector3(-halfW - 4.5f, 0f, -6f));
        Snowman(new Vector3(halfW + 4f, 0f, 22f), 1f, 160f);
        Snowman(new Vector3(-halfW - 5f, 0f, 26f), 0.8f, 200f);
        Skis(new Vector3(-halfW - 8f, 0f, -2f));
        Skis(new Vector3(-halfW - 6.5f, 0f, -1.2f));
        BuildPines(halfW);
    }

    // ---------------- Zemin + tepeler ----------------

    // Karlı tepeler (elipsoid): hem çizilir hem de süslerin zemin yüksekliği buradan bulunur.
    readonly List<Vector3> hillC = new List<Vector3>(), hillS = new List<Vector3>();

    void Hill(string name, Vector3 c, Vector3 size, Color color)
    {
        hillC.Add(c);
        hillS.Add(size);
        Blob(name, c, size, color);
    }

    void BuildPlateau(float halfW)
    {
        // Pistin hemen altında kalan, iki yana ve arkaya taşan karlı zirve.
        Hill("Zirve", new Vector3(0f, -12f, -6f), new Vector3(170f, 23f, 130f), Snow);
        Hill("SagOmuz", new Vector3(halfW + 30f, -11f, 22f), new Vector3(70f, 22f, 110f), Snow);
        Hill("SolOmuz", new Vector3(-halfW - 30f, -11f, 22f), new Vector3(70f, 22f, 110f), Snow);
        Hill("ArkaSirt", new Vector3(0f, -9f, -48f), new Vector3(120f, 20f, 50f), SnowShade);
        // duvarların hemen dışında, pist hizasında karlı setler (süsler bunların üstüne oturur)
        foreach (int s in new[] { -1, 1 })
            Hill("Set", new Vector3(s * (halfW + 7f), -1.6f, 14f), new Vector3(16f, 4.2f, 84f), Snow);
        // pist kenarlarında kar setleri (duvarın dışında)
        for (float z = -4f; z < 44f; z += 7f)
            foreach (int s in new[] { -1, 1 })
                Blob("KarSet", new Vector3(s * (halfW + 2.2f), Ground(z) - 0.2f, z + R(-1f, 1f)),
                     new Vector3(R(3f, 4.5f), R(1.8f, 2.6f), R(6f, 8f)), Snow);
    }

    void BuildSummits()
    {
        // Kartaltepe: arkada kayalık zirveler, tepelerinde kar
        Peak(new Vector3(-30f, -6f, -78f), 24f, 34f, 1);
        Peak(new Vector3(8f, -6f, -96f), 30f, 46f, 2);
        Peak(new Vector3(44f, -6f, -74f), 20f, 28f, 3);
        Peak(new Vector3(-68f, -10f, -40f), 22f, 26f, 4);
        Peak(new Vector3(76f, -10f, -36f), 22f, 30f, 5);
    }

    void Peak(Vector3 pos, float radius, float height, int seed)
    {
        var rock = Cone("Kaya", pos, radius, height, 7, 0.22f, seed, Rock);
        var cap = Cone("KarTepe", pos + Vector3.up * height * 0.52f, radius * 0.52f, height * 0.5f, 7, 0.16f, seed + 10, Snow);
        cap.transform.localPosition += Vector3.up * 0.3f;
        var dark = Cone("KayaGolge", pos + new Vector3(radius * 0.25f, 0f, radius * 0.2f), radius * 0.6f, height * 0.55f, 6, 0.3f, seed + 20, RockDark);
    }

    // ---------------- Dağ evi ----------------

    void BuildChalet(Vector3 at)
    {
        Hill("EvKari", new Vector3(at.x, -2.4f, at.z), new Vector3(20f, 5f, 18f), Snow);
        at.y = SpotY(at.x, at.z) + 0.1f;
        var house = Group("DagEvi", at, 90f); // yüzü piste dönük
        Part(house, PrimitiveType.Cube, new Vector3(0f, 2.2f, 0f), new Vector3(9f, 4.4f, 7f), Wood);
        // kütük çizgileri
        for (int i = 0; i < 5; i++)
            Part(house, PrimitiveType.Cube, new Vector3(0f, 0.5f + i * 0.9f, 3.52f), new Vector3(9.1f, 0.12f, 0.05f), WoodDark);
        // çatı (iki eğik levha) + üstünde kalın kar
        foreach (int s in new[] { -1, 1 })
        {
            Part(house, PrimitiveType.Cube, new Vector3(s * 2.55f, 5.7f, 0f), new Vector3(5.6f, 0.35f, 8.4f), WoodDark, new Vector3(0f, 0f, -s * 38f));
            Part(house, PrimitiveType.Cube, new Vector3(s * 2.45f, 6.05f, 0f), new Vector3(5.6f, 0.45f, 8.6f), Snow, new Vector3(0f, 0f, -s * 38f));
        }
        // üçgen alınlık
        Part(house, PrimitiveType.Cube, new Vector3(0f, 5.1f, 3.45f), new Vector3(4.6f, 2.6f, 0.15f), Wood, new Vector3(0f, 0f, 45f));
        // kapı, pencereler (sıcak ışık)
        Part(house, PrimitiveType.Cube, new Vector3(0f, 1.3f, 3.53f), new Vector3(1.5f, 2.6f, 0.1f), WoodDark);
        foreach (int s in new[] { -1, 1 })
        {
            var w = Part(house, PrimitiveType.Cube, new Vector3(s * 2.8f, 2.5f, 3.53f), new Vector3(1.5f, 1.2f, 0.1f), Window);
            w.GetComponent<Renderer>().sharedMaterial = Glow(Window);
            Part(house, PrimitiveType.Cube, new Vector3(s * 2.8f, 1.8f, 3.65f), new Vector3(1.8f, 0.18f, 0.35f), Snow);
        }
        // baca + duman
        Part(house, PrimitiveType.Cube, new Vector3(-2.2f, 6.9f, -1.5f), new Vector3(0.9f, 2.2f, 0.9f), RockDark);
        Part(house, PrimitiveType.Cube, new Vector3(-2.2f, 8.05f, -1.5f), new Vector3(1.1f, 0.3f, 1.1f), Snow);
        Smoke(house, new Vector3(-2.2f, 8.4f, -1.5f));
        // yanında odun yığını + bank
        for (int i = 0; i < 6; i++)
            Part(house, PrimitiveType.Cylinder, new Vector3(5.4f, 0.3f + (i / 3) * 0.55f, -2f + (i % 3) * 0.6f), new Vector3(0.5f, 0.9f, 0.5f), Wood, new Vector3(0f, 0f, 90f));
        Part(house, PrimitiveType.Cube, new Vector3(0f, 0.55f, 5.2f), new Vector3(3f, 0.15f, 0.7f), Wood);
    }

    void Smoke(Transform parent, Vector3 local)
    {
        var go = new GameObject("Duman");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = local;
        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(3f, 4.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 1.4f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.8f, 1.4f);
        main.startColor = new Color(0.9f, 0.92f, 0.96f, 0.55f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 60;
        var em = ps.emission;
        em.rateOverTime = 6f;
        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Cone;
        sh.angle = 8f;
        sh.radius = 0.2f;
        sh.rotation = new Vector3(-90f, 0f, 0f);
        var vel = ps.velocityOverLifetime;
        // Not: x/y/z eğrileri aynı modda olmalı (hepsi iki sabit arası) ve modül eğriler kurulduktan sonra açılmalı,
        // yoksa Unity "Particle Velocity curves must all be in the same mode" hatası verir.
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(0.6f, 1.1f); // rüzgâr
        vel.y = new ParticleSystem.MinMaxCurve(0f, 0f);
        vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
        vel.enabled = true;
        var sz = ps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2.2f));
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        go.GetComponent<ParticleSystemRenderer>().sharedMaterial = FxMaterials.Particle;
        ps.Play();
    }

    // ---------------- Başlangıç kapısı ----------------

    void BuildGate(float halfW, float z)
    {
        float y = Ground(z);
        foreach (int s in new[] { -1, 1 })
        {
            var post = Group("KapiDirek", new Vector3(s * (halfW + 1.3f), Mathf.Min(y, SpotY(s * (halfW + 1.3f), z)), z), 0f);
            for (int i = 0; i < 8; i++) // kırmızı-beyaz çizgili direk
                Part(post, PrimitiveType.Cylinder, new Vector3(0f, 0.5f + i, 0f), new Vector3(0.7f, 0.5f, 0.7f), i % 2 == 0 ? Red : Snow);
            Part(post, PrimitiveType.Sphere, new Vector3(0f, 8.3f, 0f), new Vector3(1.1f, 0.6f, 1.1f), Snow);
        }
        // Pankart: arayüzle aynı el çizimi tarz (dünya uzayında tuval)
        var canvasGo = new GameObject("KapiPankart", typeof(RectTransform));
        canvasGo.transform.SetParent(root, false);
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        var rt = (RectTransform)canvasGo.transform;
        float width = (halfW + 1.3f) * 2f * 100f;
        rt.sizeDelta = new Vector2(width, 230f);
        rt.localScale = Vector3.one * 0.01f;
        rt.localPosition = new Vector3(0f, y + 6.9f, z);
        var panel = KisUI.Panel(rt, "Zemin", Red, 60f);
        KisUI.Stretch(panel.rectTransform);
        var t = KisUI.Label(panel.transform, "Yazi", "ULUDAĞ ZİRVE  ·  2543 m", 140, Color.white, TextAnchor.MiddleCenter);
        KisUI.Stretch(t.rectTransform).offsetMin = new Vector2(0f, 8f);
        KisUI.Drop(t, KisUI.A(KisUI.Ink, 0.8f), 0f, -8f);
        KisUI.SnowCap(panel, 120f);
    }

    void BuildSign(Vector3 at)
    {
        at.y = SpotY(at.x, at.z);
        var sign = Group("Tabela", at, 30f);
        Part(sign, PrimitiveType.Cylinder, new Vector3(0f, 1.6f, 0f), new Vector3(0.22f, 1.6f, 0.22f), WoodDark);
        Board(sign, new Vector3(0.9f, 2.7f, 0f), -6f, "Kartaltepe 2543 m", KisUI.Hex("F2B950"));
        Board(sign, new Vector3(-0.9f, 2.0f, 0f), 5f, "Köy  ↓", Snow);
    }

    void Board(Transform parent, Vector3 local, float tilt, string text, Color color)
    {
        var go = new GameObject("Levha", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        var rt = (RectTransform)go.transform;
        rt.sizeDelta = new Vector2(330f, 70f);
        rt.localScale = Vector3.one * 0.01f;
        rt.localPosition = local;
        rt.localEulerAngles = new Vector3(0f, 0f, tilt);
        var p = KisUI.Panel(rt, "Zemin", color, 24f);
        KisUI.Stretch(p.rectTransform);
        var t = KisUI.Label(p.transform, "Yazi", text, 38, KisUI.Navy, TextAnchor.MiddleCenter);
        KisUI.Stretch(t.rectTransform);
    }

    // ---------------- Bayraklar ----------------

    void BuildWallFlags(float halfW)
    {
        Color[] cols = { Red, new Color(0.25f, 0.5f, 0.95f), KisUI.Hex("F2B950"), new Color(0.3f, 0.75f, 0.4f) };
        int k = 0;
        for (float z = 2f; z <= 42f; z += 5f)
            foreach (int s in new[] { -1, 1 })
            {
                var pole = Group("Bayrak", new Vector3(s * (halfW + 0.3f), Ground(z) + 2.2f, z), 0f);
                Part(pole, PrimitiveType.Cylinder, new Vector3(0f, 1.6f, 0f), new Vector3(0.09f, 1.6f, 0.09f), Steel);
                var pivot = new GameObject("Kumas").transform;
                pivot.SetParent(pole, false);
                pivot.localPosition = new Vector3(0f, 2.75f, 0f);
                Part(pivot, PrimitiveType.Cube, new Vector3(0f, 0f, 0.6f), new Vector3(0.04f, 0.7f, 1.15f), cols[k++ % cols.Length]);
                flags.Add(pivot);
                flagPhase.Add(R(0f, 6f));
            }
    }

    // ---------------- Teleferik ----------------

    void BuildLift(float halfW)
    {
        // Üst istasyon: pistin sağında, başlangıcın biraz gerisinde
        float off = halfW + 18f;
        Hill("IstasyonKari", new Vector3(off, -2.6f, -8f), new Vector3(18f, 5f, 16f), Snow);
        Vector3 st = new Vector3(off, SpotY(off, -8f) + 0.1f, -8f);
        var station = Group("TeleferikIstasyon", st, 0f);
        Part(station, PrimitiveType.Cube, new Vector3(0f, 1.5f, 0f), new Vector3(9f, 3f, 8f), new Color(0.88f, 0.9f, 0.94f));
        Part(station, PrimitiveType.Cube, new Vector3(0f, 1.6f, 4.02f), new Vector3(7f, 1.2f, 0.1f), Window).GetComponent<Renderer>().sharedMaterial = Glow(Window);
        Part(station, PrimitiveType.Cube, new Vector3(0f, 3.25f, 0f), new Vector3(10f, 0.5f, 9f), Red);
        Part(station, PrimitiveType.Cube, new Vector3(0f, 3.65f, 0f), new Vector3(10.2f, 0.4f, 9.2f), Snow);
        foreach (int s in new[] { -1, 1 })
            Part(station, PrimitiveType.Cube, new Vector3(s * 2.2f, 6f, 4.5f), new Vector3(0.5f, 6f, 0.5f), Steel);
        Part(station, PrimitiveType.Cube, new Vector3(0f, 9f, 4.5f), new Vector3(5.4f, 0.5f, 0.6f), Steel);
        var wheelGo = Part(station, PrimitiveType.Cylinder, new Vector3(0f, 9.4f, 6f), new Vector3(4.4f, 0.12f, 4.4f), RockDark);
        bullWheel = wheelGo.transform;
        Part(station, PrimitiveType.Cube, new Vector3(0f, 3.2f, -4.3f), new Vector3(3f, 0.9f, 0.15f), Red);
        StationLabel(station);

        // Hat: istasyondan pist boyunca aşağı (pistin sağ yanından, virajı izler)
        Vector3 top = root.TransformPoint(new Vector3(off, st.y + 9.4f, -2f));
        var ups = new List<Vector3> { top + root.right * -2.1f };
        var downs = new List<Vector3> { top + root.right * 2.1f };
        // Hat bütün pist boyunca, yolun tam ortasının üstünden geçer: iki yanda birer ayak, üstte pisti aşan
        // kiriş (kapı gibi). Bir hat yukarı çıkar, öbürü aşağı iner; kabinler önümüzden üstümüze doğru gelir.
        // Sarkaç çerçevelerinin ve ışıklı kemerlerin üstünde kalacak kadar yüksek.
        int n = path.points.Length;
        float maxD = (path.finishDistance > 0f ? path.finishDistance : path.Length) - 25f;
        const float h = 22.5f;        // halatın pistten yüksekliği
        const float gap = 2.6f;       // iki halatın merkezden uzaklığı
        float lastD = 40f;
        for (float d = 40f; d <= maxD; d += 60f)
        {
            int i = Mathf.Clamp(Mathf.RoundToInt(d / path.step), 0, n - 1);
            Vector3 right = path.rights[i];
            float w = path.widths[i] * 0.5f + 2f;
            Vector3 c = path.points[i];
            float topY = c.y + h;
            // Kirişin geçeceği yerde bir yapı varsa bu direği atla
            if (Physics.CheckSphere(new Vector3(c.x, topY, c.z), 3f, ~0, QueryTriggerInteraction.Ignore)) continue;
            var pylon = new GameObject("TeleferikDirek").transform;
            pylon.SetParent(root, true);
            pylon.position = new Vector3(c.x, topY, c.z);
            pylon.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(path.points[Mathf.Min(i + 1, n - 1)] - c, Vector3.up), Vector3.up);
            // Ayaklar: yere kadar (uçurum kenarında aşağı iner)
            foreach (int s in new[] { -1, 1 })
            {
                Vector3 legTop = c + right * s * w + Vector3.up * h;
                float groundY = c.y - 30f;
                if (Physics.Raycast(legTop + Vector3.down, Vector3.down, out RaycastHit hit, 60f, ~0, QueryTriggerInteraction.Ignore))
                    groundY = hit.point.y;
                float ph = legTop.y - groundY;
                Part(pylon, PrimitiveType.Cube, new Vector3(s * w, -ph * 0.5f, 0f), new Vector3(0.6f, ph, 0.6f), Steel);
                Part(pylon, PrimitiveType.Cube, new Vector3(s * (w - 1.3f), -1.3f, 0f), new Vector3(0.18f, 3.4f, 0.18f), Steel, new Vector3(0f, 0f, s * 45f)); // payanda
                Part(pylon, PrimitiveType.Sphere, new Vector3(s * w, -ph, 0f), new Vector3(3f, 1.6f, 3f), Snow);
            }
            Part(pylon, PrimitiveType.Cube, new Vector3(0f, 0.2f, 0f), new Vector3(w * 2f + 0.6f, 0.45f, 0.5f), Steel);   // pisti aşan kiriş
            Part(pylon, PrimitiveType.Cube, new Vector3(0f, 0.5f, 0f), new Vector3(w * 2f + 0.7f, 0.15f, 0.6f), Snow);
            foreach (int s in new[] { -1, 1 })   // halat makaraları
                Part(pylon, PrimitiveType.Cylinder, new Vector3(s * gap, -0.1f, 0f), new Vector3(0.5f, 0.12f, 0.5f), RockDark, new Vector3(0f, 0f, 90f));
            ups.Add(c + Vector3.up * h - right * gap);
            downs.Add(c + Vector3.up * h + right * gap);
            lastD = d;
        }
        BuildBottomStation(lastD);
        cableUp = Sag(ups);
        cableDown = Sag(downs);
        Cable("Halat1", cableUp);
        Cable("Halat2", cableDown);
        upLen = Lengths(cableUp);
        downLen = Lengths(cableDown);

        // Kırmızı kabinler, iki hatta eşit aralıklı
        float spacing = 46f;
        for (float u = 6f; u < upLen[upLen.Length - 1]; u += spacing) AddCabin(u, true);
        for (float u = 22f; u < downLen[downLen.Length - 1]; u += spacing) AddCabin(u, false);
    }

    /// <summary>Hattın alt ucunda kabinlerin döndüğü küçük istasyon (pistin sağında, son direğin dibinde).</summary>
    void BuildBottomStation(float d)
    {
        int n = path.points.Length;
        int i = Mathf.Clamp(Mathf.RoundToInt(d / path.step), 0, n - 1);
        Vector3 right = path.rights[i];
        Vector3 c = path.points[i];
        Vector3 b = c + right * (path.widths[i] * 0.5f + 9f);
        float y = c.y - 0.4f;
        if (Physics.Raycast(b + Vector3.up * 20f, Vector3.down, out RaycastHit hit, 60f, ~0, QueryTriggerInteraction.Ignore)) y = hit.point.y;
        var st = new GameObject("TeleferikAltIstasyon").transform;
        st.SetParent(root, true);
        st.position = new Vector3(b.x, y, b.z);
        st.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(path.points[Mathf.Min(i + 1, n - 1)] - c, Vector3.up), Vector3.up);
        Part(st, PrimitiveType.Cube, new Vector3(0f, 2f, 0f), new Vector3(8f, 4f, 9f), new Color(0.88f, 0.9f, 0.94f));
        Part(st, PrimitiveType.Cube, new Vector3(-4.02f, 2.2f, 0f), new Vector3(0.1f, 1.3f, 7f), Window).GetComponent<Renderer>().sharedMaterial = Glow(Window);
        Part(st, PrimitiveType.Cube, new Vector3(0f, 4.25f, 0f), new Vector3(9f, 0.5f, 10f), Red);
        Part(st, PrimitiveType.Cube, new Vector3(0f, 4.65f, 0f), new Vector3(9.2f, 0.4f, 10.2f), Snow);
    }

    void StationLabel(Transform station)
    {
        var go = new GameObject("IstasyonYazi", typeof(RectTransform));
        go.transform.SetParent(station, false);
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        var rt = (RectTransform)go.transform;
        rt.sizeDelta = new Vector2(420f, 80f);
        rt.localScale = Vector3.one * 0.01f;
        rt.localPosition = new Vector3(0f, 3.25f, 4.6f);
        rt.localEulerAngles = new Vector3(0f, 180f, 0f);
        var t = KisUI.Label(rt, "Yazi", "TELEFERİK", 62, Color.white, TextAnchor.MiddleCenter);
        KisUI.Stretch(t.rectTransform);
    }

    static Vector3[] Sag(List<Vector3> pts)
    {
        var outp = new List<Vector3>();
        for (int i = 0; i < pts.Count - 1; i++)
        {
            Vector3 a = pts[i], b = pts[i + 1];
            float len = Vector3.Distance(a, b);
            for (int k = 0; k < 10; k++)
            {
                float t = k / 10f;
                outp.Add(Vector3.Lerp(a, b, t) + Vector3.down * Mathf.Sin(t * Mathf.PI) * len * 0.035f);
            }
        }
        outp.Add(pts[pts.Count - 1]);
        return outp.ToArray();
    }

    static float[] Lengths(Vector3[] pts)
    {
        var l = new float[pts.Length];
        for (int i = 1; i < pts.Length; i++) l[i] = l[i - 1] + Vector3.Distance(pts[i - 1], pts[i]);
        return l;
    }

    static Vector3 Along(Vector3[] pts, float[] len, float u, out Vector3 dir)
    {
        u = Mathf.Clamp(u, 0f, len[len.Length - 1]);
        int i = 1;
        while (i < len.Length - 1 && len[i] < u) i++;
        float t = Mathf.InverseLerp(len[i - 1], len[i], u);
        dir = (pts[i] - pts[i - 1]).normalized;
        return Vector3.Lerp(pts[i - 1], pts[i], t);
    }

    void Cable(string name, Vector3[] pts)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.positionCount = pts.Length;
        lr.SetPositions(pts);
        lr.widthMultiplier = 0.09f;
        lr.sharedMaterial = M(new Color(0.15f, 0.16f, 0.2f));
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    static readonly Color CabinDark = new Color(0.16f, 0.17f, 0.2f);
    static readonly Color CabinWarm = new Color(1f, 0.86f, 0.6f);
    readonly List<Transform> cabinBodies = new List<Transform>();

    /// <summary>
    /// Gerçek gondol gibi kabin: halatta tekerlekli tutamak, ondan inen askı kolu, yuvarlak köşeli gövde,
    /// her yanı cam (içi sıcak ışıklı), kubbe çatı, beyaz şerit. Gövde askıda hafifçe sallanır.
    /// Parçalar malzemeye göre birleştirilir (kabin başına birkaç çizim).
    /// </summary>
    void AddCabin(float u, bool up)
    {
        var cab = new GameObject("Kabin").transform;
        cab.SetParent(root, true);

        // Halat üstündeki tutamak + iki makara
        Part(cab, PrimitiveType.Cube, new Vector3(0f, 0.02f, 0f), new Vector3(0.3f, 0.3f, 1.1f), CabinDark);
        foreach (float z in new[] { -0.36f, 0.36f })
            Part(cab, PrimitiveType.Cylinder, new Vector3(0f, 0.2f, z), new Vector3(0.34f, 0.07f, 0.34f), Steel, new Vector3(0f, 0f, 90f));

        // Sallanan kısım: askı + gövde
        var body = new GameObject("Govde").transform;
        body.SetParent(cab, false);
        Part(body, PrimitiveType.Cube, new Vector3(0f, -0.75f, 0f), new Vector3(0.11f, 1.5f, 0.11f), CabinDark);                       // askı kolu
        Part(body, PrimitiveType.Cube, new Vector3(0f, -1.55f, 0.18f), new Vector3(0.11f, 0.11f, 0.5f), CabinDark, new Vector3(-35f, 0f, 0f));
        Part(body, PrimitiveType.Cube, new Vector3(0f, -1.78f, 0f), new Vector3(0.1f, 0.1f, 1.5f), CabinDark);                          // çatı boyunduruğu

        // Kubbe çatı + kar
        Part(body, PrimitiveType.Sphere, new Vector3(0f, -2.05f, 0f), new Vector3(2.05f, 0.55f, 2.25f), Red, default, 0.45f);
        Part(body, PrimitiveType.Sphere, new Vector3(0f, -1.92f, 0f), new Vector3(1.6f, 0.32f, 1.8f), Snow);

        // Cam bandı (içi sıcak ışık) ve dikmeler
        Part(body, PrimitiveType.Cube, new Vector3(0f, -2.62f, 0f), new Vector3(1.78f, 0.86f, 1.98f), CabinWarm).GetComponent<Renderer>().sharedMaterial = Glow(CabinWarm);
        foreach (int sx in new[] { -1, 1 })
            foreach (int sz in new[] { -1, 1 })   // yuvarlak köşeler
                Part(body, PrimitiveType.Cylinder, new Vector3(sx * 0.8f, -2.92f, sz * 0.9f), new Vector3(0.32f, 0.82f, 0.32f), Red, default, 0.45f);
        foreach (int s in new[] { -1, 1 })
        {
            Part(body, PrimitiveType.Cube, new Vector3(s * 0.9f, -2.62f, 0f), new Vector3(0.05f, 0.88f, 0.08f), CabinDark);   // yan dikme
            Part(body, PrimitiveType.Cube, new Vector3(0f, -2.62f, s * 1f), new Vector3(0.08f, 0.88f, 0.05f), CabinDark);     // ön/arka dikme
        }

        // Alt gövde, beyaz şerit, yuvarlak taban, kapı çizgisi
        Part(body, PrimitiveType.Cube, new Vector3(0f, -3.38f, 0f), new Vector3(1.82f, 0.66f, 2.02f), Red, default, 0.45f);
        Part(body, PrimitiveType.Cube, new Vector3(0f, -3.07f, 0f), new Vector3(1.86f, 0.1f, 2.06f), Snow);
        Part(body, PrimitiveType.Sphere, new Vector3(0f, -3.72f, 0f), new Vector3(1.85f, 0.36f, 2.05f), CabinDark);
        Part(body, PrimitiveType.Cube, new Vector3(0.92f, -3.0f, 0f), new Vector3(0.02f, 1.5f, 0.04f), CabinDark);

        CombineChildren(body);
        CombineChildren(cab);
        cabins.Add(cab);
        cabinBodies.Add(body);
        cabinU.Add(u);
        cabinOnUp.Add(up);
    }

    /// <summary>Bir objenin doğrudan çocuğu olan basit parçaları malzemeye göre tek mesh'te birleştirir.</summary>
    void CombineChildren(Transform t)
    {
        var groups = new Dictionary<Material, List<CombineInstance>>();
        var toRemove = new List<GameObject>();
        Matrix4x4 inv = t.worldToLocalMatrix;
        foreach (Transform ch in t)
        {
            if (ch.childCount > 0) continue;
            var mf = ch.GetComponent<MeshFilter>();
            var mr = ch.GetComponent<MeshRenderer>();
            if (!mf || !mr || !mf.sharedMesh) continue;
            if (!groups.TryGetValue(mr.sharedMaterial, out var l)) groups[mr.sharedMaterial] = l = new List<CombineInstance>();
            l.Add(new CombineInstance { mesh = mf.sharedMesh, transform = inv * ch.localToWorldMatrix });
            toRemove.Add(ch.gameObject);
        }
        foreach (var go in toRemove) Destroy(go);
        foreach (var kv in groups)
        {
            var mesh = new Mesh { name = "KabinParca" };
            mesh.CombineMeshes(kv.Value.ToArray(), true, true);
            var go = new GameObject("Parca");
            go.transform.SetParent(t, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = kv.Key;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    // ---------------- Küçük süsler ----------------

    void Snowman(Vector3 at, float s, float yaw)
    {
        at.y = SpotY(at.x, at.z);
        var g = Group("KardanAdam", at, yaw);
        Part(g, PrimitiveType.Sphere, new Vector3(0f, 0.8f * s, 0f), Vector3.one * 1.6f * s, Snow);
        Part(g, PrimitiveType.Sphere, new Vector3(0f, 2.0f * s, 0f), Vector3.one * 1.15f * s, Snow);
        Part(g, PrimitiveType.Sphere, new Vector3(0f, 2.95f * s, 0f), Vector3.one * 0.8f * s, Snow);
        var nose = Cone("Havuc", Vector3.zero, 0.09f * s, 0.5f * s, 6, 0f, 1, new Color(0.95f, 0.5f, 0.15f));
        nose.transform.SetParent(g, false);
        nose.transform.localPosition = new Vector3(0f, 2.95f * s, 0.38f * s);
        nose.transform.localEulerAngles = new Vector3(90f, 0f, 0f);
        foreach (int side in new[] { -1, 1 })
            Part(g, PrimitiveType.Sphere, new Vector3(side * 0.14f * s, 3.08f * s, 0.34f * s), Vector3.one * 0.09f * s, KisUI.Ink);
        Part(g, PrimitiveType.Cylinder, new Vector3(0f, 2.45f * s, 0f), new Vector3(0.95f * s, 0.12f * s, 0.95f * s), Red); // atkı
        Part(g, PrimitiveType.Cylinder, new Vector3(0f, 3.45f * s, 0f), new Vector3(0.6f * s, 0.25f * s, 0.6f * s), KisUI.Ink); // şapka
    }

    void Skis(Vector3 at)
    {
        at.y = SpotY(at.x, at.z);
        var g = Group("Kayaklar", at, R(-20f, 20f));
        Color c = rng.NextDouble() < 0.5 ? new Color(0.95f, 0.75f, 0.2f) : new Color(0.25f, 0.55f, 0.95f);
        Part(g, PrimitiveType.Cube, new Vector3(-0.15f, 1f, 0f), new Vector3(0.12f, 2f, 0.03f), c, new Vector3(0f, 0f, 6f));
        Part(g, PrimitiveType.Cube, new Vector3(0.15f, 1f, 0f), new Vector3(0.12f, 2f, 0.03f), c, new Vector3(0f, 0f, -4f));
        Part(g, PrimitiveType.Cylinder, new Vector3(0.55f, 0.8f, 0.2f), new Vector3(0.04f, 0.8f, 0.04f), Steel, new Vector3(8f, 0f, -10f));
        Part(g, PrimitiveType.Cylinder, new Vector3(0.75f, 0.8f, 0.1f), new Vector3(0.04f, 0.8f, 0.04f), Steel, new Vector3(-6f, 0f, -14f));
    }

    void BuildPines(float halfW)
    {
        var spots = new List<Vector2>();
        int tries = 0;
        while (spots.Count < 34 && tries++ < 400)
        {
            float side = rng.NextDouble() < 0.5 ? -1f : 1f;
            float x = side * R(halfW + 7f, halfW + 60f);
            float z = R(-55f, 46f);
            if (side < 0 && Mathf.Abs(x + halfW + 14f) < 9f && Mathf.Abs(z - 6f) < 9f) continue; // dağ evi
            if (side > 0 && Mathf.Abs(x - (halfW + 18f)) < 8f && z < 2f && z > -16f) continue;      // istasyon
            if (side > 0 && Mathf.Abs(x - (halfW + 18f)) < 4f) continue;                            // teleferik hattı
            bool clash = false;
            foreach (var p in spots) if ((p - new Vector2(x, z)).sqrMagnitude < 25f) { clash = true; break; }
            if (clash) continue;
            spots.Add(new Vector2(x, z));
        }
        int k = 0;
        foreach (var p in spots)
        {
            float y = PlateauHeight(p.x, p.y);
            if (y < -30f) continue;   // karlı zeminin dışında kalanı dikme
            PineTree(new Vector3(p.x, y, p.y), R(0.8f, 1.5f), k++);
        }
    }

    /// <summary>Karlı tepelerin (x,z) noktasındaki yüzey yüksekliği; hiçbirinin üstünde değilse -999.</summary>
    float PlateauHeight(float x, float z)
    {
        float best = -999f;
        for (int i = 0; i < hillC.Count; i++) best = Mathf.Max(best, Ellipsoid(x, z, hillC[i], hillS[i]));
        return best - 0.25f;
    }

    /// <summary>Süsün oturacağı yükseklik: karın üstü (pistin yanında pist hizasından aşağı inmez).</summary>
    float SpotY(float x, float z) => PlateauHeight(x, z);

    static float Ellipsoid(float x, float z, Vector3 c, Vector3 size)
    {
        float dx = (x - c.x) / (size.x * 0.5f), dz = (z - c.z) / (size.z * 0.5f);
        float q = 1f - dx * dx - dz * dz;
        return q <= 0f ? -999f : c.y + size.y * 0.5f * Mathf.Sqrt(q);
    }

    void PineTree(Vector3 at, float s, int seed)
    {
        var g = Group("Cam", at, R(0f, 360f));
        Part(g, PrimitiveType.Cylinder, new Vector3(0f, 0.6f * s, 0f), new Vector3(0.45f * s, 0.6f * s, 0.45f * s), WoodDark);
        for (int t = 0; t < 3; t++)
        {
            float r = (2.3f - t * 0.55f) * s, y = (1f + t * 1.35f) * s;
            var cone = Cone("Yaprak", Vector3.zero, r, 2.4f * s, 8, 0.08f, seed * 3 + t, t % 2 == 0 ? Pine : PineDark);
            cone.transform.SetParent(g, false);
            cone.transform.localPosition = new Vector3(0f, y, 0f);
            var snowCone = Cone("Kar", Vector3.zero, r * 0.55f, 1.1f * s, 8, 0.05f, seed * 3 + t + 50, Snow);
            snowCone.transform.SetParent(g, false);
            snowCone.transform.localPosition = new Vector3(0f, y + 1.35f * s, 0f);
        }
    }

    // ---------------- Animasyon ----------------

    void Update()
    {
        float t = Time.time;
        for (int i = 0; i < flags.Count; i++)
            if (flags[i]) flags[i].localEulerAngles = new Vector3(0f, Mathf.Sin(t * 2.3f + flagPhase[i]) * 18f + 10f, 0f);

        if (bullWheel) bullWheel.localEulerAngles = new Vector3(0f, t * 25f, 0f);
        if (cableUp == null) return;
        float speed = 4f * Time.deltaTime;
        float upEnd = upLen[upLen.Length - 1], downEnd = downLen[downLen.Length - 1];
        for (int i = 0; i < cabins.Count; i++)
        {
            float u = cabinU[i];
            bool onUp = cabinOnUp[i];
            // yukarı hatta istasyona doğru (u azalır), aşağı hatta istasyondan uzağa (u artar)
            if (onUp) { u -= speed; if (u <= 0f) { onUp = false; u = 0f; } }
            else { u += speed; if (u >= downEnd) { onUp = true; u = upEnd; } }
            cabinU[i] = u;
            cabinOnUp[i] = onUp;
            Vector3 dir;
            Vector3 pos = onUp ? Along(cableUp, upLen, u, out dir) : Along(cableDown, downLen, u, out dir);
            dir.y = 0f;
            cabins[i].SetPositionAndRotation(pos, dir.sqrMagnitude > 0.001f ? Quaternion.LookRotation(dir) : cabins[i].rotation);
            // Askıda hafif sallanma (rüzgârda biraz daha)
            if (i < cabinBodies.Count && cabinBodies[i])
            {
                float wind = 1f + SnowStorm.Intensity * 2.5f;
                cabinBodies[i].localRotation = Quaternion.Euler(Mathf.Sin(t * 1.1f + i * 1.7f) * 2.2f * wind, 0f,
                                                                Mathf.Sin(t * 0.8f + i * 2.3f) * 3.2f * wind);
            }
        }
    }

    // ---------------- Yardımcılar ----------------

    float R(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());

    Transform Group(string name, Vector3 local, float yaw)
    {
        var g = new GameObject(name).transform;
        g.SetParent(root, false);
        g.localPosition = local;
        g.localRotation = Quaternion.Euler(0f, yaw, 0f);
        return g;
    }

    GameObject Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 scale, Color color,
                    Vector3 euler = default, float smooth = 0.15f)
    {
        var go = GameObject.CreatePrimitive(type);
        var col = go.GetComponent<Collider>();
        if (col) Destroy(col);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = local;
        go.transform.localEulerAngles = euler;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = M(color, smooth);
        return go;
    }

    void Blob(string name, Vector3 local, Vector3 size, Color color, bool world = false)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(go.GetComponent<Collider>());
        go.name = name;
        go.transform.SetParent(root, false);
        if (world) go.transform.position = local; else go.transform.localPosition = local;
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = M(color, 0.2f);
    }

    /// <summary>Alçak poligonlu, hafif düzensiz koni (kaya, çam, havuç).</summary>
    GameObject Cone(string name, Vector3 local, float radius, float height, int sides, float jitter, int seed, Color color)
    {
        var r = new System.Random(seed);
        var verts = new List<Vector3>();
        var tris = new List<int>();
        Vector3 apex = new Vector3((float)(r.NextDouble() - 0.5) * radius * jitter, height, (float)(r.NextDouble() - 0.5) * radius * jitter);
        var ring = new Vector3[sides];
        for (int i = 0; i < sides; i++)
        {
            float a = i * Mathf.PI * 2f / sides;
            float rr = radius * (1f + (float)(r.NextDouble() - 0.5) * jitter * 2f);
            ring[i] = new Vector3(Mathf.Cos(a) * rr, 0f, Mathf.Sin(a) * rr);
        }
        for (int i = 0; i < sides; i++) // düz gölgeli yan yüzler
        {
            Vector3 a = ring[i], b = ring[(i + 1) % sides];
            int v = verts.Count;
            verts.Add(a); verts.Add(apex); verts.Add(b);
            tris.Add(v); tris.Add(v + 1); tris.Add(v + 2);
        }
        var mesh = new Mesh { name = name };
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        var go = new GameObject(name);
        go.transform.SetParent(root, false);
        go.transform.localPosition = local;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = TwoSided(color);
        return go;
    }

    readonly Dictionary<Color, Material> twoSided = new Dictionary<Color, Material>();

    Material TwoSided(Color c)
    {
        if (twoSided.TryGetValue(c, out var m)) return m;
        m = new Material(M(c, 0.1f));
        if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
        twoSided[c] = m;
        return m;
    }
}
