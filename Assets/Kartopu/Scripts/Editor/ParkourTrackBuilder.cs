using System.Collections.Generic;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Menü: Kartopu > Parkur Pisti Kur (Online)
/// ~1,6 km'lik kıvrımlı dağ parkuru (GDD sırası: açık yamaç → orman → tünel → buz geçidi → dik iniş → bitiş → köy):
///  - Rampalar + kütük sıraları (zıpla ya da çarp), virajlarda çamurlu kestirmeler
///  - Kar tüneli, korkuluksuz buz geçidi (düşersen checkpoint), dik iniş
///  - Kar yığınları, buff kutuları, taş/kaya/ağaç, bitişten sonra köy (kardan adam, çit, kulübe)
/// Bölümleri aşağıdaki Sections tablosundan değiştirip menüyü tekrar çalıştırabilirsiniz.
/// </summary>
public static partial class PrototypeSceneBuilder
{
    const string ParkourScene = Folder + "/OnlineParkur.unity";
    const string ParkourFolder = Folder + "/Parkur";
    const float PkStep = 2f;

    struct Sec
    {
        public string name;
        public float len, slope, turn, width; // slope: derece aşağı, turn: derece/m (+ sağa)
        public bool tunnel, noLeftWall;
        public Sec(string n, float l, float s, float t, float w, bool tun = false, bool noLeft = false)
        { name = n; len = l; slope = s; turn = t; width = w; tunnel = tun; noLeftWall = noLeft; }
    }

    static readonly Sec[] Sections =
    {
        new Sec("Baslangic",   40,  0f,   0f,    36),
        new Sec("AcikYamac",  280, 12f,  0.10f,  36),
        new Sec("Rampa",       90, 10f,  0f,     34),
        new Sec("OrmanSol",   170, 10f, -0.28f,  30),
        new Sec("OrmanSag",   170, 10f,  0.28f,  30),
        new Sec("BuzKale",    140,  9f,  0f,     36),   // buz duvarları: büyük kırar, küçük aradan dolanır
        new Sec("YolAyrimi",  230,  9f,  0f,     46),   // tünel (sol) / üst yol (sağ)
        new Sec("Sarkaclar",  170,  8f,  0f,     30),   // sallanan dev kartopları
        new Sec("Tunel",      150,  9f,  0f,     22, tun: true),
        new Sec("BuzGiris",    50, 12f,  0.05f,  22),
        new Sec("BuzUcurum",  170, 13f,  0.16f,  20, noLeft: true),
        new Sec("BuzCikis",    50, 12f,  0f,     24),
        new Sec("Slalom",     210, 13f,  0f,     34),   // kayak kapıları: içinden geçen hızlanır
        new Sec("YolAyrimi2", 200, 11f,  0f,     44),   // ters: üst yol (sol) / buzlu tünel (sağ)
        new Sec("DikInis",    200, 16f,  0f,     32),
        new Sec("Bitis",       70,  4f,  0f,     36),
        new Sec("Koy",        260,  1f,  0f,     70),
    };

    // Çalışma verisi
    static Vector3[] pkPos, pkFwd, pkRight, pkUp;
    static float[] pkWidth, pkYaw;
    static bool[] pkTunnel, pkNoLeft;
    static float[] secStart;
    static System.Random pkRng;

    [MenuItem("Kartopu/Parkur Pisti Kur (Online)")]
    public static void BuildParkourOnline()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        var mats = CreateMaterials();
        EnsureFolder(ParkourFolder);
        EnsureFxResources();
        pkRng = new System.Random(2026);

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = CozySky;
        RenderSettings.fogStartDistance = 90f;
        RenderSettings.fogEndDistance = 330f;

        GeneratePath();
        float length = (pkPos.Length - 1) * PkStep;

        // ---------- Malzemeler ----------
        Shader lit = FindLitShader();
        var snowTex = MakeSnowTexture();
        SaveAsset(snowTex, ParkourFolder + "/KarDoku.asset");
        EnsureFolder(CozyFolder);
        BuildAccessories(); // taç vb. → Resources/Aksesuarlar
        var trackMat = MakeMaterial(lit, Color.white, 0.25f);
        trackMat.mainTexture = snowTex;
        SaveAsset(trackMat, ParkourFolder + "/PistKar.mat");
        var wallMat = MakeMaterial(lit, new Color(0.78f, 0.85f, 0.95f), 0.15f);
        SaveAsset(wallMat, ParkourFolder + "/Duvar.mat");
        var tunnelMat = MakeMaterial(lit, new Color(0.45f, 0.55f, 0.72f), 0.3f);
        SaveAsset(tunnelMat, ParkourFolder + "/Tunel.mat");
        var iceMat = MakeMaterial(lit, new Color(0.66f, 0.86f, 1f), 0.95f);
        SaveAsset(iceMat, ParkourFolder + "/Buz.mat");
        var mudMat = MakeMaterial(lit, new Color(0.36f, 0.26f, 0.18f), 0.35f);
        SaveAsset(mudMat, ParkourFolder + "/Camur.mat");
        var rampMat = MakeMaterial(lit, new Color(0.55f, 0.38f, 0.22f), 0.2f);
        SaveAsset(rampMat, ParkourFolder + "/Rampa.mat");

        var root = new GameObject("Parkur");

        // ---------- Zemin ----------
        var surfMesh = BuildPkSurface(0f, length, -999f, 999f, 0f, uvScale: 4f, name: "PistMesh");
        SaveAsset(surfMesh, ParkourFolder + "/PistMesh.asset");
        var track = new GameObject("Pist");
        track.transform.SetParent(root.transform, false);
        track.AddComponent<MeshFilter>().sharedMesh = surfMesh;
        track.AddComponent<MeshRenderer>().sharedMaterial = trackMat;
        track.AddComponent<MeshCollider>().sharedMesh = surfMesh;

        // ---------- Pist verisi (checkpoint, zemin bölgeleri) ----------
        var pathGo = new GameObject("PistYolu");
        pathGo.transform.SetParent(root.transform, false);
        var path = pathGo.AddComponent<TrackPath>();
        path.step = PkStep;
        path.points = pkPos;
        path.rights = pkRight;
        path.widths = pkWidth;
        path.yaws = pkYaw;
        var cps = new List<float>();
        for (int k = 1; k < Sections.Length - 1; k++) cps.Add(secStart[k] + 3f);
        cps.Add(S("AcikYamac") + 140f);
        cps.Add(S("BuzUcurum") + 85f);
        cps.Add(S("Slalom") + 110f);
        cps.Sort();
        path.checkpoints = cps.ToArray();
        path.finishDistance = S("Bitis") + 20f;

        var zones = new List<SurfaceZone>
        {
            // Orman virajlarının iç tarafı: kısa ama çamurlu kestirme (GDD)
            new SurfaceZone { from = S("OrmanSol") + 30, to = S("OrmanSol") + 150, latMin = -16, latMax = -6, surface = TrackSurface.Camur },
            new SurfaceZone { from = S("OrmanSag") + 30, to = S("OrmanSag") + 150, latMin = 6, latMax = 16, surface = TrackSurface.Camur },
            // Buz geçidi
            new SurfaceZone { from = S("BuzGiris"), to = End("BuzCikis"), latMin = -40, latMax = 40, surface = TrackSurface.Buz },
            // İkinci yol ayrımında sağdaki tünel buzlu ve hızlı
            new SurfaceZone { from = S("YolAyrimi2") + SplitMargin, to = End("YolAyrimi2") - SplitMargin, latMin = 1.6f, latMax = 30, surface = TrackSurface.Buz },
        };
        path.zones = zones.ToArray();
        foreach (var z in zones)
        {
            var m = BuildPkSurface(z.from, z.to, z.latMin, z.latMax, 0.03f, uvScale: 4f, name: "Bolge" + z.surface);
            SaveAsset(m, ParkourFolder + $"/Bolge_{z.surface}_{(int)z.from}.asset");
            var go = new GameObject(z.surface == TrackSurface.Buz ? "BuzZemin" : "Camur");
            go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            go.AddComponent<MeshRenderer>().sharedMaterial = z.surface == TrackSurface.Buz ? iceMat : mudMat;
        }

        // ---------- Duvarlar, tünel ----------
        BuildPkWalls(root.transform, wallMat, tunnelMat, mats.snow, length);

        // ---------- Başlangıç / bitiş ----------
        var spawn = new GameObject("BaslangicNoktasi");
        spawn.transform.SetPositionAndRotation(Pos(12f), Quaternion.Euler(0f, Yaw(12f), 0f));
        spawn.AddComponent<SpawnArea>();
        PkStripe(root.transform, "BaslangicCizgisi", 17f, 14f, mats.line);
        BuildFinish(root.transform, mats.line, path.finishDistance);

        // ---------- Rampalar + kütükler ----------
        var prefabs = CreateParkourPrefabs(mats);
        var obstacles = new GameObject("Engeller");
        var piles = new GameObject("KarYiginlari");
        var boxes = new GameObject("BuffKutulari");
        var decor = new GameObject("Dekor");
        BuildRamp(root.transform, rampMat, S("AcikYamac") + 205f, 0f, 10f, 6f, 1.4f);        // yamaçta küçük eğlence rampası
        BuildRamp(root.transform, rampMat, S("Rampa") + 25f, 0f, 16f, 7f, 1.9f);             // kütük atlama
        LogRow(prefabs.kutuk, obstacles.transform, S("Rampa") + 41f);
        BuildRamp(root.transform, rampMat, S("DikInis") + 110f, 0f, 16f, 7f, 1.9f);
        LogRow(prefabs.kutuk, obstacles.transform, S("DikInis") + 126f);

        // ---------- Yeni bölümler: yol ayrımları, sarkaçlar, slalom ----------
        // Tüneller alçak tavanlı: ilkine Büyük top, ikincisine Dev top sığmaz → üst yola mecbur
        BuildSplit(root.transform, prefabs, mats, wallMat, tunnelMat, rampMat, "YolAyrimi", tunnelLeft: true,
                   obstacles.transform, piles.transform, boxes.transform, maxBall: 1.6f);
        BuildSplit(root.transform, prefabs, mats, wallMat, tunnelMat, rampMat, "YolAyrimi2", tunnelLeft: false,
                   obstacles.transform, piles.transform, boxes.transform, maxBall: 2.6f);
        BuildIceCastle(root.transform, mats, "BuzKale", obstacles.transform, piles.transform, prefabs);
        BuildPendulums(root.transform, mats, "Sarkaclar");
        BuildSlalom(root.transform, mats, "Slalom");

        // ---------- Engeller, kar yığınları, buff kutuları ----------
        PopulateTrack(prefabs, obstacles.transform, piles.transform, boxes.transform, decor.transform);

        // ---------- Köy finali ----------
        BuildVillageField(mats, S("Koy"), length);

        // ---------- Uzak vadi (ufuk boş kalmasın) ----------
        float minY = float.MaxValue;
        foreach (var p in pkPos) minY = Mathf.Min(minY, p.y);
        var valley = GameObject.CreatePrimitive(PrimitiveType.Plane);
        valley.name = "Vadi";
        Object.DestroyImmediate(valley.GetComponent<Collider>());
        valley.transform.position = new Vector3(pkPos[pkPos.Length / 2].x, minY - 45f, pkPos[pkPos.Length / 2].z);
        valley.transform.localScale = new Vector3(600f, 1f, 600f);
        valley.GetComponent<Renderer>().sharedMaterial = mats.snow;

        // ---------- Ağ + kamera ----------
        SetupCozyLighting();
        var nmGo = CreateNetworking(mats);
        var cam = Camera.main;
        cam.farClipPlane = 900f;
        cam.transform.position = Pos(0f) + Vector3.up * 6f - Fwd(0f) * 8f;
        cam.transform.LookAt(Pos(20f));

        FinalizeNetworkScene(scene, ParkourScene);
        PlayerSettings.runInBackground = true;
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = nmGo;
        Debug.Log($"Kartopu: parkur kuruldu → {ParkourScene}  (uzunluk {length:0} m, düşüş {pkPos[0].y - minY:0} m)");
    }

    // ======================================================================
    // Yol
    // ======================================================================

    static void GeneratePath()
    {
        float total = 0f;
        secStart = new float[Sections.Length + 1];
        for (int k = 0; k < Sections.Length; k++) { secStart[k] = total; total += Sections[k].len; }
        secStart[Sections.Length] = total;

        int n = Mathf.CeilToInt(total / PkStep) + 1;
        var slope = new float[n]; var turn = new float[n]; var width = new float[n];
        pkTunnel = new bool[n]; pkNoLeft = new bool[n];
        for (int i = 0; i < n; i++)
        {
            float d = i * PkStep;
            int k = 0;
            while (k < Sections.Length - 1 && d >= secStart[k + 1]) k++;
            slope[i] = Sections[k].slope; turn[i] = Sections[k].turn; width[i] = Sections[k].width;
            pkTunnel[i] = Sections[k].tunnel; pkNoLeft[i] = Sections[k].noLeftWall;
        }
        // Geçişler yumuşak olsun (2 kez ~30 m'lik ortalama)
        for (int pass = 0; pass < 2; pass++) { slope = Smooth(slope, 8); turn = Smooth(turn, 8); width = Smooth(width, 8); }

        pkPos = new Vector3[n]; pkFwd = new Vector3[n]; pkRight = new Vector3[n]; pkUp = new Vector3[n];
        pkWidth = width; pkYaw = new float[n];
        float yaw = 0f;
        Vector3 p = Vector3.zero;
        for (int i = 0; i < n; i++)
        {
            float s = slope[i] * Mathf.Deg2Rad, h = yaw * Mathf.Deg2Rad;
            Vector3 f = new Vector3(Mathf.Sin(h) * Mathf.Cos(s), -Mathf.Sin(s), Mathf.Cos(h) * Mathf.Cos(s));
            Vector3 r = new Vector3(Mathf.Cos(h), 0f, -Mathf.Sin(h));
            pkPos[i] = p; pkFwd[i] = f; pkRight[i] = r; pkUp[i] = Vector3.Cross(f, r).normalized; pkYaw[i] = yaw;
            p += f * PkStep;
            yaw += turn[i] * PkStep;
        }
    }

    static float[] Smooth(float[] a, int radius)
    {
        var o = new float[a.Length];
        for (int i = 0; i < a.Length; i++)
        {
            float sum = 0f; int c = 0;
            for (int j = i - radius; j <= i + radius; j++) { sum += a[Mathf.Clamp(j, 0, a.Length - 1)]; c++; }
            o[i] = sum / c;
        }
        return o;
    }

    static int Idx(float d, out float frac)
    {
        float f = Mathf.Clamp(d / PkStep, 0f, pkPos.Length - 1.001f);
        int i = Mathf.FloorToInt(f);
        frac = f - i;
        return i;
    }
    static Vector3 Pos(float d) { int i = Idx(d, out float t); return Vector3.Lerp(pkPos[i], pkPos[i + 1], t); }
    static Vector3 Fwd(float d) { int i = Idx(d, out float t); return Vector3.Slerp(pkFwd[i], pkFwd[i + 1], t).normalized; }
    static Vector3 Right(float d) { int i = Idx(d, out float t); return Vector3.Slerp(pkRight[i], pkRight[i + 1], t).normalized; }
    static Vector3 Up(float d) { int i = Idx(d, out float t); return Vector3.Slerp(pkUp[i], pkUp[i + 1], t).normalized; }
    static float Width(float d) { int i = Idx(d, out float t); return Mathf.Lerp(pkWidth[i], pkWidth[i + 1], t); }
    static float Yaw(float d) { int i = Idx(d, out float t); return Mathf.Lerp(pkYaw[i], pkYaw[i + 1], t); }
    static Vector3 World(float d, float lat, float h = 0f) => Pos(d) + Right(d) * lat + Up(d) * h;
    static Quaternion Frame(float d) => Quaternion.LookRotation(Fwd(d), Up(d));

    // ======================================================================
    // Mesh'ler
    // ======================================================================

    /// <summary>Pist yüzeyi (ya da bir bölgesi). lat aralığı pist genişliğine kırpılır.</summary>
    static Mesh BuildPkSurface(float from, float to, float latMin, float latMax, float lift, float uvScale, string name)
    {
        var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
        int i0 = Mathf.Clamp(Mathf.FloorToInt(from / PkStep), 0, pkPos.Length - 1);
        int i1 = Mathf.Clamp(Mathf.CeilToInt(to / PkStep), 0, pkPos.Length - 1);
        for (int i = i0; i <= i1; i++)
        {
            float half = pkWidth[i] * 0.5f;
            float a = Mathf.Max(latMin, -half), b = Mathf.Min(latMax, half);
            Vector3 o = pkPos[i] + pkUp[i] * lift;
            verts.Add(o + pkRight[i] * a);
            verts.Add(o + pkRight[i] * b);
            float v = i * PkStep / uvScale;
            uvs.Add(new Vector2(a / uvScale, v));
            uvs.Add(new Vector2(b / uvScale, v));
            if (i > i0)
            {
                int k = verts.Count - 4;
                tris.AddRange(new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 });
            }
        }
        var m = new Mesh { name = name };
        m.SetVertices(verts); m.SetUVs(0, uvs); m.SetTriangles(tris, 0);
        m.RecalculateNormals(); m.RecalculateBounds();
        return m;
    }

    static void BuildPkWalls(Transform root, Material wallMat, Material tunnelMat, Material snowMat, float length)
    {
        var parent = new GameObject("Duvarlar").transform;
        parent.SetParent(root, false);
        const float chunk = 6f;
        for (float d0 = 0f; d0 < length - 0.01f; d0 += chunk)
        {
            float d1 = Mathf.Min(d0 + chunk, length);
            int i = Idx((d0 + d1) * 0.5f, out _);
            bool tunnel = pkTunnel[i];
            float height = tunnel ? 8.5f : 2.5f;
            foreach (int side in new[] { -1, 1 })
            {
                if (side < 0 && pkNoLeft[i]) continue; // korkuluksuz uçurum
                Vector3 a = Pos(d0) + Right(d0) * side * (Width(d0) * 0.5f + 0.3f);
                Vector3 b = Pos(d1) + Right(d1) * side * (Width(d1) * 0.5f + 0.3f);
                Vector3 up = Up((d0 + d1) * 0.5f);
                Box(parent, "Duvar", (a + b) * 0.5f + up * (height * 0.5f - 0.3f),
                    Quaternion.LookRotation(b - a, up), new Vector3(0.6f, height, (b - a).magnitude + 0.5f),
                    tunnel ? tunnelMat : wallMat, collider: true);
            }
            if (tunnel)
            {
                float dm = (d0 + d1) * 0.5f;
                Vector3 c = Pos(dm) + Up(dm) * 8.6f;
                Box(parent, "TunelTavan", c, Frame(dm), new Vector3(Width(dm) + 1.8f, 0.8f, d1 - d0 + 0.5f), tunnelMat, collider: true);
                Box(parent, "TavanKar", c + Up(dm) * 0.55f, Frame(dm), new Vector3(Width(dm) + 2.4f, 0.4f, d1 - d0 + 0.5f), snowMat, collider: false);
            }
        }
        // Tünel ağzı (kemer)
        for (int k = 0; k < Sections.Length; k++)
        {
            if (!Sections[k].tunnel) continue;
            foreach (float d in new[] { secStart[k] + 1f, secStart[k + 1] - 1f })
            {
                float w = Width(d);
                Box(parent, "TunelKemer", Pos(d) + Up(d) * 9.6f, Frame(d), new Vector3(w + 4f, 2.2f, 1.5f), snowMat, collider: false);
                foreach (int side in new[] { -1, 1 })
                    Box(parent, "TunelKolon", Pos(d) + Right(d) * side * (w * 0.5f + 1f) + Up(d) * 4.5f, Frame(d),
                        new Vector3(2f, 9f, 1.5f), snowMat, collider: false);
            }
        }
        // Baş ve sonda kapalı duvar
        float end = length;
        Box(parent, "SonDuvar", Pos(end) + Up(end) * 3f + Fwd(end) * 0.5f, Frame(end), new Vector3(Width(end) + 2f, 6f, 1f), wallMat, collider: true);
        Box(parent, "SonKarYigini", Pos(end) + Up(end) * 1.5f - Fwd(end) * 1.5f, Frame(end), new Vector3(Width(end), 3f, 3f), snowMat, collider: false);
        Box(parent, "BasDuvar", Pos(0f) + Up(0f) * 2f - Fwd(0f) * 0.5f, Frame(0f), new Vector3(Width(0f) + 2f, 4f, 1f), wallMat, collider: true);
    }

    static GameObject Box(Transform parent, string name, Vector3 pos, Quaternion rot, Vector3 size, Material mat, bool collider)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(pos, rot);
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
        go.isStatic = true;
        return go;
    }

    static void PkStripe(Transform parent, string name, float d, float width, Material mat)
    {
        var s = Box(parent, name, Pos(d) + Up(d) * 0.03f, Frame(d), new Vector3(width, 0.02f, 0.7f), mat, collider: false);
        s.isStatic = false;
    }

    static void BuildFinish(Transform root, Material lineMat, float d)
    {
        float w = Width(d);
        var finish = Box(root, "BitisCizgisi", Pos(d) + Up(d) * 0.03f, Frame(d), new Vector3(w, 0.02f, 0.8f), lineMat, collider: false);
        finish.isStatic = false;
        var fl = finish.AddComponent<FinishLine>();
        fl.direction = new Vector3(Fwd(d).x, 0f, Fwd(d).z).normalized;
        fl.halfWidth = w * 0.5f;

        var bannerMat = MakeMaterial(FindLitShader(), new Color(0.9f, 0.3f, 0.3f), 0.2f);
        SaveAsset(bannerMat, ParkourFolder + "/Bitis.mat");
        foreach (int side in new[] { -1, 1 })
            Box(root, "BitisDirek", Pos(d) + Right(d) * side * (w * 0.5f - 0.5f) + Vector3.up * 3.5f, Quaternion.Euler(0f, Yaw(d), 0f),
                new Vector3(0.7f, 7f, 0.7f), bannerMat, collider: true);
        Box(root, "BitisPankart", Pos(d) + Vector3.up * 7.3f, Quaternion.Euler(0f, Yaw(d), 0f), new Vector3(w, 1.4f, 0.3f), bannerMat, collider: false);
    }

    /// <summary>Kama şeklinde rampa (yüzeye oturur, ön kenarı zeminle aynı hizada).</summary>
    static void BuildRamp(Transform root, Material mat, float d, float lat, float width, float length, float height)
    {
        float hw = width * 0.5f;
        var v = new[]
        {
            new Vector3(-hw, 0f, 0f), new Vector3(hw, 0f, 0f),             // ön alt
            new Vector3(-hw, 0f, length), new Vector3(hw, 0f, length),     // arka alt
            new Vector3(-hw, height, length), new Vector3(hw, height, length) // arka üst
        };
        var t = new[]
        {
            0, 4, 1, 1, 4, 5,   // eğimli yüz
            2, 3, 4, 3, 5, 4,   // arka yüz
            0, 2, 4,            // sol
            1, 5, 3,            // sağ
        };
        // Düz gölgelendirme için üçgenleri ayır
        var fv = new Vector3[t.Length]; var ft = new int[t.Length];
        for (int i = 0; i < t.Length; i++) { fv[i] = v[t[i]]; ft[i] = i; }
        var mesh = new Mesh { name = "Rampa", vertices = fv, triangles = ft };
        mesh.RecalculateNormals(); mesh.RecalculateBounds();
        SaveAsset(mesh, ParkourFolder + $"/Rampa_{(int)d}.asset");

        var go = new GameObject("Rampa");
        go.transform.SetParent(root, false);
        go.transform.SetPositionAndRotation(World(d, lat, -0.02f), Frame(d));
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        go.AddComponent<MeshCollider>().sharedMesh = mesh;
        // Rampa üstü kar şeridi
        var snow = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.DestroyImmediate(snow.GetComponent<Collider>());
        snow.transform.SetParent(go.transform, false);
        float slopeLen = Mathf.Sqrt(length * length + height * height);
        snow.transform.localPosition = new Vector3(0f, height * 0.5f + 0.03f, length * 0.5f);
        snow.transform.localRotation = Quaternion.Euler(-Mathf.Atan2(height, length) * Mathf.Rad2Deg, 0f, 0f);
        snow.transform.localScale = new Vector3(width * 0.6f, 0.04f, slopeLen);
        snow.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/Kar.mat");
    }

    // ======================================================================
    // Prefab'lar
    // ======================================================================

    struct PkPrefabs
    {
        public GameObject tas, kaya, agac, agacSus, kutuk, yigin, kutu, kardanAdam, cit, kulube;
    }

    static PkPrefabs CreateParkourPrefabs(Mats mats)
    {
        var old = CreateObstaclePrefabs(); // Tas, Kaya, Agac (ağlı)
        Shader lit = FindLitShader();
        var bark = GetOrCreateMaterial(lit, Folder + "/Kabuk.mat", new Color(0.4f, 0.27f, 0.17f), 0.1f);
        var leaf = GetOrCreateMaterial(lit, Folder + "/Yaprak.mat", new Color(0.2f, 0.45f, 0.3f), 0.1f);
        var leafDark = GetOrCreateMaterial(lit, ParkourFolder + "/YaprakKoyu.mat", new Color(0.13f, 0.33f, 0.22f), 0.1f);
        var wood = GetOrCreateMaterial(lit, ParkourFolder + "/Tahta.mat", new Color(0.55f, 0.36f, 0.2f), 0.15f);
        var roof = GetOrCreateMaterial(lit, ParkourFolder + "/Cati.mat", new Color(0.75f, 0.22f, 0.2f), 0.2f);
        var dark = GetOrCreateMaterial(lit, ParkourFolder + "/Koyu.mat", new Color(0.12f, 0.12f, 0.14f), 0.3f);
        var carrot = GetOrCreateMaterial(lit, ParkourFolder + "/Havuc.mat", new Color(1f, 0.5f, 0.1f), 0.3f);
        var snowPile = GetOrCreateMaterial(lit, ParkourFolder + "/KarYigini.mat", new Color(0.97f, 0.985f, 1f), 0.55f);
        snowPile.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(ParkourFolder + "/KarDoku.asset");
        var gold = GetOrCreateMaterial(lit, ParkourFolder + "/BuffKutu.mat", new Color(1f, 0.75f, 0.2f), 0.7f);
        gold.EnableKeyword("_EMISSION");
        gold.SetColor("_EmissionColor", new Color(1f, 0.6f, 0.1f) * 1.2f);
        EditorUtility.SetDirty(gold);
        EditorUtility.SetDirty(snowPile);

        var p = new PkPrefabs { tas = old[0], kaya = old[1] };

        // Engel ağaç (çarpılır, kırılmaz → ağ gerekmez) ve dekor ağaç (çarpışmasız)
        p.agac = KenneyObstacleTree(mats.snow) ?? SavePrefab(MakeTree(bark, leaf, leafDark, true), "AgacEngel");
        p.agacSus = SavePrefab(MakeTree(bark, leaf, leafDark, false), "AgacDekor");

        // Kütük: yatık gövde
        var kutuk = new GameObject("Kutuk");
        var log = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        log.transform.SetParent(kutuk.transform, false);
        log.transform.localPosition = new Vector3(0f, 0.45f, 0f);
        log.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        log.transform.localScale = new Vector3(0.9f, 2.6f, 0.9f);
        log.GetComponent<Renderer>().sharedMaterial = bark;
        kutuk.AddComponent<NetworkObject>();
        kutuk.AddComponent<Obstacle>().ApplyPreset(ObstacleType.Kutuk);
        kutuk.AddComponent<ObstacleNetSync>();
        p.kutuk = SavePrefab(kutuk, "Kutuk");

        // Kar yığını: üst üste binmiş yumuşak tümsekler + etrafta kartopları
        var yigin = new GameObject("KarYigini");
        var trig = yigin.AddComponent<BoxCollider>();
        trig.isTrigger = true;
        trig.center = new Vector3(0f, 0.8f, 0f);
        trig.size = new Vector3(5.5f, 2.4f, 5.5f);
        var vis = new GameObject("Gorsel");
        vis.transform.SetParent(yigin.transform, false);
        Part(vis, PrimitiveType.Sphere, new Vector3(0f, 0f, 0f), new Vector3(5f, 1.7f, 5f), snowPile);
        Part(vis, PrimitiveType.Sphere, new Vector3(1.2f, 0.45f, 0.6f), new Vector3(2.6f, 1.6f, 2.4f), snowPile);
        Part(vis, PrimitiveType.Sphere, new Vector3(-1.1f, 0.35f, -0.7f), new Vector3(2.4f, 1.4f, 2.6f), snowPile);
        Part(vis, PrimitiveType.Sphere, new Vector3(-0.3f, 0.75f, 0.9f), new Vector3(1.8f, 1.3f, 1.8f), snowPile);
        Part(vis, PrimitiveType.Sphere, new Vector3(0.4f, 1.05f, -0.2f), new Vector3(1.3f, 1f, 1.3f), snowPile);
        for (int i = 0; i < 7; i++)
        {
            float a = i / 7f * Mathf.PI * 2f;
            float r = 2.6f + (i % 2) * 0.4f;
            float sc = 0.3f + (i % 3) * 0.12f;
            Part(vis, PrimitiveType.Sphere, new Vector3(Mathf.Cos(a) * r, sc * 0.3f, Mathf.Sin(a) * r), Vector3.one * sc, snowPile);
        }
        var pileComp = yigin.AddComponent<SnowPile>();
        pileComp.visual = vis.transform;
        p.yigin = SavePrefab(yigin, "KarYigini");

        // Buff kutusu: dönen altın küp + "?"
        var kutu = new GameObject("BuffKutusu");
        var bc = kutu.AddComponent<BoxCollider>();
        bc.isTrigger = true;
        bc.center = new Vector3(0f, 1.3f, 0f);
        bc.size = new Vector3(2.4f, 2.6f, 2.4f);
        var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.DestroyImmediate(cube.GetComponent<Collider>());
        cube.name = "Gorsel";
        cube.transform.SetParent(kutu.transform, false);
        cube.transform.localPosition = new Vector3(0f, 1.4f, 0f);
        cube.transform.localRotation = Quaternion.Euler(35f, 45f, 0f);
        cube.transform.localScale = Vector3.one * 1.3f;
        cube.GetComponent<Renderer>().sharedMaterial = gold;
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font)
            foreach (var dir in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
            {
                var q = new GameObject("Soru");
                q.transform.SetParent(cube.transform, false);
                q.transform.localPosition = dir * 0.51f;
                q.transform.localRotation = Quaternion.LookRotation(-dir);
                var tm = q.AddComponent<TextMesh>();
                tm.text = "?"; tm.font = font; tm.fontSize = 64; tm.characterSize = 0.035f;
                tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = Color.white;
                q.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            }
        kutu.AddComponent<NetworkObject>();
        kutu.AddComponent<BuffBox>().visual = cube.transform;
        kutu.AddComponent<BuffBoxNetSync>();
        p.kutu = SavePrefab(kutu, "BuffKutusu");

        // Köy: kardan adam
        var adam = new GameObject("KardanAdam");
        var cap = adam.AddComponent<CapsuleCollider>();
        cap.center = new Vector3(0f, 1f, 0f); cap.height = 2f; cap.radius = 0.5f;
        Part(adam, PrimitiveType.Sphere, new Vector3(0f, 0.45f, 0f), Vector3.one * 0.95f, mats.snow);
        Part(adam, PrimitiveType.Sphere, new Vector3(0f, 1.15f, 0f), Vector3.one * 0.7f, mats.snow);
        Part(adam, PrimitiveType.Sphere, new Vector3(0f, 1.7f, 0f), Vector3.one * 0.48f, mats.snow);
        Part(adam, PrimitiveType.Cylinder, new Vector3(0f, 1.7f, -0.3f), new Vector3(0.08f, 0.15f, 0.08f), carrot, new Vector3(90f, 0f, 0f));
        Part(adam, PrimitiveType.Sphere, new Vector3(0.1f, 1.8f, -0.21f), Vector3.one * 0.07f, dark);
        Part(adam, PrimitiveType.Sphere, new Vector3(-0.1f, 1.8f, -0.21f), Vector3.one * 0.07f, dark);
        Part(adam, PrimitiveType.Cylinder, new Vector3(0f, 2.02f, 0f), new Vector3(0.38f, 0.14f, 0.38f), dark);
        adam.AddComponent<NetworkObject>();
        adam.AddComponent<Obstacle>().ApplyPreset(ObstacleType.KardanAdam);
        adam.AddComponent<ObstacleNetSync>();
        p.kardanAdam = SavePrefab(adam, "KardanAdam");

        // Çit
        var cit = new GameObject("Cit");
        var cbc = cit.AddComponent<BoxCollider>();
        cbc.center = new Vector3(0f, 0.6f, 0f); cbc.size = new Vector3(4f, 1.2f, 0.3f);
        Part(cit, PrimitiveType.Cube, new Vector3(-1.9f, 0.6f, 0f), new Vector3(0.18f, 1.2f, 0.18f), wood);
        Part(cit, PrimitiveType.Cube, new Vector3(1.9f, 0.6f, 0f), new Vector3(0.18f, 1.2f, 0.18f), wood);
        Part(cit, PrimitiveType.Cube, new Vector3(0f, 0.85f, 0f), new Vector3(4f, 0.15f, 0.08f), wood);
        Part(cit, PrimitiveType.Cube, new Vector3(0f, 0.45f, 0f), new Vector3(4f, 0.15f, 0.08f), wood);
        Part(cit, PrimitiveType.Cube, new Vector3(0f, 0.97f, 0f), new Vector3(4f, 0.08f, 0.12f), mats.snow);
        cit.AddComponent<NetworkObject>();
        cit.AddComponent<Obstacle>().ApplyPreset(ObstacleType.Cit);
        cit.AddComponent<ObstacleNetSync>();
        p.cit = SavePrefab(cit, "Cit");

        // Kulübe
        var kulube = new GameObject("Kulube");
        var kbc = kulube.AddComponent<BoxCollider>();
        kbc.center = new Vector3(0f, 1.5f, 0f); kbc.size = new Vector3(4f, 3f, 4f);
        Part(kulube, PrimitiveType.Cube, new Vector3(0f, 1.25f, 0f), new Vector3(4f, 2.5f, 4f), wood);
        Part(kulube, PrimitiveType.Cube, new Vector3(-1.05f, 3.05f, 0f), new Vector3(2.6f, 0.25f, 4.6f), roof, new Vector3(0f, 0f, 35f));
        Part(kulube, PrimitiveType.Cube, new Vector3(1.05f, 3.05f, 0f), new Vector3(2.6f, 0.25f, 4.6f), roof, new Vector3(0f, 0f, -35f));
        Part(kulube, PrimitiveType.Cube, new Vector3(-1.05f, 3.22f, 0f), new Vector3(2.4f, 0.15f, 4.4f), mats.snow, new Vector3(0f, 0f, 35f));
        Part(kulube, PrimitiveType.Cube, new Vector3(1.05f, 3.22f, 0f), new Vector3(2.4f, 0.15f, 4.4f), mats.snow, new Vector3(0f, 0f, -35f));
        Part(kulube, PrimitiveType.Cube, new Vector3(0f, 0.8f, -2.01f), new Vector3(1f, 1.6f, 0.05f), dark);
        Part(kulube, PrimitiveType.Cube, new Vector3(1.2f, 1.6f, -2.01f), new Vector3(0.7f, 0.6f, 0.05f), GetOrCreateMaterial(lit, ParkourFolder + "/Pencere.mat", new Color(1f, 0.85f, 0.4f), 0.4f));
        kulube.AddComponent<NetworkObject>();
        kulube.AddComponent<Obstacle>().ApplyPreset(ObstacleType.Kulube);
        kulube.AddComponent<ObstacleNetSync>();
        p.kulube = SavePrefab(kulube, "Kulube");

        return p;
    }

    /// <summary>Çarpışmasız görsel parça ekle.</summary>
    static void Part(GameObject parent, PrimitiveType type, Vector3 pos, Vector3 scale, Material m)
        => Part(parent, type, pos, scale, m, Vector3.zero);

    static void Part(GameObject parent, PrimitiveType type, Vector3 pos, Vector3 scale, Material m, Vector3 euler)
    {
        var s = GameObject.CreatePrimitive(type);
        Object.DestroyImmediate(s.GetComponent<Collider>());
        s.transform.SetParent(parent.transform, false);
        s.transform.localPosition = pos; s.transform.localScale = scale; s.transform.localEulerAngles = euler;
        s.GetComponent<Renderer>().sharedMaterial = m;
    }

    static GameObject MakeTree(Material bark, Material leaf, Material leafDark, bool solid)
    {
        var tree = new GameObject(solid ? "AgacEngel" : "AgacDekor");
        var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        trunk.name = "Govde";
        trunk.transform.SetParent(tree.transform, false);
        trunk.transform.localPosition = new Vector3(0f, 1.2f, 0f);
        trunk.transform.localScale = new Vector3(0.6f, 1.2f, 0.6f);
        trunk.GetComponent<Renderer>().sharedMaterial = bark;
        if (!solid) Object.DestroyImmediate(trunk.GetComponent<Collider>());
        // Çam görünümü: daralan üç katman
        float[] ys = { 2.6f, 3.9f, 5f };
        float[] ss = { 3.2f, 2.4f, 1.5f };
        for (int i = 0; i < 3; i++)
        {
            var c = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(c.GetComponent<Collider>());
            c.transform.SetParent(tree.transform, false);
            c.transform.localPosition = new Vector3(0f, ys[i], 0f);
            c.transform.localScale = new Vector3(ss[i], ss[i] * 0.75f, ss[i]);
            c.GetComponent<Renderer>().sharedMaterial = i == 1 ? leafDark : leaf;
        }
        // Tepede kar
        var cap = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Object.DestroyImmediate(cap.GetComponent<Collider>());
        cap.transform.SetParent(tree.transform, false);
        cap.transform.localPosition = new Vector3(0f, 5.45f, 0f);
        cap.transform.localScale = new Vector3(1.1f, 0.5f, 1.1f);
        cap.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/Kar.mat");
        if (solid) tree.AddComponent<Obstacle>().ApplyPreset(ObstacleType.Agac);
        return tree;
    }

    static GameObject SavePrefab(GameObject go, string name)
    {
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, ParkourFolder + "/" + name + ".prefab");
        Object.DestroyImmediate(go);
        return prefab;
    }

    // ======================================================================
    // Yerleşim
    // ======================================================================

    static float R(float a, float b) => Mathf.Lerp(a, b, (float)pkRng.NextDouble());

    static readonly List<Vector2> reserved = new List<Vector2>(); // (d, yarıçap): rampa, buff sırası vb.

    static bool IsFree(float d) { foreach (var r in reserved) if (Mathf.Abs(d - r.x) < r.y) return false; return true; }

    static GameObject Put(GameObject prefab, Transform parent, float d, float lat, float scale = 1f, bool alignToSurface = true)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        go.transform.SetParent(parent, true);
        float localY = prefab.transform.position.y;
        Quaternion yawRand = Quaternion.Euler(0f, R(0f, 360f), 0f);
        Quaternion rot = alignToSurface ? Quaternion.LookRotation(Fwd(d), Up(d)) * yawRand
                                        : Quaternion.Euler(0f, Yaw(d), 0f) * yawRand;
        go.transform.SetPositionAndRotation(World(d, lat) + (alignToSurface ? Up(d) : Vector3.up) * localY, rot);
        go.transform.localScale = prefab.transform.localScale * scale;
        return go;
    }

    static float RandLat(float d, float margin) { float h = Width(d) * 0.5f - margin; return R(-h, h); }

    static void LogRow(GameObject kutuk, Transform parent, float d)
    {
        float h = Width(d) * 0.5f - 1f;
        for (float lat = -h + 2.6f; lat <= h - 2.4f; lat += 5.4f)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(kutuk);
            go.transform.SetParent(parent, true);
            go.transform.SetPositionAndRotation(World(d, lat), Frame(d));
        }
    }

    static void Scatter(GameObject prefab, Transform parent, int count, float from, float to, float margin, float sMin, float sMax, bool align = true)
    {
        int placed = 0, tries = 0;
        while (placed < count && tries++ < count * 20)
        {
            float d = R(from, to);
            if (!IsFree(d)) continue;
            Put(prefab, parent, d, RandLat(d, margin), R(sMin, sMax), align);
            placed++;
        }
    }

    static void PopulateTrack(PkPrefabs p, Transform obstacles, Transform piles, Transform boxes, Transform decor)
    {
        reserved.Clear();
        // Rampa bölgeleri ve buff sıraları boş kalsın
        reserved.Add(new Vector2(S("AcikYamac") + 210f, 12f));
        reserved.Add(new Vector2(S("Rampa") + 38f, 22f));
        reserved.Add(new Vector2(S("DikInis") + 123f, 22f));
        // Yol ayrımları, sarkaçlar ve slalom kendi içeriğini kurar: rastgele engel serpilmesin
        foreach (var n in new[] { "YolAyrimi", "Sarkaclar", "Slalom", "YolAyrimi2", "BuzKale" })
            reserved.Add(new Vector2((S(n) + End(n)) * 0.5f, (End(n) - S(n)) * 0.5f));

        float[] buffRows = { S("AcikYamac") + 120f, S("Rampa") + 75f, S("OrmanSol") + 110f, S("Sarkaclar") + 15f, S("Tunel") + 75f,
                             S("BuzUcurum") + 40f, S("Slalom") + 8f, S("DikInis") + 60f, S("DikInis") + 170f };
        foreach (float d in buffRows)
        {
            reserved.Add(new Vector2(d, 6f));
            float w = Width(d);
            foreach (float f in new[] { -0.3f, -0.1f, 0.1f, 0.3f })
                Put(p.kutu, boxes, d, f * w, 1f, alignToSurface: false);
        }

        // 1) Açık yamaç
        float a0 = S("AcikYamac") + 15f, a1 = End("AcikYamac");
        Scatter(p.tas, obstacles, 28, a0, a1, 2f, 0.8f, 1.3f);
        Scatter(p.kaya, obstacles, 7, a0 + 40f, a1, 3f, 0.8f, 1.2f);
        Scatter(p.yigin, piles, 8, a0, a1, 4f, 0.9f, 1.2f);
        for (int i = 0; i < 8; i++) { float d = R(a0, a1); if (IsFree(d)) Put(p.agac, obstacles, d, (i % 2 == 0 ? -1 : 1) * (Width(d) * 0.5f - R(2f, 4f)), R(0.9f, 1.2f), false); }

        // 2) Orman (S virajları): slalom ağaçlar + yığınlar ağaçların dibinde (risk-ödül)
        float o0 = S("OrmanSol"), o1 = End("OrmanSag");
        int side = 1;
        for (float d = o0 + 12f; d < o1 - 8f; d += R(11f, 16f))
        {
            if (!IsFree(d)) continue;
            float lat = side * R(3f, Width(d) * 0.5f - 3f);
            Put(p.agac, obstacles, d, lat, R(0.9f, 1.25f), false);
            if (pkRng.NextDouble() < 0.35) Put(p.yigin, piles, d + R(-3f, 3f), lat - side * R(4f, 6f), R(0.8f, 1.1f));
            side = -side;
        }
        Scatter(p.tas, obstacles, 12, o0, o1, 2f, 0.8f, 1.3f);
        Scatter(p.kaya, obstacles, 5, o0, o1, 3f, 0.8f, 1.1f);

        // 3) Tünel
        float t0 = S("Tunel") + 10f, t1 = End("Tunel") - 10f;
        Scatter(p.tas, obstacles, 7, t0, t1, 2f, 0.8f, 1.2f);
        Scatter(p.kaya, obstacles, 3, t0, t1, 3f, 0.8f, 1f);
        Scatter(p.yigin, piles, 2, t0, t1, 4f, 0.8f, 1f);

        // 4) Buz geçidi (az engel; asıl tehlike kayma ve uçurum)
        float b0 = S("BuzGiris"), b1 = End("BuzCikis");
        Scatter(p.tas, obstacles, 6, b0, b1, 2.5f, 0.8f, 1.1f);
        Scatter(p.kaya, obstacles, 4, b0 + 30f, b1, 3.5f, 0.8f, 1f);

        // 5) Dik iniş
        float d0 = S("DikInis") + 10f, d1 = End("DikInis") - 5f;
        Scatter(p.kaya, obstacles, 10, d0, d1, 3f, 0.8f, 1.2f);
        Scatter(p.tas, obstacles, 16, d0, d1, 2f, 0.8f, 1.3f);
        Scatter(p.yigin, piles, 4, d0, d1, 4f, 0.9f, 1.2f);

        // Dekor: duvarların dışında cozy orman (Kenney), yoksa basit ağaçlar
        float len = (pkPos.Length - 1) * PkStep;
        var forestTile = KenneyPrefab("Yaris", "decoration-forest", "Dekor_Orman", 10f, 0f, false, null, new Color(0.9f, 0.96f, 1f));
        var tentTile = KenneyPrefab("Yaris", "decoration-tents", "Dekor_Cadir", 10f, 0f, false, null);
        var cloud = KenneyPrefab("Platform", "cloud", "Dekor_Bulut", 12f, 0f, false, null, Color.white);
        float step = forestTile ? 9.5f : 9f;
        for (float d = 0f; d < len; d += forestTile ? step : R(7f, 12f))
        {
            int i = Idx(d, out _);
            if (pkTunnel[i]) continue;
            bool forest = d >= S("OrmanSol") && d < End("OrmanSag");
            int rows = forest ? 2 : 1;
            foreach (int s in new[] { -1, 1 })
            {
                if (s < 0 && pkNoLeft[i]) continue; // uçurum tarafı açık kalsın
                for (int k = 0; k < rows; k++)
                {
                    if (forestTile)
                    {
                        bool tents = tentTile && k == rows - 1 && pkRng.NextDouble() < 0.07;
                        var go = Put(tents ? tentTile : forestTile, decor, d, s * (Width(d) * 0.5f + 6f + k * 10f + R(0f, 1.5f)), 1f, false);
                        go.transform.rotation = Quaternion.Euler(0f, Yaw(d) + 90f * pkRng.Next(4), 0f);
                        MarkStatic(go);
                    }
                    else
                        MarkStatic(Put(p.agacSus, decor, d + R(-2f, 2f), s * (Width(d) * 0.5f + R(3f, 22f)), R(0.9f, 1.5f), false));
                }
            }
        }
        // Gökyüzünde pamuk bulutlar
        if (cloud)
            for (float d = 0f; d < len; d += R(45f, 80f))
            {
                float cside = pkRng.NextDouble() < 0.5 ? -1f : 1f;
                var c = (GameObject)PrefabUtility.InstantiatePrefab(cloud);
                c.transform.SetParent(decor, true);
                c.transform.position = Pos(d) + Right(d) * cside * R(35f, 90f) + Vector3.up * R(28f, 55f);
                c.transform.rotation = Quaternion.Euler(0f, R(0f, 360f), 0f);
                c.transform.localScale = Vector3.one * R(0.8f, 1.6f);
            }
    }

    static void MarkStatic(GameObject go)
    {
        foreach (var t in go.GetComponentsInChildren<Transform>()) t.gameObject.isStatic = true;
    }

    static void BuildVillage(PkPrefabs p, float start)
    {
        var village = new GameObject("Koy").transform;
        // Kardan adamlar bowling kukası gibi üç üçgen
        foreach (float cx in new[] { -17f, 0f, 17f })
            for (int row = 0; row < 4; row++)
                for (int k = 0; k <= row; k++)
                {
                    float lat = cx + (k - row * 0.5f) * 2.3f;
                    Put(p.kardanAdam, village, start + 35f + row * 2.2f, lat, 1f, alignToSurface: false)
                        .transform.rotation = Quaternion.Euler(0f, Yaw(start) + 180f, 0f);
                }
        // Çit sıraları (araları açık)
        foreach (float d in new[] { start + 70f, start + 125f })
        {
            int idx = 0;
            for (float lat = -24f; lat <= 24f; lat += 4.2f, idx++)
            {
                if (idx % 3 == 2) continue;
                var c = Put(p.cit, village, d, lat, 1f, alignToSurface: false);
                c.transform.rotation = Quaternion.Euler(0f, Yaw(d), 0f);
            }
        }
        // Kulübeler
        float[] huts = { 92f, 100f, 108f, 145f, 152f, 160f, 168f, 174f };
        for (int i = 0; i < huts.Length; i++)
        {
            float lat = (i % 2 == 0 ? -1 : 1) * R(6f, 20f);
            var h = Put(p.kulube, village, start + huts[i], lat, 1f, alignToSurface: false);
            h.transform.rotation = Quaternion.Euler(0f, Yaw(start) + R(-25f, 25f), 0f);
        }
    }

    // ======================================================================
    // Dokular ve efekt malzemeleri
    // ======================================================================

    /// <summary>Kar dokusu: hafif gürültü, ışıltılı benekler ve hız hissi için 8 m'de bir silik iz.</summary>
    static Texture2D MakeSnowTexture()
    {
        const int n = 256;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "KarDoku", wrapMode = TextureWrapMode.Repeat, anisoLevel = 8 };
        var rnd = new System.Random(7);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = x / (float)n, v = y / (float)n;
                float noise = Mathf.PerlinNoise(u * 6f, v * 6f) * 0.6f + Mathf.PerlinNoise(u * 23f, v * 23f) * 0.4f;
                float b = 0.9f + noise * 0.09f;
                Color c = new Color(b * 0.97f, b * 0.985f, b);
                // Silik enine iz (hız hissi): dokunun alt kenarında
                float band = Mathf.Abs(v - 0.02f) < 0.02f ? 0.93f : 1f;
                c *= band;
                if (rnd.NextDouble() < 0.004) c = Color.white; // ışıltı
                c.a = 1f;
                tex.SetPixel(x, y, c);
            }
        tex.Apply(true);
        return tex;
    }

    /// <summary>Parçacık/iz/aura malzemelerini Resources'a kaydet (build'de shader'lar kaybolmasın).</summary>
    static void EnsureFxResources()
    {
        const string res = "Assets/Kartopu/Resources";
        EnsureFolder(res);
        EnsureFolder(res + "/KartopuFX");
        string dotPath = res + "/KartopuFX/YumusakNokta.asset";
        var dot = AssetDatabase.LoadAssetAtPath<Texture2D>(dotPath);
        if (!dot)
        {
            dot = Object.Instantiate(FxMaterials.SoftDot);
            dot.name = "YumusakNokta";
            AssetDatabase.CreateAsset(dot, dotPath);
        }
        FxMat(res + "/KartopuFX/Parcacik.mat", true, new Color(1f, 1f, 1f, 0.9f), dot);
        FxMat(res + "/KartopuFX/Iz.mat", true, new Color(0.85f, 0.9f, 1f, 0.55f), dot);
        FxMat(res + "/KartopuFX/Aura.mat", false, new Color(1f, 1f, 1f, 0.3f), dot);
    }

    static void FxMat(string path, bool particle, Color c, Texture2D dot)
    {
        if (AssetDatabase.LoadAssetAtPath<Material>(path)) return;
        var m = FxMaterials.Create(particle, c);
        if (particle)
        {
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", dot);
            else m.mainTexture = dot;
        }
        AssetDatabase.CreateAsset(m, path);
    }
}
