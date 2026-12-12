using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Köy finali kurulumu: bitişten sonraki düz alana yüzlerce küçük, cozy yapı (Kenney evleri, kardan adamlar,
/// çitler, fenerler, ağaçlar...). Hepsi toptan küçük; çarpışma kutusu yok, VillageField yıkar.
/// </summary>
public static partial class PrototypeSceneBuilder
{
    struct VType
    {
        public GameObject prefab;
        public int points, weight;
        public float mass, scaleMin, scaleMax;
        public bool grid; // evler gibi 90° hizalı dursun
    }

    static void AddVType(List<VType> list, GameObject prefab, int points, float mass, int weight, float sMin, float sMax, bool grid)
    {
        if (!prefab) return;
        list.Add(new VType { prefab = prefab, points = points, mass = mass, weight = weight, scaleMin = sMin, scaleMax = sMax, grid = grid });
    }

    static void BuildVillageField(Mats mats, float start, float end)
    {
        var snow = mats.snow;
        Shader lit = FindLitShader();
        var wood = GetOrCreateMaterial(lit, ParkourFolder + "/Tahta.mat", new Color(0.55f, 0.36f, 0.2f), 0.15f);
        var dark = GetOrCreateMaterial(lit, ParkourFolder + "/Koyu.mat", new Color(0.12f, 0.12f, 0.14f), 0.3f);
        var carrot = GetOrCreateMaterial(lit, ParkourFolder + "/Havuc.mat", new Color(1f, 0.5f, 0.1f), 0.3f);
        var glow = GetOrCreateMaterial(lit, CozyFolder + "/FenerIsik.mat", new Color(1f, 0.85f, 0.55f), 0.5f);
        glow.EnableKeyword("_EMISSION");
        glow.SetColor("_EmissionColor", new Color(1f, 0.75f, 0.4f) * 2f);
        EditorUtility.SetDirty(glow);
        var scarfMat = GetOrCreateMaterial(lit, CozyFolder + "/Atki.mat", new Color(0.85f, 0.25f, 0.3f), 0.2f);

        var types = new List<VType>();
        // Kenney evleri (CC0): ayak izi ~1,3–1,8 m — toptan küçük, bowling kukası gibi
        AddVType(types, KenneyPrefab("Sehir", "building-small-a", "Koy_EvA", 1f, 0f, true, snow), 10, 3f, 6, 1.3f, 1.7f, true);
        AddVType(types, KenneyPrefab("Sehir", "building-small-b", "Koy_EvB", 1f, 0f, true, snow), 10, 3f, 6, 1.3f, 1.6f, true);
        AddVType(types, KenneyPrefab("Sehir", "building-small-c", "Koy_EvC", 1f, 0f, true, snow), 10, 3f, 6, 1.2f, 1.5f, true);
        AddVType(types, KenneyPrefab("Sehir", "building-small-d", "Koy_EvD", 1f, 0f, true, snow), 10, 3f, 6, 1.3f, 1.7f, true);
        AddVType(types, KenneyPrefab("Sehir", "building-garage", "Koy_Garaj", 1f, 0f, true, snow), 8, 2.5f, 5, 1.3f, 1.6f, true);
        AddVType(types, KenneyPrefab("Sehir", "pavement-fountain", "Koy_Cesme", 1f, 0f, false, snow), 15, 3f, 2, 1.5f, 1.8f, true);
        AddVType(types, KenneyPrefab("Sehir", "grass-trees-tall", "Koy_Bahce", 1f, 0f, false, snow, new Color(0.92f, 0.97f, 1f)), 4, 1f, 6, 1.1f, 1.5f, true);
        AddVType(types, KenneyPrefab("Arena", "tree", "Koy_Agac", 0f, 1f, true, snow), 3, 1f, 10, 1.4f, 2.1f, false);
        AddVType(types, KenneyPrefab("Arena", "statue", "Koy_Heykel", 0f, 1f, false, snow), 15, 2f, 2, 1.3f, 1.6f, false);
        AddVType(types, KenneyPrefab("Arena", "banner", "Koy_Sancak", 0f, 1f, false, snow), 3, 0.5f, 4, 1.2f, 1.5f, false);
        AddVType(types, KenneyPrefab("Platform", "flag", "Koy_Bayrak", 0f, 1f, false, snow), 3, 0.3f, 5, 1f, 1.3f, false);
        // Kendi yaptıklarımız
        AddVType(types, MakeVillageSnowman(snow, dark, carrot, scarfMat), 5, 1f, 14, 0.9f, 1.2f, false);
        AddVType(types, MakeVillageFence(wood, snow), 2, 0.5f, 10, 0.9f, 1.1f, true);
        AddVType(types, MakeVillageLamp(dark, glow, snow), 2, 0.4f, 8, 1f, 1.2f, false);

        var rootGo = new GameObject("Koy");
        var field = rootGo.AddComponent<VillageField>();
        var items = new List<VillageField.Item>();
        int total = 0;
        foreach (var t in types) total += t.weight;

        const float spacing = 3.6f;
        for (float d = start + 18f; d < end - 14f; d += spacing)
        {
            float half = Width(d) * 0.5f - 4f;
            for (float lat = -half; lat <= half; lat += spacing)
            {
                if (pkRng.NextDouble() < 0.08) continue; // arada nefes payı
                int pick = pkRng.Next(total);
                VType vt = types[0];
                foreach (var t in types) { if (pick < t.weight) { vt = t; break; } pick -= t.weight; }

                float dd = d + R(-0.7f, 0.7f), ll = lat + R(-0.7f, 0.7f);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(vt.prefab);
                go.transform.SetParent(rootGo.transform, true);
                float yaw = vt.grid ? Yaw(dd) + 90f * pkRng.Next(4) + R(-6f, 6f) : R(0f, 360f);
                go.transform.SetPositionAndRotation(World(dd, ll), Quaternion.Euler(0f, yaw, 0f));
                float sc = R(vt.scaleMin, vt.scaleMax);
                go.transform.localScale = Vector3.one * sc;

                WorldBounds(go, out Bounds b);
                items.Add(new VillageField.Item
                {
                    t = go.transform,
                    radius = Mathf.Max(0.3f, Mathf.Max(b.extents.x, b.extents.z)),
                    height = Mathf.Max(0.3f, b.size.y),
                    points = vt.points,
                    mass = vt.mass * sc * sc
                });
            }
        }
        field.items = items.ToArray();

        // Köy girişinde tabela
        var signMat = GetOrCreateMaterial(lit, CozyFolder + "/Tabela.mat", new Color(0.75f, 0.5f, 0.3f), 0.2f);
        Box(rootGo.transform, "KoyTabelasi", World(start + 8f, -Width(start + 8f) * 0.5f + 3f) + Vector3.up * 1.5f,
            Quaternion.Euler(0f, Yaw(start), 0f), new Vector3(3f, 1.2f, 0.2f), signMat, collider: false);
        Debug.Log($"Kartopu: köyde {items.Count} yapı var.");
    }

    // ---------------- Köy parçaları (çarpışmasız) ----------------

    static GameObject MakeVillageSnowman(Material snow, Material dark, Material carrot, Material scarf)
    {
        var a = new GameObject("Koy_KardanAdam");
        Part(a, PrimitiveType.Sphere, new Vector3(0f, 0.3f, 0f), Vector3.one * 0.62f, snow);
        Part(a, PrimitiveType.Sphere, new Vector3(0f, 0.76f, 0f), Vector3.one * 0.46f, snow);
        Part(a, PrimitiveType.Sphere, new Vector3(0f, 1.12f, 0f), Vector3.one * 0.32f, snow);
        Part(a, PrimitiveType.Cylinder, new Vector3(0f, 0.95f, 0f), new Vector3(0.36f, 0.04f, 0.36f), scarf);
        Part(a, PrimitiveType.Cylinder, new Vector3(0f, 1.12f, -0.2f), new Vector3(0.05f, 0.1f, 0.05f), carrot, new Vector3(90f, 0f, 0f));
        Part(a, PrimitiveType.Sphere, new Vector3(0.07f, 1.18f, -0.14f), Vector3.one * 0.05f, dark);
        Part(a, PrimitiveType.Sphere, new Vector3(-0.07f, 1.18f, -0.14f), Vector3.one * 0.05f, dark);
        Part(a, PrimitiveType.Cylinder, new Vector3(0f, 1.32f, 0f), new Vector3(0.26f, 0.1f, 0.26f), dark);
        return SaveCozy(a);
    }

    static GameObject MakeVillageFence(Material wood, Material snow)
    {
        var f = new GameObject("Koy_Cit");
        Part(f, PrimitiveType.Cube, new Vector3(-0.95f, 0.35f, 0f), new Vector3(0.1f, 0.7f, 0.1f), wood);
        Part(f, PrimitiveType.Cube, new Vector3(0.95f, 0.35f, 0f), new Vector3(0.1f, 0.7f, 0.1f), wood);
        Part(f, PrimitiveType.Cube, new Vector3(0f, 0.5f, 0f), new Vector3(2f, 0.09f, 0.05f), wood);
        Part(f, PrimitiveType.Cube, new Vector3(0f, 0.25f, 0f), new Vector3(2f, 0.09f, 0.05f), wood);
        Part(f, PrimitiveType.Cube, new Vector3(0f, 0.57f, 0f), new Vector3(2f, 0.05f, 0.08f), snow);
        return SaveCozy(f);
    }

    static GameObject MakeVillageLamp(Material dark, Material glow, Material snow)
    {
        var l = new GameObject("Koy_Fener");
        Part(l, PrimitiveType.Cylinder, new Vector3(0f, 0.7f, 0f), new Vector3(0.07f, 0.7f, 0.07f), dark);
        Part(l, PrimitiveType.Cube, new Vector3(0f, 1.48f, 0f), new Vector3(0.22f, 0.26f, 0.22f), dark);
        Part(l, PrimitiveType.Sphere, new Vector3(0f, 1.48f, 0f), Vector3.one * 0.2f, glow);
        Part(l, PrimitiveType.Sphere, new Vector3(0f, 1.64f, 0f), new Vector3(0.28f, 0.08f, 0.28f), snow);
        return SaveCozy(l);
    }

    static GameObject SaveCozy(GameObject go)
    {
        EnsureFolder(CozyFolder);
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, CozyFolder + "/" + go.name + ".prefab");
        Object.DestroyImmediate(go);
        return prefab;
    }

    /// <summary>Pistteki ağaç engeli: Kenney ağacı + gövdede çarpışma + Obstacle. Model yoksa null.</summary>
    static GameObject KenneyObstacleTree(Material snow)
    {
        var visual = KenneyPrefab("Arena", "tree", "AgacGorsel", 0f, 5.5f, true, snow);
        if (!visual) return null;
        var root = new GameObject("AgacEngel");
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(visual);
        inst.transform.SetParent(root.transform, false);
        var cap = root.AddComponent<CapsuleCollider>();
        cap.center = new Vector3(0f, 1.4f, 0f);
        cap.radius = 0.45f;
        cap.height = 2.8f;
        root.AddComponent<Obstacle>().ApplyPreset(ObstacleType.Agac);
        return SavePrefab(root, "AgacEngel");
    }
}
