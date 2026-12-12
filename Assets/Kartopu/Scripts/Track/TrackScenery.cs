using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Pistin manzarası: "Uludağ'dan iniyoruz" hissi ve yılbaşı panayırı.
/// - İki yanda yükselen karlı dağ yamaçları (kayalık yerler, çam ormanları, ışıklı dağ evleri)
/// - Pistin üstünden geçen renkli ışık dizileri (baston şeker direklerde, sırayla yanıp sönen ampuller)
/// - Belli aralıklarla ışıklı kemerler (tepede yıldız ya da kar tanesi)
/// - Duvarların arkasında Noel pazarı kulübeleri, süslü çam ağaçları, baston şekerler, hediye paketleri, kardan adamlar
/// - Yamaçlarda dönen ışıklı dönme dolaplar
/// Sahneye bir şey eklemek gerekmez: pisti (TrackPath) olan sahne açılınca kendiliğinden kurulur.
/// Sadece görüntüdür: çarpışma yok, oynanışa dokunmaz.
/// </summary>
public class TrackScenery : MonoBehaviour
{
    public static bool Enabled = true;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, m) => TryBuild();
        TryBuild();
    }

    static void TryBuild()
    {
        if (!Enabled || GameObject.Find("PistManzarasi")) return;
        var path = FindFirstObjectByType<TrackPath>();
        if (!path || path.points == null || path.points.Length < 40) return;
        new GameObject("PistManzarasi").AddComponent<TrackScenery>().Build(path);
    }

    // ---------------- Durum ----------------

    TrackPath path;
    float finishD;
    System.Random rng = new System.Random(1225);
    float R(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());

    // Pistin kaba çizgisi (en yakın nokta aramaları için)
    Vector3[] cp;
    float[] cw;

    // Süs konmayacak yerler (pist boyunca, m)
    readonly List<Vector2> skip = new List<Vector2>();

    // Animasyon
    Material[] chase;
    Color[] chaseColors;
    class Wheel { public Transform rim; public Transform[] cabins; }
    readonly List<Wheel> wheels = new List<Wheel>();

    readonly List<Object> owned = new List<Object>();

    void OnDestroy()
    {
        foreach (var o in owned) if (o) Destroy(o);
    }

    void Build(TrackPath p)
    {
        path = p;
        finishD = path.finishDistance > 0f ? path.finishDistance : path.Length;
        BuildCoarse();
        BuildMaterials();
        CollectSkipZones();
        ChooseWheelSpots();
        BuildSlopes();
        BuildFair();
        BuildWheels();
    }

    // ---------------- Pist yardımcıları ----------------

    int Idx(float d) => Mathf.Clamp(Mathf.RoundToInt(d / path.step), 0, path.points.Length - 1);

    void BuildCoarse()
    {
        var pts = new List<Vector3>(); var ws = new List<float>();
        for (int i = 0; i < path.points.Length; i += 5) { pts.Add(path.points[i]); ws.Add(path.widths[i] * 0.5f); }
        pts.Add(path.points[path.points.Length - 1]); ws.Add(path.widths[path.widths.Length - 1] * 0.5f);
        cp = pts.ToArray(); cw = ws.ToArray();
    }

    /// <summary>Yatayda pist merkez çizgisine en yakın nokta: uzaklık, oradaki pist yüksekliği ve yarı genişliği.</summary>
    void Nearest(Vector3 v, out float dist, out float y, out float halfW) => Nearest(v, out dist, out y, out halfW, out _);

    /// <summary>side: nokta pistin sağındaysa +1, solundaysa -1.</summary>
    void Nearest(Vector3 v, out float dist, out float y, out float halfW, out float side)
    {
        float best = float.MaxValue; y = v.y; halfW = 15f; side = 1f;
        for (int i = 0; i < cp.Length - 1; i++)
        {
            Vector3 a = cp[i], b = cp[i + 1];
            float abx = b.x - a.x, abz = b.z - a.z;
            float len2 = abx * abx + abz * abz;
            float t = len2 > 1e-4f ? Mathf.Clamp01(((v.x - a.x) * abx + (v.z - a.z) * abz) / len2) : 0f;
            float px = a.x + abx * t - v.x, pz = a.z + abz * t - v.z;
            float d2 = px * px + pz * pz;
            if (d2 < best)
            {
                best = d2;
                y = Mathf.Lerp(a.y, b.y, t);
                halfW = Mathf.Lerp(cw[i], cw[i + 1], t);
                side = -px * abz + pz * abx >= 0f ? 1f : -1f;
            }
        }
        dist = Mathf.Sqrt(best);
    }

    /// <summary>Bu yanda kar duvarı var mı (yoksa uçurum: oraya süs ve zemin konmaz).</summary>
    bool WallAt(int i, int side)
    {
        Vector3 c = path.points[i];
        Vector3 top = c + path.rights[i] * side * (path.widths[i] * 0.5f + 0.3f) + Vector3.up * 6f;
        if (!Physics.Raycast(top, Vector3.down, out RaycastHit hit, 9f, ~0, QueryTriggerInteraction.Ignore)) return false;
        float h = hit.point.y - c.y;
        return h > 1.2f && h < 12f;
    }

    /// <summary>Pistin üstü kapalı mı (tünel, üst yol, sarkaç çerçevesi...).</summary>
    bool Covered(int i, float height)
    {
        Vector3 c = path.points[i];
        float hw = path.widths[i] * 0.5f;
        foreach (float f in new[] { -0.6f, -0.2f, 0.2f, 0.6f })
            if (Physics.Raycast(c + path.rights[i] * hw * f + Vector3.up * 0.6f, Vector3.up, height, ~0, QueryTriggerInteraction.Ignore))
                return true;
        return false;
    }

    void CollectSkipZones()
    {
        skip.Add(new Vector2(-100f, 45f));                       // başlangıç alanı (Uludağ zirve kapısı)
        skip.Add(new Vector2(finishD - 18f, finishD + 18f));     // bitiş kapısı
        foreach (var pd in FindObjectsByType<Pendulum>(FindObjectsSortMode.None))
        {
            float d = path.Progress(pd.transform.position);
            skip.Add(new Vector2(d - 14f, d + 14f));
        }
    }

    bool Skipped(float d)
    {
        foreach (var z in skip) if (d >= z.x && d <= z.y) return true;
        return false;
    }

    // ---------------- Malzemeler ----------------

    static Shader lit;
    readonly Dictionary<Color, Material> mats = new Dictionary<Color, Material>();

    Material M(Color c, float smooth = 0.2f)
    {
        if (mats.TryGetValue(c, out var m)) return m;
        if (!lit) lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        m = new Material(lit) { color = c, name = "Manzara" };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        mats[c] = m;
        owned.Add(m);
        return m;
    }

    Material Glow(Color c, float power = 3f)
    {
        if (!lit) lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var m = new Material(lit) { color = c, name = "Isik" };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", c * power);
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        owned.Add(m);
        return m;
    }

    static readonly Color Snow = new Color(0.94f, 0.96f, 1f);
    static readonly Color Red = new Color(0.85f, 0.14f, 0.16f);
    static readonly Color White = new Color(0.97f, 0.97f, 0.97f);
    static readonly Color Gold = new Color(1f, 0.76f, 0.25f);
    static readonly Color Pine = new Color(0.13f, 0.36f, 0.26f);
    static readonly Color PineDark = new Color(0.1f, 0.28f, 0.21f);
    static readonly Color Wood = new Color(0.5f, 0.31f, 0.18f);
    static readonly Color WoodDark = new Color(0.32f, 0.2f, 0.12f);
    static readonly Color Steel = new Color(0.5f, 0.53f, 0.6f);
    static readonly Color Wire = new Color(0.12f, 0.12f, 0.15f);
    static readonly Color WarmWindow = new Color(1f, 0.78f, 0.4f);

    Material warmGlow, starGlow, flakeGlow, whiteBulb;

    void BuildMaterials()
    {
        chaseColors = new[] { new Color(1f, 0.25f, 0.25f), new Color(1f, 0.8f, 0.3f), new Color(0.3f, 0.95f, 0.45f), new Color(0.35f, 0.65f, 1f) };
        chase = new Material[chaseColors.Length];
        for (int i = 0; i < chase.Length; i++) chase[i] = Glow(chaseColors[i], 3.2f);
        warmGlow = Glow(WarmWindow, 1.8f);
        starGlow = Glow(new Color(1f, 0.85f, 0.35f), 4f);
        flakeGlow = Glow(new Color(0.7f, 0.88f, 1f), 3.5f);
        whiteBulb = Glow(new Color(1f, 0.95f, 0.85f), 3f);
    }

    // ---------------- Hazır şekiller ----------------

    static Mesh cube, sphere, cylinder;
    static Mesh Prim(PrimitiveType t, ref Mesh cache)
    {
        if (cache) return cache;
        var go = GameObject.CreatePrimitive(t);
        cache = go.GetComponent<MeshFilter>().sharedMesh;
        Destroy(go);
        return cache;
    }
    static Mesh Cube => Prim(PrimitiveType.Cube, ref cube);
    static Mesh Sphere => Prim(PrimitiveType.Sphere, ref sphere);
    static Mesh Cylinder => Prim(PrimitiveType.Cylinder, ref cylinder);

    Mesh coneMesh, starMesh;

    /// <summary>Alçak poligonlu koni (çam katı, baston ucu). Taban y=0, tepe y=1, yarıçap 0.5.</summary>
    Mesh Cone
    {
        get
        {
            if (coneMesh) return coneMesh;
            const int sides = 8;
            var v = new List<Vector3>(); var tris = new List<int>();
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                int k = v.Count;
                v.Add(new Vector3(Mathf.Cos(a0) * 0.5f, 0f, Mathf.Sin(a0) * 0.5f));
                v.Add(new Vector3(0f, 1f, 0f));
                v.Add(new Vector3(Mathf.Cos(a1) * 0.5f, 0f, Mathf.Sin(a1) * 0.5f));
                tris.Add(k); tris.Add(k + 1); tris.Add(k + 2);
                // alt kapak
                int b = v.Count;
                v.Add(new Vector3(Mathf.Cos(a0) * 0.5f, 0f, Mathf.Sin(a0) * 0.5f));
                v.Add(new Vector3(Mathf.Cos(a1) * 0.5f, 0f, Mathf.Sin(a1) * 0.5f));
                v.Add(Vector3.zero);
                tris.Add(b); tris.Add(b + 1); tris.Add(b + 2);
            }
            coneMesh = new Mesh { name = "Koni" };
            coneMesh.SetVertices(v); coneMesh.SetTriangles(tris, 0);
            coneMesh.RecalculateNormals(); coneMesh.RecalculateBounds();
            owned.Add(coneMesh);
            return coneMesh;
        }
    }

    /// <summary>Beş köşeli kalın yıldız (XY düzleminde, ±0.5).</summary>
    Mesh Star
    {
        get
        {
            if (starMesh) return starMesh;
            var v = new List<Vector3>(); var tris = new List<int>();
            var ring = new Vector3[10];
            for (int i = 0; i < 10; i++)
            {
                float a = Mathf.PI * 0.5f + i * Mathf.PI / 5f;
                float r = i % 2 == 0 ? 0.5f : 0.21f;
                ring[i] = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f);
            }
            Vector3 front = new Vector3(0f, 0f, -0.12f), back = new Vector3(0f, 0f, 0.12f);
            for (int i = 0; i < 10; i++)
            {
                Vector3 a = ring[i], b = ring[(i + 1) % 10];
                int k = v.Count;
                v.Add(front); v.Add(b); v.Add(a);
                v.Add(back); v.Add(a); v.Add(b);
                tris.AddRange(new[] { k, k + 1, k + 2, k + 3, k + 4, k + 5 });
            }
            starMesh = new Mesh { name = "Yildiz" };
            starMesh.SetVertices(v); starMesh.SetTriangles(tris, 0);
            starMesh.RecalculateNormals(); starMesh.RecalculateBounds();
            owned.Add(starMesh);
            return starMesh;
        }
    }

    // ---------------- Toplu çizim (aynı malzemeli parçaları tek mesh'te birleştirir) ----------------

    class Batch
    {
        readonly Dictionary<Material, List<CombineInstance>> lists = new Dictionary<Material, List<CombineInstance>>();
        readonly TrackScenery owner;
        readonly Transform parent;
        public Batch(TrackScenery owner, Transform parent) { this.owner = owner; this.parent = parent; }

        public void Add(Mesh mesh, Matrix4x4 m, Material mat)
        {
            if (!lists.TryGetValue(mat, out var l)) lists[mat] = l = new List<CombineInstance>();
            l.Add(new CombineInstance { mesh = mesh, transform = m });
        }

        public int Count { get { int n = 0; foreach (var l in lists.Values) n += l.Count; return n; } }

        public void Flush(string name)
        {
            foreach (var kv in lists)
            {
                if (kv.Value.Count == 0) continue;
                var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                mesh.CombineMeshes(kv.Value.ToArray(), true, true);
                owner.owned.Add(mesh);
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = kv.Key;
                r.shadowCastingMode = ShadowCastingMode.Off;
                kv.Value.Clear();
            }
        }
    }

    static Matrix4x4 TRS(Vector3 p, Quaternion q, Vector3 s) => Matrix4x4.TRS(p, q, s);

    /// <summary>a'dan b'ye uzanan ince çubuk (küp).</summary>
    static Matrix4x4 Rod(Vector3 a, Vector3 b, float thick)
    {
        Vector3 d = b - a;
        float len = d.magnitude;
        if (len < 1e-4f) return TRS(a, Quaternion.identity, Vector3.zero);
        return TRS((a + b) * 0.5f, Quaternion.LookRotation(d / len, Mathf.Abs(d.y / len) > 0.95f ? Vector3.forward : Vector3.up), new Vector3(thick, thick, len));
    }

    // =====================================================================
    //  DAĞ YAMAÇLARI
    // =====================================================================

    // Pist kenarından (duvarın dışı) uzaklıklar. Duvarın hemen dışında dar bir karlı omuz (orman dekoru orada),
    // 20 m'den sonra yamaç dikleşerek yükselir: pist iki dağ arasındaki bir patikadan iniyormuş gibi görünür.
    static readonly float[] Cols = { 0.6f, 8f, 14f, 20f, 26f, 33f, 41f, 50f, 61f, 74f, 90f, 110f, 135f, 165f, 200f, 245f, 300f };
    const float SlopeStart = 20f;
    const float RowStep = 6f;

    /// <summary>Pist kenarından e metre uzaktaki yamaç yüksekliği (pist hizasına göre). side: sağ yamaç yüksek, sol daha alçak.</summary>
    static float Profile(float e, float x, float z, float side)
    {
        if (e < SlopeStart) return -0.6f;
        float u = (e - SlopeStart) / 90f;
        float H = (130f + 70f * Mathf.PerlinNoise(x * 0.004f + 3f, z * 0.004f)) * (side > 0f ? 1f : 0.62f);
        float h = -0.6f + H * (1f - Mathf.Exp(-u * u * 2.2f - u * 0.6f));
        float amp = Mathf.Clamp01((e - SlopeStart) / 40f) * (3f + (e - SlopeStart) * 0.1f);
        h += (Mathf.PerlinNoise(x * 0.02f, z * 0.02f) - 0.5f) * 2f * amp;
        h += (Mathf.PerlinNoise(x * 0.07f + 7f, z * 0.07f) - 0.5f) * amp * 0.35f;
        return h;
    }

    // Yamaçta düzleştirilmiş alanlar (dönme dolapların durduğu taraçalar): x, z, yarıçap
    readonly List<Vector3> flats = new List<Vector3>();

    float FlatAmount(float x, float z)
    {
        float f = 0f;
        foreach (var s in flats)
        {
            float d = Mathf.Sqrt((x - s.x) * (x - s.x) + (z - s.z) * (z - s.z));
            f = Mathf.Max(f, 1f - Mathf.SmoothStep(0f, 1f, (d - s.y) / 18f));
        }
        return f;
    }

    /// <summary>Dünyada (x,z) noktasındaki yamaç yüzeyi. cliff: uçurum tarafı (yakın zemin aşağıda kalır).</summary>
    float SurfaceY(float x, float z, float cliff, out float e)
    {
        Nearest(new Vector3(x, 0f, z), out float dist, out float y, out float hw, out float side);
        e = dist - hw;
        if (e < 0f) return y - 40f;   // başka bir pist parçasının altına denk geldi: gizle
        float h = Profile(e, x, z, side);
        if (cliff > 0f) h = Mathf.Lerp(h, Mathf.Min(h, -45f + Mathf.Max(0f, e - 40f) * 1.2f), cliff);
        float flat = FlatAmount(x, z);
        if (flat > 0f) h = Mathf.Lerp(h, -0.6f, flat);
        return y + h;
    }

    void BuildSlopes()
    {
        var parent = new GameObject("DagYamaclari").transform;
        parent.SetParent(transform, false);
        float end = path.Length;
        int rows = Mathf.FloorToInt(end / RowStep) + 1;

        foreach (int side in new[] { -1, 1 })
        {
            // Uçurum tarafını bul (duvar yok) ve yumuşat
            var cliffRaw = new float[rows];
            for (int r = 0; r < rows; r++) cliffRaw[r] = WallAt(Idx(r * RowStep), side) ? 0f : 1f;
            var cliff = new float[rows];
            for (int r = 0; r < rows; r++)
            {
                float s = 0f; int c = 0;
                for (int k = -3; k <= 3; k++) { int q = Mathf.Clamp(r + k, 0, rows - 1); s += cliffRaw[q]; c++; }
                cliff[r] = s / c;
            }

            const int chunkRows = 40;
            for (int r0 = 0; r0 < rows - 1; r0 += chunkRows)
            {
                int r1 = Mathf.Min(r0 + chunkRows, rows - 1);
                BuildSlopeChunk(parent, side, r0, r1, cliff);
                BuildSlopeForest(parent, side, r0, r1, cliff);
            }
        }
    }

    void BuildSlopeChunk(Transform parent, int side, int r0, int r1, float[] cliff)
    {
        int nc = Cols.Length;
        int nr = r1 - r0 + 1;
        var v = new Vector3[nr * nc];
        var tris = new List<int>();
        for (int r = 0; r < nr; r++)
        {
            int i = Idx((r0 + r) * RowStep);
            Vector3 c = path.points[i];
            Vector3 right = path.rights[i] * side;
            float hw = path.widths[i] * 0.5f;
            for (int j = 0; j < nc; j++)
            {
                Vector3 p = c + right * (hw + Cols[j]);
                p.y = SurfaceY(p.x, p.z, cliff[r0 + r], out _);
                v[r * nc + j] = p;
            }
        }
        for (int r = 0; r < nr - 1; r++)
            for (int j = 0; j < nc - 1; j++)
            {
                int a = r * nc + j, b = (r + 1) * nc + j, c = r * nc + j + 1, d = (r + 1) * nc + j + 1;
                if (side > 0) tris.AddRange(new[] { a, b, c, c, b, d });
                else tris.AddRange(new[] { a, c, b, c, d, b });
            }
        var mesh = new Mesh { name = "Yamac" };
        mesh.vertices = v;
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        // Renk: kar, gölgeli kar, dik yerlerde kaya
        var n = mesh.normals;
        var col = new Color[v.Length];
        for (int k = 0; k < v.Length; k++)
        {
            float shade = Mathf.PerlinNoise(v[k].x * 0.03f, v[k].z * 0.03f);
            Color c = Color.Lerp(Snow, new Color(0.8f, 0.86f, 0.97f), shade * 0.6f);
            float steep = Mathf.InverseLerp(0.82f, 0.55f, n[k].y);
            float rocky = steep * Mathf.Clamp01(Mathf.PerlinNoise(v[k].x * 0.05f + 11f, v[k].z * 0.05f) * 1.6f - 0.2f);
            col[k] = Color.Lerp(c, new Color(0.4f, 0.42f, 0.5f), rocky);
        }
        mesh.colors = col;
        owned.Add(mesh);

        var go = new GameObject("Yamac");
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var rend = go.AddComponent<MeshRenderer>();
        rend.sharedMaterial = FxMaterials.Groove;   // opak, ışık alan, vertex renkli
        rend.shadowCastingMode = ShadowCastingMode.Off;
    }

    /// <summary>Yamaçlarda çam ormanları ve kayalar; patikanın kenarında karlı kaya blokları.</summary>
    void BuildSlopeForest(Transform parent, int side, int r0, int r1, float[] cliff)
    {
        var v = new List<Vector3>(); var c = new List<Color>(); var tris = new List<int>();
        for (int r = r0; r < r1; r++)
        {
            int i = Idx(r * RowStep);
            Vector3 center = path.points[i];
            Vector3 right = path.rights[i] * side;
            Vector3 fwd = Vector3.Cross(path.rights[i], Vector3.up);
            float hw = path.widths[i] * 0.5f;
            for (int k = 0; k < 4; k++)
            {
                float e = R(SlopeStart + 4f, 200f);
                Vector3 p = center + right * (hw + e) + fwd * R(-3f, 3f);
                if (FlatAmount(p.x, p.z) > 0.2f) continue;
                // Orman öbekleri: gürültü eşiğinin üstünde ağaç var
                if (Mathf.PerlinNoise(p.x * 0.012f + 50f, p.z * 0.012f) < 0.4f) continue;
                float y = SurfaceY(p.x, p.z, cliff[r], out float realE);
                if (realE < SlopeStart + 2f) continue;
                // Çok dik yerde ağaç olmaz (orası kayalık)
                float y2 = SurfaceY(p.x + right.x * 3f, p.z + right.z * 3f, cliff[r], out _);
                if (Mathf.Abs(y2 - y) > 5.5f) continue;
                AddPine(v, c, tris, new Vector3(p.x, y - 0.3f, p.z), R(7f, 13f), R(0f, 360f));
            }
            // Kayalar: yamacın eteğinde sık, yukarıda seyrek; patika omzunda ara ara iri bloklar
            if (cliff[r] < 0.5f)
            {
                if (r % 2 == 0)
                {
                    float e = R(3f, SlopeStart - 2f);
                    Vector3 p = center + right * (hw + e) + fwd * R(-2.5f, 2.5f);
                    if (FlatAmount(p.x, p.z) < 0.2f)
                        AddRock(v, c, tris, new Vector3(p.x, center.y - 0.9f, p.z), R(1.2f, 3.2f), R(0f, 360f));
                }
                for (int k = 0; k < 2; k++)
                {
                    float e = SlopeStart + Mathf.Pow(R(0f, 1f), 2f) * 120f;
                    Vector3 p = center + right * (hw + e) + fwd * R(-3f, 3f);
                    if (FlatAmount(p.x, p.z) > 0.2f) continue;
                    float y = SurfaceY(p.x, p.z, cliff[r], out _);
                    AddRock(v, c, tris, new Vector3(p.x, y - 0.8f, p.z), R(2f, 6f), R(0f, 360f));
                }
            }
        }
        if (v.Count > 0)
        {
            var mesh = new Mesh { name = "YamacOrmani", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(v); mesh.SetColors(c); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            owned.Add(mesh);
            var go = new GameObject("YamacOrmani");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var rend = go.AddComponent<MeshRenderer>();
            rend.sharedMaterial = FxMaterials.Groove;
            rend.shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    /// <summary>Alçak poligonlu kaya bloğu: gri yanlar, üstü karlı (vertex renkli, düz gölgeli).</summary>
    void AddRock(List<Vector3> v, List<Color> c, List<int> tris, Vector3 at, float size, float yaw)
    {
        const int n = 6;
        var ring = new Vector3[n];
        float rot = yaw * Mathf.Deg2Rad;
        for (int k = 0; k < n; k++)
        {
            float a = rot + k * Mathf.PI * 2f / n;
            float rr = size * R(0.75f, 1.15f);
            ring[k] = at + new Vector3(Mathf.Cos(a) * rr, size * R(0.3f, 0.55f), Mathf.Sin(a) * rr * R(0.7f, 1f));
        }
        Vector3 top = at + new Vector3(R(-0.3f, 0.3f) * size, size * R(0.85f, 1.2f), R(-0.3f, 0.3f) * size);
        Color rock = Color.Lerp(new Color(0.38f, 0.4f, 0.48f), new Color(0.5f, 0.51f, 0.57f), (float)rng.NextDouble());
        for (int k = 0; k < n; k++)
        {
            Vector3 a = ring[k], b = ring[(k + 1) % n];
            int q = v.Count;
            // üst yüz: kar
            v.Add(a); v.Add(top); v.Add(b);
            c.Add(Color.Lerp(rock, Snow, 0.6f)); c.Add(Snow); c.Add(Color.Lerp(rock, Snow, 0.6f));
            tris.Add(q); tris.Add(q + 1); tris.Add(q + 2);
            // yan yüz: kaya (aşağı, yere gömülü)
            Vector3 a2 = at + (a - at) * 1.05f + Vector3.down * size * 0.6f;
            Vector3 b2 = at + (b - at) * 1.05f + Vector3.down * size * 0.6f;
            q = v.Count;
            v.Add(a); v.Add(b); v.Add(b2); v.Add(a2);
            c.Add(rock); c.Add(rock); c.Add(rock * 0.85f); c.Add(rock * 0.85f);
            tris.Add(q); tris.Add(q + 1); tris.Add(q + 2); tris.Add(q); tris.Add(q + 2); tris.Add(q + 3);
        }
    }

    /// <summary>İki katlı alçak poligonlu köknar, tepesi karlı (vertex renkli, düz gölgeli).</summary>
    void AddPine(List<Vector3> v, List<Color> c, List<int> tris, Vector3 at, float h, float yaw)
    {
        const int sides = 6;
        float rot = yaw * Mathf.Deg2Rad;
        void ConeTier(float y0, float height, float radius, Color col, Color tip)
        {
            Vector3 apex = at + Vector3.up * (y0 + height);
            for (int s = 0; s < sides; s++)
            {
                float a0 = rot + s * Mathf.PI * 2f / sides, a1 = rot + (s + 1) * Mathf.PI * 2f / sides;
                Vector3 p0 = at + new Vector3(Mathf.Cos(a0) * radius, y0, Mathf.Sin(a0) * radius);
                Vector3 p1 = at + new Vector3(Mathf.Cos(a1) * radius, y0, Mathf.Sin(a1) * radius);
                int k = v.Count;
                v.Add(p0); v.Add(apex); v.Add(p1);
                c.Add(col); c.Add(tip); c.Add(col);
                tris.Add(k); tris.Add(k + 1); tris.Add(k + 2);
            }
        }
        Color green = Color.Lerp(Pine, PineDark, (float)rng.NextDouble());
        ConeTier(h * 0.08f, h * 0.62f, h * 0.24f, green, Color.Lerp(green, Snow, 0.55f));
        ConeTier(h * 0.42f, h * 0.58f, h * 0.17f, green, Snow);
    }

    // =====================================================================
    //  PANAYIR: ışık dizileri, kemerler, pazar kulübeleri, süsler
    // =====================================================================

    void BuildFair()
    {
        var parent = new GameObject("YilbasiPanayiri").transform;
        parent.SetParent(transform, false);
        var batch = new Batch(this, parent);
        float chunkStart = 0f;
        int propSide = 1, propType = 0, festoon = 0;

        for (float d = 50f; d < finishD - 10f; d += 30f)
        {
            if (!Skipped(d))
            {
                int i = Idx(d);
                bool walls = WallAt(i, -1) && WallAt(i, 1);
                bool covered = Covered(i, 18f);
                if (walls && !covered)
                {
                    if (festoon % 6 == 3) Arch(batch, i, festoon % 12 == 3);
                    else Festoon(batch, i, festoon % 2 == 0);
                }
                festoon++;
            }

            // Duvarların arkasında süsler: 15 m'de bir, yanlar sırayla
            for (int k = 0; k < 2; k++)
            {
                float pd = d + k * 15f;
                if (Skipped(pd)) continue;
                int pi = Idx(pd);
                if (!WallAt(pi, propSide) || Covered(pi, 9f)) { propSide = -propSide; continue; }
                Prop(batch, pi, propSide, propType);
                propType = (propType + 1) % 6;
                propSide = -propSide;
            }

            // Kayak pisti işaret direkleri: duvarların üstünde, iki yanda
            for (int k = 0; k < 2; k++)
            {
                float md = d + k * 15f + 7f;
                int mi = Idx(md);
                foreach (int s in new[] { -1, 1 })
                    if (WallAt(mi, s)) PisteMarker(batch, mi, s);
            }

            if (d - chunkStart > 180f) { batch.Flush("Panayir"); chunkStart = d; }
        }
        batch.Flush("Panayir");
    }

    /// <summary>Pistin üstünden geçen sarkık ışık dizisi; iki yanda baston şeker direkler.</summary>
    void Festoon(Batch b, int i, bool withFlake)
    {
        Vector3 c = path.points[i];
        Vector3 right = path.rights[i];
        float hw = path.widths[i] * 0.5f + 0.9f;
        const float H = 11f, sag = 2.2f;
        Vector3 L = c - right * hw, Rr = c + right * hw;
        CandyPole(b, L, H);
        CandyPole(b, Rr, H);
        Vector3 lt = L + Vector3.up * H, rt = Rr + Vector3.up * H;
        // Tel
        const int segs = 16;
        Vector3 prev = lt;
        for (int s = 1; s <= segs; s++)
        {
            float t = s / (float)segs;
            Vector3 p = Vector3.Lerp(lt, rt, t) + Vector3.down * (4f * sag * t * (1f - t));
            b.Add(Cube, Rod(prev, p, 0.05f), M(Wire));
            prev = p;
        }
        // Ampuller
        float len = Vector3.Distance(lt, rt);
        int n = Mathf.Max(6, Mathf.RoundToInt(len / 1.3f));
        for (int s = 1; s < n; s++)
        {
            float t = s / (float)n;
            Vector3 p = Vector3.Lerp(lt, rt, t) + Vector3.down * (4f * sag * t * (1f - t) + 0.18f);
            b.Add(Sphere, TRS(p, Quaternion.identity, Vector3.one * 0.3f), chase[s % chase.Length]);
        }
        // Ortada sallanan kar tanesi
        if (withFlake)
        {
            Vector3 mid = Vector3.Lerp(lt, rt, 0.5f) + Vector3.down * (sag + 1.3f);
            b.Add(Cube, Rod(mid + Vector3.up * 1.3f, mid + Vector3.up * 0.9f, 0.04f), M(Wire));
            Snowflake(b, mid, Quaternion.LookRotation(Vector3.Cross(right, Vector3.up)), 0.9f);
        }
    }

    /// <summary>Kayak pistlerindeki gibi turuncu-kırmızı işaret direği (duvarın tepesinde), ucu parlak.</summary>
    void PisteMarker(Batch b, int i, int side)
    {
        Vector3 top = path.points[i] + path.rights[i] * side * (path.widths[i] * 0.5f + 0.3f) + Vector3.up * 2.2f;
        Color orange = new Color(1f, 0.42f, 0.1f);
        b.Add(Cylinder, TRS(top + Vector3.up * 0.9f, Quaternion.identity, new Vector3(0.12f, 0.9f, 0.12f)), M(orange, 0.5f));
        b.Add(Cylinder, TRS(top + Vector3.up * 1.55f, Quaternion.identity, new Vector3(0.13f, 0.12f, 0.13f)), M(KisUI.Ink));
        b.Add(Sphere, TRS(top + Vector3.up * 1.85f, Quaternion.identity, Vector3.one * 0.22f), chase[0]);
    }

    /// <summary>Kırmızı-beyaz çizgili direk, tepesinde altın top.</summary>
    void CandyPole(Batch b, Vector3 baseP, float h)
    {
        const int stripes = 8;
        float seg = h / stripes;
        for (int s = 0; s < stripes; s++)
            b.Add(Cylinder, TRS(baseP + Vector3.up * (seg * (s + 0.5f) - 0.3f), Quaternion.identity, new Vector3(0.22f, seg * 0.5f, 0.22f)), M(s % 2 == 0 ? Red : White));
        b.Add(Sphere, TRS(baseP + Vector3.up * (h - 0.1f), Quaternion.identity, Vector3.one * 0.45f), M(Gold, 0.7f));
    }

    /// <summary>Pisti boydan boya saran ışıklı kemer, tepesinde büyük yıldız ya da kar tanesi.</summary>
    void Arch(Batch b, int i, bool star)
    {
        Vector3 c = path.points[i] + Vector3.down * 0.3f;
        Vector3 right = path.rights[i];
        Vector3 fwd = Vector3.Cross(right, Vector3.up);
        float hw = path.widths[i] * 0.5f + 1.2f;
        const float H = 12f;   // teleferik kabinlerinin altında kalsın
        const int segs = 28;
        Vector3 Pt(float t)
        {
            float a = Mathf.PI * t;
            return c - right * Mathf.Cos(a) * hw + Vector3.up * Mathf.Pow(Mathf.Sin(a), 0.7f) * H;
        }
        // Çift kat beyaz çerçeve
        foreach (float off in new[] { -0.35f, 0.35f })
        {
            Vector3 prev = Pt(0f) + fwd * off;
            for (int s = 1; s <= segs; s++)
            {
                Vector3 p = Pt(s / (float)segs) + fwd * off;
                b.Add(Cube, Rod(prev, p, 0.16f), M(White, 0.5f));
                prev = p;
            }
        }
        // Ampuller: iki katta, sıcak beyaz ve altın
        int n = 60;
        for (int s = 1; s < n; s++)
        {
            Vector3 p = Pt(s / (float)n);
            b.Add(Sphere, TRS(p + fwd * 0.35f, Quaternion.identity, Vector3.one * 0.34f), s % 2 == 0 ? whiteBulb : chase[1]);
            b.Add(Sphere, TRS(p - fwd * 0.35f, Quaternion.identity, Vector3.one * 0.34f), s % 2 == 1 ? whiteBulb : chase[1]);
        }
        // Ayaklarda kar yığını
        foreach (int s in new[] { -1, 1 })
            b.Add(Sphere, TRS(c + right * s * hw, Quaternion.identity, new Vector3(2.4f, 1.4f, 2.4f)), M(Snow));
        // Tepe süsü
        Vector3 top = Pt(0.5f) + Vector3.up * 1.6f;
        Quaternion face = Quaternion.LookRotation(fwd, Vector3.up);
        if (star) b.Add(Star, TRS(top, face, Vector3.one * 3.4f), starGlow);
        else Snowflake(b, top, face, 1.7f);
    }

    /// <summary>Altı kollu ışıklı kar tanesi (rot'un ileri ekseni yüzüne dik).</summary>
    void Snowflake(Batch b, Vector3 at, Quaternion rot, float size)
    {
        for (int k = 0; k < 6; k++)
        {
            Quaternion q = rot * Quaternion.Euler(0f, 0f, k * 60f);
            b.Add(Cube, TRS(at + q * new Vector3(0f, size * 0.5f, 0f), q, new Vector3(size * 0.1f, size, size * 0.1f)), flakeGlow);
            foreach (int s in new[] { -1, 1 })
            {
                Quaternion qb = q * Quaternion.Euler(0f, 0f, s * 45f);
                Vector3 bp = at + q * new Vector3(0f, size * 0.65f, 0f) + qb * new Vector3(0f, size * 0.14f, 0f);
                b.Add(Cube, TRS(bp, qb, new Vector3(size * 0.08f, size * 0.3f, size * 0.08f)), flakeGlow);
            }
        }
    }

    /// <summary>Duvarın arkasına bir süs: çam, pazar kulübesi, baston şeker, hediyeler, kardan adam...</summary>
    void Prop(Batch b, int i, int side, int type)
    {
        Vector3 c = path.points[i];
        Vector3 right = path.rights[i] * side;
        float hw = path.widths[i] * 0.5f;
        Vector3 at = c + right * (hw + 4.8f) + Vector3.down * 0.6f;
        Quaternion face = Quaternion.LookRotation(-right, Vector3.up);   // piste baksın
        Matrix4x4 m = Matrix4x4.TRS(at, face, Vector3.one);
        switch (type)
        {
            case 0: ChristmasTree(b, m, R(6.5f, 8f)); break;
            case 1: MarketStall(b, m, (int)R(0f, 3.99f)); break;
            case 2: CandyCanes(b, m); break;
            case 3: Gifts(b, m); break;
            case 4: ChristmasTree(b, m * TRS(new Vector3(-2.5f, 0f, 1f), Quaternion.identity, Vector3.one), R(4.5f, 5.5f)); Snowman(b, m * TRS(new Vector3(2.2f, 0f, 0f), Quaternion.identity, Vector3.one)); break;
            case 5: MarketStall(b, m, (int)R(0f, 3.99f)); break;
        }
    }

    void ChristmasTree(Batch b, Matrix4x4 m, float h)
    {
        b.Add(Cylinder, m * TRS(new Vector3(0f, h * 0.06f, 0f), Quaternion.identity, new Vector3(0.5f, h * 0.06f, 0.5f)), M(WoodDark));
        for (int t = 0; t < 3; t++)
        {
            float y = h * (0.1f + t * 0.24f), r = h * (0.55f - t * 0.13f);
            b.Add(Cone, m * TRS(new Vector3(0f, y, 0f), Quaternion.Euler(0f, t * 22f, 0f), new Vector3(r, h * 0.42f, r)), M(t % 2 == 0 ? Pine : PineDark));
        }
        // Spiral ışık + toplar
        int n = 26;
        for (int k = 0; k < n; k++)
        {
            float f = k / (float)n;
            float y = h * (0.15f + f * 0.7f);
            float r = h * 0.27f * (1f - f * 0.82f) + 0.1f;
            float a = f * Mathf.PI * 2f * 3.2f;
            Vector3 p = new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
            b.Add(Sphere, m * TRS(p, Quaternion.identity, Vector3.one * (k % 4 == 0 ? 0.42f : 0.22f)), k % 4 == 0 ? M(k % 8 == 0 ? Red : Gold, 0.8f) : chase[k % chase.Length]);
        }
        b.Add(Star, m * TRS(new Vector3(0f, h * 1.0f, 0f), Quaternion.identity, Vector3.one * h * 0.18f), starGlow);
    }

    void MarketStall(Batch b, Matrix4x4 m, int color)
    {
        Color[] roofs = { Red, new Color(0.15f, 0.5f, 0.3f), new Color(0.2f, 0.35f, 0.75f), new Color(0.75f, 0.2f, 0.45f) };
        Color roof = roofs[color % roofs.Length];
        // Ahşap kulübe
        b.Add(Cube, m * TRS(new Vector3(0f, 1.4f, -0.3f), Quaternion.identity, new Vector3(4f, 2.8f, 2.6f)), M(Wood));
        // Açık tezgah: içi sıcak ışık
        b.Add(Cube, m * TRS(new Vector3(0f, 1.75f, 1.0f), Quaternion.identity, new Vector3(3.4f, 1.1f, 0.06f)), warmGlow);
        b.Add(Cube, m * TRS(new Vector3(0f, 1.1f, 1.25f), Quaternion.identity, new Vector3(4.1f, 0.18f, 0.6f)), M(WoodDark));
        // Çizgili tente (beyazla dönüşümlü)
        for (int s = 0; s < 6; s++)
        {
            float x = -1.75f + s * 0.7f;
            b.Add(Cube, m * TRS(new Vector3(x, 2.65f, 1.55f), Quaternion.Euler(28f, 0f, 0f), new Vector3(0.7f, 0.06f, 1.2f)), M(s % 2 == 0 ? roof : White));
        }
        // Karlı çatı
        b.Add(Cube, m * TRS(new Vector3(0f, 3.05f, -0.3f), Quaternion.identity, new Vector3(4.4f, 0.35f, 3f)), M(roof));
        b.Add(Cube, m * TRS(new Vector3(0f, 3.3f, -0.3f), Quaternion.identity, new Vector3(4.5f, 0.2f, 3.1f)), M(Snow));
        // Çatı kenarında ampul dizisi
        for (int s = 0; s < 9; s++)
            b.Add(Sphere, m * TRS(new Vector3(-2f + s * 0.5f, 2.95f, 1.2f), Quaternion.identity, Vector3.one * 0.2f), chase[s % chase.Length]);
        // Tepede küçük yıldız
        b.Add(Star, m * TRS(new Vector3(0f, 4f, 0.2f), Quaternion.identity, Vector3.one * 0.9f), starGlow);
    }

    void CandyCanes(Batch b, Matrix4x4 m)
    {
        foreach (float x in new[] { -1.4f, 1.4f })
        {
            const float h = 4.5f;
            const int stripes = 9;
            for (int s = 0; s < stripes; s++)
                b.Add(Cylinder, m * TRS(new Vector3(x, h / stripes * (s + 0.5f), 0f), Quaternion.Euler(0f, 0f, 0f), new Vector3(0.45f, h / stripes * 0.5f, 0.45f)), M(s % 2 == 0 ? Red : White, 0.6f));
            // Kıvrık uç
            float dir = x < 0f ? 1f : -1f;
            for (int s = 0; s < 6; s++)
            {
                float a = s / 5f * Mathf.PI;
                Vector3 p = new Vector3(x + dir * (0.55f - Mathf.Cos(a) * 0.55f), h + Mathf.Sin(a) * 0.55f, 0f);
                b.Add(Sphere, m * TRS(p, Quaternion.identity, Vector3.one * 0.48f), M(s % 2 == 0 ? Red : White, 0.6f));
            }
        }
        // Arada küçük hediye
        b.Add(Cube, m * TRS(new Vector3(0f, 0.45f, 0.2f), Quaternion.Euler(0f, 20f, 0f), Vector3.one * 0.9f), M(new Color(0.2f, 0.5f, 0.9f)));
    }

    void Gifts(Batch b, Matrix4x4 m)
    {
        Color[] cols = { Red, new Color(0.2f, 0.55f, 0.95f), new Color(0.25f, 0.7f, 0.35f), Gold, new Color(0.7f, 0.3f, 0.85f) };
        Vector3[] spots = { new Vector3(-1.4f, 0f, 0f), new Vector3(0.2f, 0f, 0.4f), new Vector3(1.5f, 0f, -0.3f), new Vector3(-0.5f, 0f, -1.2f), new Vector3(0.6f, 0f, 1.3f) };
        for (int k = 0; k < spots.Length; k++)
        {
            float s = R(0.9f, 1.7f);
            Quaternion q = Quaternion.Euler(0f, R(0f, 90f), 0f);
            Color col = cols[k % cols.Length];
            Vector3 p = spots[k] + Vector3.up * s * 0.5f;
            b.Add(Cube, m * TRS(p, q, Vector3.one * s), M(col, 0.4f));
            // Kurdele (çapraz)
            Color rib = col == Gold ? Red : Gold;
            b.Add(Cube, m * TRS(p, q, new Vector3(s * 1.02f, s * 1.02f, s * 0.16f)), M(rib, 0.6f));
            b.Add(Cube, m * TRS(p, q, new Vector3(s * 0.16f, s * 1.02f, s * 1.02f)), M(rib, 0.6f));
            b.Add(Sphere, m * TRS(p + Vector3.up * s * 0.55f, q, new Vector3(s * 0.35f, s * 0.2f, s * 0.35f)), M(rib, 0.6f));
        }
        // Dev yılbaşı topu
        b.Add(Sphere, m * TRS(new Vector3(-2.6f, 1.1f, 0.8f), Quaternion.identity, Vector3.one * 2.2f), M(new Color(0.75f, 0.1f, 0.2f), 0.9f));
        b.Add(Cylinder, m * TRS(new Vector3(-2.6f, 2.3f, 0.8f), Quaternion.identity, new Vector3(0.5f, 0.2f, 0.5f)), M(Gold, 0.8f));
    }

    void Snowman(Batch b, Matrix4x4 m)
    {
        b.Add(Sphere, m * TRS(new Vector3(0f, 0.9f, 0f), Quaternion.identity, Vector3.one * 1.8f), M(Snow));
        b.Add(Sphere, m * TRS(new Vector3(0f, 2.2f, 0f), Quaternion.identity, Vector3.one * 1.3f), M(Snow));
        b.Add(Sphere, m * TRS(new Vector3(0f, 3.2f, 0f), Quaternion.identity, Vector3.one * 0.9f), M(Snow));
        b.Add(Cone, m * TRS(new Vector3(0f, 3.2f, 0.4f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.18f, 0.55f, 0.18f)), M(new Color(0.95f, 0.5f, 0.15f)));
        foreach (int s in new[] { -1, 1 })
            b.Add(Sphere, m * TRS(new Vector3(s * 0.16f, 3.35f, 0.38f), Quaternion.identity, Vector3.one * 0.1f), M(KisUI.Ink));
        b.Add(Cylinder, m * TRS(new Vector3(0f, 2.75f, 0f), Quaternion.identity, new Vector3(1.05f, 0.13f, 1.05f)), M(Red));
        b.Add(Cylinder, m * TRS(new Vector3(0f, 3.75f, 0f), Quaternion.identity, new Vector3(0.7f, 0.3f, 0.7f)), M(KisUI.Ink));
        b.Add(Cylinder, m * TRS(new Vector3(0f, 3.5f, 0f), Quaternion.identity, new Vector3(1f, 0.04f, 1f)), M(KisUI.Ink));
    }

    // =====================================================================
    //  DÖNME DOLAPLAR (yamaçta, panayırın simgesi)
    // =====================================================================

    // Dönme dolap yerleri: yamaçlar kurulmadan önce seçilir, yamaç orada düz bir taraça olarak bırakılır.
    readonly List<Pose> wheelSpots = new List<Pose>();

    void ChooseWheelSpots()
    {
        float[] at = { 0.16f, 0.47f, 0.8f };
        int side = 1;
        foreach (float f in at)
        {
            // Yakınında süs olmayan, üstü açık, duvarlı bir yer ara
            float d = f * finishD;
            for (int tries = 0; tries < 8 && (Skipped(d) || Covered(Idx(d), 18f) || !WallAt(Idx(d), side)); tries++) d += 25f;
            int i = Idx(d);
            if (!WallAt(i, side)) { side = -side; continue; }
            Vector3 right = path.rights[i] * side;
            float hw = path.widths[i] * 0.5f;
            Vector3 p = path.points[i] + right * (hw + 34f);
            p.y = path.points[i].y - 0.6f;
            flats.Add(new Vector3(p.x, 24f, p.z));
            wheelSpots.Add(new Pose(p, Quaternion.LookRotation(Vector3.Cross(Vector3.up, right), Vector3.up)));
            side = -side;
        }
    }

    void BuildWheels()
    {
        var parent = new GameObject("DonmeDolaplar").transform;
        parent.SetParent(transform, false);
        foreach (var s in wheelSpots) FerrisWheel(parent, s.position, s.rotation);
    }

    void FerrisWheel(Transform parent, Vector3 basePos, Quaternion rot)
    {
        const float radius = 15f, hub = 18f;
        var root = new GameObject("DonmeDolap").transform;
        root.SetParent(parent, false);
        root.SetPositionAndRotation(basePos, rot);

        // Ayaklar (A şeklinde, iki yanda)
        // (parçalar root'un yerel koordinatında: root zaten yerinde ve dönük)
        var legs = new Batch(this, root);
        Vector3 hubP = new Vector3(0f, hub, 0f);
        foreach (int s in new[] { -1, 1 })
            foreach (int l in new[] { -1, 1 })
                legs.Add(Cube, Rod(new Vector3(l * 7f, -1f, s * 2.2f), hubP + new Vector3(0f, 0f, s * 2.2f), 0.5f), M(White, 0.4f));
        legs.Add(Cylinder, TRS(hubP, Quaternion.Euler(90f, 0f, 0f), new Vector3(1.2f, 2.4f, 1.2f)), M(Steel, 0.5f));
        legs.Add(Sphere, TRS(new Vector3(0f, -0.5f, 0f), Quaternion.identity, new Vector3(18f, 3f, 7f)), M(Snow));
        legs.Flush("DolapAyak");

        // Dönen çark: halka, kollar, ampuller (tek parça döner)
        var rim = new GameObject("Cark").transform;
        rim.SetParent(root, false);
        rim.localPosition = hubP;
        var rb = new Batch(this, rim);
        const int spokes = 12, seg = 36;
        for (int k = 0; k < seg; k++)
        {
            float a0 = k * Mathf.PI * 2f / seg, a1 = (k + 1) * Mathf.PI * 2f / seg;
            foreach (float z in new[] { -1.2f, 1.2f })
            {
                Vector3 p0 = new Vector3(Mathf.Cos(a0) * radius, Mathf.Sin(a0) * radius, z);
                Vector3 p1 = new Vector3(Mathf.Cos(a1) * radius, Mathf.Sin(a1) * radius, z);
                rb.Add(Cube, Rod(p0, p1, 0.3f), M(White, 0.4f));
            }
        }
        for (int k = 0; k < spokes; k++)
        {
            float a = k * Mathf.PI * 2f / spokes;
            Vector3 o = new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0f);
            foreach (float z in new[] { -1.2f, 1.2f }) rb.Add(Cube, Rod(new Vector3(0f, 0f, z), o + new Vector3(0f, 0f, z), 0.14f), M(White, 0.4f));
            rb.Add(Cube, Rod(o + new Vector3(0f, 0f, -1.2f), o + new Vector3(0f, 0f, 1.2f), 0.18f), M(Steel));
        }
        // Halka boyunca ve kollarda renkli ampuller
        int bulbs = 72;
        for (int k = 0; k < bulbs; k++)
        {
            float a = k * Mathf.PI * 2f / bulbs;
            Vector3 p = new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 1.35f);
            rb.Add(Sphere, TRS(p, Quaternion.identity, Vector3.one * 0.42f), chase[k % chase.Length]);
            rb.Add(Sphere, TRS(new Vector3(p.x, p.y, -1.35f), Quaternion.identity, Vector3.one * 0.42f), chase[(k + 2) % chase.Length]);
        }
        for (int k = 0; k < spokes; k++)
        {
            float a = k * Mathf.PI * 2f / spokes;
            for (int s = 1; s < 6; s++)
            {
                Vector3 p = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * radius * s / 6f + new Vector3(0f, 0f, 1.35f);
                rb.Add(Sphere, TRS(p, Quaternion.identity, Vector3.one * 0.3f), whiteBulb);
            }
        }
        rb.Add(Star, TRS(new Vector3(0f, 0f, 1.5f), Quaternion.identity, Vector3.one * 3f), starGlow);
        rb.Flush("DolapCark");

        // Kabinler (dik durur)
        var cabins = new Transform[spokes];
        Color[] cols = { Red, new Color(0.2f, 0.5f, 0.95f), Gold, new Color(0.2f, 0.7f, 0.4f) };
        for (int k = 0; k < spokes; k++)
        {
            var cab = new GameObject("DolapKabin").transform;
            cab.SetParent(root, false);
            var cb = new Batch(this, cab);
            Color col = cols[k % cols.Length];
            cb.Add(Cube, TRS(new Vector3(0f, -1.4f, 0f), Quaternion.identity, new Vector3(2.2f, 1.6f, 2f)), M(col, 0.5f));
            cb.Add(Cube, TRS(new Vector3(0f, -0.35f, 0f), Quaternion.identity, new Vector3(2.4f, 0.25f, 2.2f)), M(Snow));
            cb.Add(Cube, TRS(new Vector3(0f, -1.2f, 1.02f), Quaternion.identity, new Vector3(1.6f, 0.6f, 0.05f)), warmGlow);
            cb.Add(Cube, TRS(new Vector3(0f, -0.1f, 0f), Quaternion.identity, new Vector3(0.12f, 0.5f, 0.12f)), M(Steel));
            cb.Flush("Kabin");
            cabins[k] = cab;
        }
        wheels.Add(new Wheel { rim = rim, cabins = cabins });
    }

    // ---------------- Kare kare ----------------

    void Update()
    {
        float t = Time.time;
        // Panayır ışıkları: renkler sırayla parlayıp söner (koşan ışık)
        for (int k = 0; k < chase.Length; k++)
        {
            float s = 0.35f + 0.65f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(t * 3.2f - k * Mathf.PI * 0.5f), 2f);
            chase[k].SetColor("_EmissionColor", chaseColors[k] * (3.4f * s));
        }

        // Dönme dolaplar
        foreach (var w in wheels)
        {
            if (!w.rim) continue;
            float ang = t * 6f;
            w.rim.localRotation = Quaternion.Euler(0f, 0f, ang);
            int n = w.cabins.Length;
            for (int k = 0; k < n; k++)
            {
                float a = (k * 360f / n + ang) * Mathf.Deg2Rad;
                w.cabins[k].localPosition = w.rim.localPosition + new Vector3(Mathf.Cos(a) * 15f, Mathf.Sin(a) * 15f, 0f);
            }
        }
    }
}
