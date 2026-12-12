using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Menü: Kartopu > Yokuş Pisti Kur (Online)
/// Yukarıdan aşağı inen basit bir pist: düz başlangıç → yumuşak geçiş → 12° yokuş → yumuşak geçiş → düz bitiş alanı.
/// Yanlarda duvar, yol boyunca taş/kaya/ağaç, başlangıç ve bitiş çizgisi.
/// Ölçüleri aşağıdaki sabitlerden değiştirip menüyü tekrar çalıştırabilirsin.
/// </summary>
public static partial class PrototypeSceneBuilder
{
    const string SlopeScene = Folder + "/OnlineYokus.unity";

    // ---- Pist ölçüleri ----
    const float TrackWidth = 36f;
    const float WallHeight = 2.5f;
    const float SlopeDegrees = 12f;
    const float FlatStart = 40f, EaseIn = 30f, SlopeLength = 440f, EaseOut = 30f, FlatEnd = 100f;
    const float Step = 2f; // mesh çözünürlüğü (m)

    static float TrackLength => FlatStart + EaseIn + SlopeLength + EaseOut + FlatEnd;
    static float FinishZ => FlatStart + EaseIn + SlopeLength + EaseOut + 15f;

    [MenuItem("Kartopu/Yokuş Pisti Kur (Online)")]
    public static void BuildSlopeOnline()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        var mats = CreateMaterials();

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = SkyColor;
        RenderSettings.fogStartDistance = 80f;
        RenderSettings.fogEndDistance = 260f;

        float[] heights = BuildHeights(out int rows);
        float topY = heights[0];

        // Aşağıda uzak bir kar vadisi (sadece görüntü; ufukta siyah boşluk kalmasın).
        var valley = GameObject.CreatePrimitive(PrimitiveType.Plane);
        valley.name = "Vadi";
        Object.DestroyImmediate(valley.GetComponent<Collider>());
        valley.transform.position = new Vector3(0f, -45f, TrackLength * 0.5f);
        valley.transform.localScale = new Vector3(400f, 1f, 400f); // 4 km
        valley.GetComponent<Renderer>().sharedMaterial = mats.snow;

        // ---------- Pist zemini ----------
        var trackMat = MakeMaterial(FindLitShader(), Color.white, 0.15f);
        trackMat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "/ZeminDama.asset");
        SaveAsset(trackMat, Folder + "/PistZemin.mat");

        var trackMesh = BuildSurfaceMesh(heights, rows);
        SaveAsset(trackMesh, Folder + "/PistMesh.asset");
        var track = new GameObject("Pist");
        track.AddComponent<MeshFilter>().sharedMesh = trackMesh;
        track.AddComponent<MeshRenderer>().sharedMaterial = trackMat;
        var mc = track.AddComponent<MeshCollider>();
        mc.sharedMesh = trackMesh;

        // ---------- Duvarlar ----------
        var wallMat = MakeMaterial(FindLitShader(), new Color(0.75f, 0.82f, 0.92f), 0.1f);
        SaveAsset(wallMat, Folder + "/Duvar.mat");
        var wallMesh = BuildWallMesh(heights, rows);
        SaveAsset(wallMesh, Folder + "/DuvarMesh.asset");
        var walls = new GameObject("Duvarlar");
        var wallVis = new GameObject("DuvarGorsel");
        wallVis.transform.SetParent(walls.transform, false);
        wallVis.AddComponent<MeshFilter>().sharedMesh = wallMesh;
        wallVis.AddComponent<MeshRenderer>().sharedMaterial = wallMat;
        BuildWallColliders(walls.transform, heights);

        // ---------- Başlangıç ----------
        var spawn = new GameObject("BaslangicNoktasi");
        spawn.transform.position = new Vector3(0f, topY, 12f);
        spawn.AddComponent<SpawnArea>();
        Stripe("BaslangicCizgisi", 16f, topY, mats.line, 14f);

        // ---------- Bitiş ----------
        var finish = Stripe("BitisCizgisi", FinishZ, HeightAt(heights, FinishZ), mats.line, TrackWidth);
        finish.AddComponent<FinishLine>().halfWidth = TrackWidth * 0.5f; // geçişi RaceManager kontrol eder
        var bannerMat = MakeMaterial(FindLitShader(), new Color(0.9f, 0.3f, 0.3f), 0.2f);
        SaveAsset(bannerMat, Folder + "/Bitis.mat");
        float fy = HeightAt(heights, FinishZ);
        for (int side = -1; side <= 1; side += 2)
        {
            var post = GameObject.CreatePrimitive(PrimitiveType.Cube);
            post.name = "BitisDirek";
            post.transform.SetParent(finish.transform, true);
            post.transform.position = new Vector3(side * (TrackWidth * 0.5f - 0.5f), fy + 3f, FinishZ);
            post.transform.localScale = new Vector3(0.6f, 6f, 0.6f);
            post.GetComponent<Renderer>().sharedMaterial = bannerMat;
        }
        var banner = GameObject.CreatePrimitive(PrimitiveType.Cube);
        banner.name = "BitisPankart";
        Object.DestroyImmediate(banner.GetComponent<Collider>());
        banner.transform.SetParent(finish.transform, true);
        banner.transform.position = new Vector3(0f, fy + 6.2f, FinishZ);
        banner.transform.localScale = new Vector3(TrackWidth, 1.2f, 0.3f);
        banner.GetComponent<Renderer>().sharedMaterial = bannerMat;

        // ---------- Engeller (yokuş boyunca) ----------
        PlaceObstaclesOnTrack(heights);

        // ---------- Ağ + kamera ----------
        var nmGo = CreateNetworking(mats);
        var cam = Camera.main;
        cam.farClipPlane = 600f;
        cam.transform.position = new Vector3(0f, topY + 6f, 0f);
        cam.transform.LookAt(new Vector3(0f, topY, 20f));

        EditorSceneManager.SaveScene(scene, SlopeScene);
        AddSceneToBuildFirst(SlopeScene);
        PlayerSettings.runInBackground = true;
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = nmGo;
        Debug.Log($"Kartopu: yokuş pisti kuruldu → {SlopeScene}  (uzunluk {TrackLength:0} m, düşüş {topY:0} m)");
    }

    // ---------------- Profil ----------------

    static float SlopeFactor(float z)
    {
        float Smooth(float t) => t * t * (3f - 2f * t);
        if (z < FlatStart) return 0f;
        z -= FlatStart;
        if (z < EaseIn) return Smooth(z / EaseIn);
        z -= EaseIn;
        if (z < SlopeLength) return 1f;
        z -= SlopeLength;
        if (z < EaseOut) return 1f - Smooth(z / EaseOut);
        return 0f;
    }

    /// <summary>Her Step metrede bir zemin yüksekliği; sonda y = 0 olacak şekilde.</summary>
    static float[] BuildHeights(out int rows)
    {
        rows = Mathf.CeilToInt(TrackLength / Step) + 1;
        var h = new float[rows];
        float tan = Mathf.Tan(SlopeDegrees * Mathf.Deg2Rad);
        for (int i = 1; i < rows; i++)
        {
            float zMid = (i - 0.5f) * Step;
            h[i] = h[i - 1] - tan * SlopeFactor(zMid) * Step;
        }
        float end = h[rows - 1];
        for (int i = 0; i < rows; i++) h[i] -= end;
        return h;
    }

    static float HeightAt(float[] h, float z)
    {
        float f = Mathf.Clamp(z / Step, 0f, h.Length - 1.001f);
        int i = Mathf.FloorToInt(f);
        return Mathf.Lerp(h[i], h[i + 1], f - i);
    }

    static float SlopeAt(float[] h, float z) => (HeightAt(h, z + 0.5f) - HeightAt(h, z - 0.5f));

    // ---------------- Mesh ----------------

    static Mesh BuildSurfaceMesh(float[] h, int rows)
    {
        float half = TrackWidth * 0.5f;
        var verts = new Vector3[rows * 2];
        var uvs = new Vector2[rows * 2];
        var tris = new int[(rows - 1) * 6];
        for (int i = 0; i < rows; i++)
        {
            float z = i * Step;
            verts[i * 2] = new Vector3(-half, h[i], z);
            verts[i * 2 + 1] = new Vector3(half, h[i], z);
            uvs[i * 2] = new Vector2(-half / 4f, z / 4f);   // 4 m = bir doku tekrarı (2 m kareler)
            uvs[i * 2 + 1] = new Vector2(half / 4f, z / 4f);
        }
        for (int i = 0; i < rows - 1; i++)
        {
            int a = i * 2, t = i * 6;
            tris[t] = a; tris[t + 1] = a + 2; tris[t + 2] = a + 1;
            tris[t + 3] = a + 1; tris[t + 4] = a + 2; tris[t + 5] = a + 3;
        }
        var m = new Mesh { name = "PistMesh", vertices = verts, uv = uvs, triangles = tris };
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    static Mesh BuildWallMesh(float[] h, int rows)
    {
        float half = TrackWidth * 0.5f;
        var verts = new System.Collections.Generic.List<Vector3>();
        var tris = new System.Collections.Generic.List<int>();
        foreach (float x in new[] { -half, half })
        {
            int baseIndex = verts.Count;
            for (int i = 0; i < rows; i++)
            {
                float z = i * Step;
                verts.Add(new Vector3(x, h[i] - 0.5f, z));
                verts.Add(new Vector3(x, h[i] + WallHeight, z));
            }
            for (int i = 0; i < rows - 1; i++)
            {
                int a = baseIndex + i * 2;
                // iki yüz de görünsün
                tris.AddRange(new[] { a, a + 1, a + 2, a + 1, a + 3, a + 2 });
                tris.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 });
            }
        }
        var m = new Mesh { name = "DuvarMesh" };
        m.SetVertices(verts);
        m.SetTriangles(tris, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    static void BuildWallColliders(Transform parent, float[] h)
    {
        const float chunk = 8f;
        float half = TrackWidth * 0.5f;
        float total = TrackLength;
        for (float z0 = 0f; z0 < total; z0 += chunk)
        {
            float z1 = Mathf.Min(z0 + chunk, total);
            float y0 = HeightAt(h, z0), y1 = HeightAt(h, z1);
            float len = Mathf.Sqrt((z1 - z0) * (z1 - z0) + (y1 - y0) * (y1 - y0));
            float pitch = -Mathf.Atan2(y1 - y0, z1 - z0) * Mathf.Rad2Deg;
            Vector3 mid = new Vector3(0f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f);
            foreach (int side in new[] { -1, 1 })
            {
                var go = new GameObject("DuvarCarpisma");
                go.transform.SetParent(parent, false);
                go.transform.position = mid + new Vector3(side * (half + 0.25f), WallHeight * 0.5f - 0.25f, 0f);
                go.transform.rotation = Quaternion.Euler(pitch, 0f, 0f);
                go.AddComponent<BoxCollider>().size = new Vector3(0.5f, WallHeight + 0.5f, len + 0.4f);
            }
        }
        // Başta ve sonda kapalı duvar
        foreach (float z in new[] { -0.25f, total + 0.25f })
        {
            var end = new GameObject("UcDuvar");
            end.transform.SetParent(parent, false);
            end.transform.position = new Vector3(0f, HeightAt(h, Mathf.Clamp(z, 0f, total)) + WallHeight * 0.5f, z);
            end.AddComponent<BoxCollider>().size = new Vector3(TrackWidth + 1f, WallHeight + 1f, 0.5f);
        }
    }

    static GameObject Stripe(string name, float z, float y, Material mat, float width)
    {
        var line = GameObject.CreatePrimitive(PrimitiveType.Cube);
        line.name = name;
        Object.DestroyImmediate(line.GetComponent<Collider>());
        line.transform.position = new Vector3(0f, y + 0.02f, z);
        line.transform.localScale = new Vector3(width, 0.02f, 0.6f);
        line.GetComponent<Renderer>().sharedMaterial = mat;
        return line;
    }

    // ---------------- Engeller ----------------

    static void PlaceObstaclesOnTrack(float[] h)
    {
        var prefabs = CreateObstaclePrefabs(); // 0 taş, 1 kaya, 2 ağaç
        var old = GameObject.Find("Engeller");
        if (old) Object.DestroyImmediate(old);
        var root = new GameObject("Engeller");

        var rng = new System.Random(7);
        float zMin = FlatStart + 15f, zMax = FlatStart + EaseIn + SlopeLength;
        float halfUsable = TrackWidth * 0.5f - 2.5f;

        void Put(GameObject prefab, float x, float z, float scale)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.transform.SetParent(root.transform, true);
            float localY = go.transform.position.y;
            Vector3 normal = new Vector3(0f, 1f, -SlopeAt(h, z)).normalized;
            go.transform.position = new Vector3(x, HeightAt(h, z), z) + normal * localY;
            go.transform.rotation = Quaternion.FromToRotation(Vector3.up, normal) *
                                    Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
            go.transform.localScale *= scale;
        }
        float R(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());

        for (int i = 0; i < 45; i++) Put(prefabs[0], R(-halfUsable, halfUsable), R(zMin, zMax), R(0.8f, 1.3f));
        for (int i = 0; i < 16; i++) Put(prefabs[1], R(-halfUsable, halfUsable), R(zMin + 30f, zMax), R(0.8f, 1.2f));
        // Ağaçlar çoğunlukla kenarlarda: ortada yol açık kalsın.
        for (int i = 0; i < 20; i++)
        {
            float side = rng.NextDouble() < 0.5 ? -1f : 1f;
            Put(prefabs[2], side * R(8f, halfUsable), R(zMin + 20f, zMax), R(0.9f, 1.2f));
        }
    }
}
