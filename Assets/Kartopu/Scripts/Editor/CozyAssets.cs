using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Model ve "cozy" görünüm yardımcıları:
///  - Kartopu modeli (snowball.fbx) ve aksesuarlar (taç...) aynı ölçekle normalize edilir, taç topun tepesine oturur.
///  - Kenney (CC0) modelleri: boyutu ölçülüp istenen ebada getirilir, palet malzemesi atanır, çatılara kar konur.
///  - Sıcak, pastel ışık.
/// Menü: Kartopu > Aksesuarları Hazırla (yeni aksesuar FBX'i eklenince çalıştırın).
/// </summary>
public static partial class PrototypeSceneBuilder
{
    const string ModelRoot = "Assets/Kartopu/Modeller";
    const string KenneyRoot = ModelRoot + "/Kenney";
    const string BallModelPath = ModelRoot + "/Kartopu/snowball.fbx";
    const string AccessoryModelDir = ModelRoot + "/Aksesuarlar";
    const string AccessoryResDir = "Assets/Kartopu/Resources/Aksesuarlar";
    const string CozyFolder = Folder + "/Cozy";

    static readonly Color CozySky = new Color(0.86f, 0.88f, 0.97f);

    // ---------------- Kartopu modeli + aksesuarlar ----------------

    /// <summary>Kartopu modelinin merkezi ve çapı 1 m'ye indiren ölçek.</summary>
    static bool BallReference(out Vector3 center, out float k)
    {
        center = Vector3.zero; k = 1f;
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(BallModelPath);
        if (!model) return false;
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
        bool ok = WorldBounds(inst, out Bounds b);
        Object.DestroyImmediate(inst);
        if (!ok) return false;
        center = b.center;
        k = 3f / Mathf.Max(0.001f, b.size.x + b.size.y + b.size.z); // ortalama çap → 1 m
        return true;
    }

    static bool WorldBounds(GameObject go, out Bounds b)
    {
        b = new Bounds();
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return false;
        b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return true;
    }

    /// <summary>Modeli kök altına "ölçek + kaydırma" tutucusuyla yerleştir.</summary>
    static GameObject Normalized(GameObject model, string name, Vector3 center, float k)
    {
        var root = new GameObject(name);
        var holder = new GameObject("Model");
        holder.transform.SetParent(root.transform, false);
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
        inst.transform.SetParent(holder.transform, false);
        holder.transform.localScale = Vector3.one * k;
        holder.transform.localPosition = -center * k;
        foreach (var c in root.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
        return root;
    }

    /// <summary>Top görseli: arkadaşın kartopu modeli (yoksa küre). Pivot topun merkezinde, çap 1.</summary>
    static GameObject MakeBallVisual(Material snowMat)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(BallModelPath);
        if (!model || !BallReference(out Vector3 c, out float k))
        {
            var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(sphere.GetComponent<Collider>());
            sphere.GetComponent<Renderer>().sharedMaterial = snowMat;
            return sphere;
        }
        var pivot = Normalized(model, "Gorsel", c, k);
        var ballMat = GetOrCreateMaterial(FindLitShader(), Folder + "/KartopuKar.mat", Color.white, 0.3f);
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(ParkourFolder + "/KarDoku.asset");
        if (tex) { ballMat.mainTexture = tex; EditorUtility.SetDirty(ballMat); }
        foreach (var r in pivot.GetComponentsInChildren<Renderer>())
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) mats[i] = ballMat;
            r.sharedMaterials = mats;
        }
        return pivot;
    }

    [MenuItem("Kartopu/Aksesuarları Hazırla")]
    public static void BuildAccessories()
    {
        EnsureFolder("Assets/Kartopu/Resources");
        EnsureFolder(AccessoryResDir);
        if (!Directory.Exists(AccessoryModelDir)) { Debug.LogWarning("Kartopu: " + AccessoryModelDir + " klasörü yok."); return; }

        foreach (var old in Directory.GetFiles(AccessoryResDir, "*.prefab")) AssetDatabase.DeleteAsset(old.Replace('\\', '/'));

        bool haveRef = BallReference(out Vector3 center, out float k);
        var files = Directory.GetFiles(AccessoryModelDir, "*.fbx");
        System.Array.Sort(files, System.StringComparer.Ordinal);
        int index = 0;
        foreach (var f in files)
        {
            string path = f.Replace('\\', '/');
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!model) continue;
            string name = Path.GetFileNameWithoutExtension(path);
            GameObject root;
            if (haveRef)
            {
                // Kartopu modeliyle aynı ölçekte yerleştir; topun tepesinde modellendiyse (taç gibi) olduğu gibi kalır.
                root = Normalized(model, "Aksesuar_" + name, center, k);
                if (!IsSeatedOnBall(root) && !IsWornAroundBall(root) && !FitAsHeadband(root)) FitOnTop(root);
            }
            else
            {
                root = Normalized(model, "Aksesuar_" + name, Vector3.zero, 1f);
                FitOnTop(root);
            }
            index++;
            PrefabUtility.SaveAsPrefabAsset(root, $"{AccessoryResDir}/{index:00}_{name}.prefab");
            Object.DestroyImmediate(root);
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"Kartopu: {index} aksesuar hazırlandı (oyuncu sırasıyla dağıtılır: P1 → 1. aksesuar...).");
    }

    /// <summary>Aksesuar topun (çap 1, merkez orijin) tepesine mi oturuyor?</summary>
    static bool IsSeatedOnBall(GameObject root)
    {
        if (!WorldBounds(root, out Bounds b)) return false;
        float horiz = new Vector2(b.center.x, b.center.z).magnitude;
        return horiz < 0.25f && b.min.y > 0.15f && b.min.y < 0.6f && b.size.y < 1.2f && Mathf.Max(b.size.x, b.size.z) < 1.6f;
    }

    /// <summary>
    /// Topu saran aksesuar mı (geyik tokası, ağaç tokası gibi)? Toka topun yanlarından aşağı iner, bu yüzden
    /// "tepede oturuyor" testine uymaz; ama topla aynı yerde modellendiyse olduğu gibi kalmalı, küçültülmemeli.
    /// </summary>
    static bool IsWornAroundBall(GameObject root)
    {
        if (!WorldBounds(root, out Bounds b)) return false;
        float horiz = new Vector2(b.center.x, b.center.z).magnitude;
        return horiz < 0.35f && b.min.y > -0.65f && b.max.y > 0.45f && b.max.y < 1.6f
               && Mathf.Max(b.size.x, b.size.z) < 2.2f && Mathf.Min(b.size.x, b.size.z) < 1.3f;
    }

    /// <summary>
    /// İçinde "Toka" adlı bant olan ama topla aynı ölçekte modellenmemiş aksesuar (ağaç tokası gibi):
    /// bandı geyik tokasıyla aynı şekilde topu saracak kadar büyüt (genişlik ~1.10, alt uçlar topun yanlarında).
    /// </summary>
    static bool FitAsHeadband(GameObject root)
    {
        Renderer band = null;
        foreach (var r in root.GetComponentsInChildren<Renderer>())
            if (r.name.IndexOf("Toka", System.StringComparison.OrdinalIgnoreCase) >= 0) { band = r; break; }
        if (!band) return false;
        var holder = root.transform.GetChild(0);
        Bounds b = band.bounds;
        float s = 1.10f / Mathf.Max(0.0001f, Mathf.Max(b.size.x, b.size.z));
        holder.localScale *= s;
        holder.localPosition *= s;
        b = band.bounds;
        holder.localPosition += new Vector3(-b.center.x, -0.447f - b.min.y, -b.center.z);
        return true;
    }

    /// <summary>Topa göre modellenmemiş aksesuarı tepeye oturt: genişliği ~0.75, tabanı topun tepesine hafif gömülü.</summary>
    static void FitOnTop(GameObject root)
    {
        var holder = root.transform.GetChild(0);
        WorldBounds(root, out Bounds b);
        float s = Mathf.Min(0.75f / Mathf.Max(0.001f, Mathf.Max(b.size.x, b.size.z)), 0.7f / Mathf.Max(0.001f, b.size.y));
        holder.localScale *= s;
        holder.localPosition *= s;
        WorldBounds(root, out b);
        holder.localPosition += new Vector3(-b.center.x, 0.4f - b.min.y, -b.center.z);
    }

    // ---------------- Kenney modelleri ----------------

    static Material KenneyPalette(string kit)
    {
        string texPath = $"{KenneyRoot}/{kit}/Textures/colormap.png";
        var importer = AssetImporter.GetAtPath(texPath) as TextureImporter;
        if (importer && importer.filterMode != FilterMode.Point)
        {
            importer.filterMode = FilterMode.Point; // palet dokusu: renkler karışmasın
            importer.SaveAndReimport();
        }
        var mat = GetOrCreateMaterial(FindLitShader(), $"{CozyFolder}/Kenney_{kit}.mat", Color.white, 0.08f);
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        if (tex) { mat.mainTexture = tex; EditorUtility.SetDirty(mat); }
        return mat;
    }

    /// <summary>
    /// Kenney modelini prefab'a çevir: tabanı orijinde, boyutu istenen ebatta (footprint ya da yükseklik), palet malzemeli.
    /// </summary>
    static GameObject KenneyPrefab(string kit, string file, string prefabName, float footprint, float height,
                                   bool snowCap, Material snowMat, Color? tint = null)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{KenneyRoot}/{kit}/{file}.fbx");
        if (!model) return null;
        var root = new GameObject(prefabName);
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
        inst.transform.SetParent(root.transform, false);
        foreach (var c in inst.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);

        Material pal = KenneyPalette(kit);
        if (tint.HasValue)
        {
            var tinted = GetOrCreateMaterial(FindLitShader(), $"{CozyFolder}/Kenney_{kit}_{prefabName}.mat", tint.Value, 0.08f);
            tinted.mainTexture = pal.mainTexture;
            tinted.color = tint.Value;
            EditorUtility.SetDirty(tinted);
            pal = tinted;
        }
        foreach (var r in inst.GetComponentsInChildren<Renderer>())
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) mats[i] = pal;
            r.sharedMaterials = mats;
        }

        if (!WorldBounds(inst, out Bounds b)) { Object.DestroyImmediate(root); return null; }
        float s = height > 0f ? height / Mathf.Max(0.001f, b.size.y) : footprint / Mathf.Max(0.001f, Mathf.Max(b.size.x, b.size.z));
        inst.transform.localScale *= s;
        WorldBounds(inst, out b);
        inst.transform.position -= new Vector3(b.center.x, b.min.y, b.center.z);
        WorldBounds(inst, out b);

        if (snowCap)
        {
            var cap = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            cap.name = "CatiKari";
            Object.DestroyImmediate(cap.GetComponent<Collider>());
            cap.transform.SetParent(root.transform, false);
            cap.transform.localPosition = new Vector3(0f, b.max.y - b.size.y * 0.06f, 0f);
            cap.transform.localScale = new Vector3(b.size.x * 0.75f, b.size.y * 0.14f, b.size.z * 0.75f);
            cap.GetComponent<Renderer>().sharedMaterial = snowMat;
        }

        EnsureFolder(CozyFolder);
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{CozyFolder}/{prefabName}.prefab");
        Object.DestroyImmediate(root);
        return prefab;
    }

    // ---------------- Sıcak ışık ----------------

    static void SetupCozyLighting()
    {
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (l.type != LightType.Directional) continue;
            l.color = new Color(1f, 0.93f, 0.84f);
            l.intensity = 1.15f;
            l.shadows = LightShadows.Soft;
            l.transform.rotation = Quaternion.Euler(38f, -35f, 0f);
        }
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.78f, 0.84f, 0.98f);
        RenderSettings.ambientEquatorColor = new Color(0.92f, 0.87f, 0.88f);
        RenderSettings.ambientGroundColor = new Color(0.72f, 0.74f, 0.84f);
        RenderSettings.fogColor = CozySky;
        var cam = Camera.main;
        if (cam) cam.backgroundColor = CozySky;
    }
}
