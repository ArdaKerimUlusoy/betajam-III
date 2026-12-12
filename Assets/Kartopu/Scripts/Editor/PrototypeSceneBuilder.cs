using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Menü:
///  Kartopu > Düz Zemin Prototipini Kur   → tek oyunculu, ağsız test sahnesi
///  Kartopu > Online Sahneyi Kur (4 Oyuncu) → NetworkManager + oyuncu prefab'ı + yarış yöneticisi
/// Tekrar çalıştırmak güvenlidir; sahneler ve malzemeler yeniden oluşturulur.
/// </summary>
public static partial class PrototypeSceneBuilder
{
    const string Folder = "Assets/Kartopu/Prototip";
    const string OfflineScene = Folder + "/DuzZemin.unity";
    const string OnlineScene = Folder + "/OnlineDuzZemin.unity";
    const string PlayerPrefabPath = Folder + "/KartopuOyuncu.prefab";

    static readonly Color SnowColor = new Color(0.96f, 0.97f, 1f);
    static readonly Color SkyColor = new Color(0.78f, 0.86f, 0.98f);

    struct Mats
    {
        public Material ground, snow, line;
        public PhysicsMaterial slippery;
    }

    // =====================================================================

    [MenuItem("Kartopu/Düz Zemin Prototipini Kur")]
    public static void BuildOffline()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        var mats = CreateMaterials();
        CreateEnvironment(mats);

        PlaceObstacles();

        var ball = CreateBall(mats, "Kartopu");
        ball.transform.position = new Vector3(0f, 0.55f, 0f);

        var cam = SetupCamera();
        cam.GetComponent<SnowballCamera>().target = ball.GetComponent<SnowballController>();

        EditorSceneManager.SaveScene(scene, OfflineScene);
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = ball;
        Debug.Log("Kartopu: düz zemin prototipi kuruldu → " + OfflineScene);
    }

    [MenuItem("Kartopu/Online Sahneyi Kur (4 Oyuncu)")]
    public static void BuildOnline()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        var mats = CreateMaterials();
        CreateEnvironment(mats);

        PlaceObstacles();

        // Başlangıç çizgisi (4 oyuncu yan yana dizilir).
        var line = GameObject.CreatePrimitive(PrimitiveType.Cube);
        line.name = "BaslangicCizgisi";
        Object.DestroyImmediate(line.GetComponent<Collider>());
        line.transform.position = new Vector3(0f, 0.01f, 1.2f);
        line.transform.localScale = new Vector3(14f, 0.02f, 0.4f);
        line.GetComponent<Renderer>().sharedMaterial = mats.line;

        var nmGo = CreateNetworking(mats);
        var cam = Camera.main;
        cam.transform.position = new Vector3(0f, 6f, -12f);
        cam.transform.LookAt(Vector3.zero);

        FinalizeNetworkScene(scene, OnlineScene);
        PlayerSettings.runInBackground = true; // birden fazla pencereyle test için
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = nmGo;
        Debug.Log("Kartopu: online sahne kuruldu → " + OnlineScene + " (Build Settings'e de eklendi).");
    }

    /// <summary>Oyuncu prefab'ı + NetworkManager + RaceManager + kamera.</summary>
    static GameObject CreateNetworking(Mats mats)
    {
        // ---------- Oyuncu prefab'ı ----------
        var ball = CreateBall(mats, "KartopuOyuncu");
        ball.AddComponent<NetworkObject>();
        var nt = ball.AddComponent<PredictedNetworkTransform>(); // istemci kendi topunu tahminle sürebilsin
        nt.AuthorityMode = NetworkTransform.AuthorityModes.Server; // sunucu otoriteli
        nt.SyncRotAngleX = nt.SyncRotAngleY = nt.SyncRotAngleZ = false; // kök hiç dönmüyor
        nt.Interpolate = true;
        ball.AddComponent<NetworkRigidbody>();
        ball.AddComponent<SnowballNetwork>();
        AssetDatabase.DeleteAsset(PlayerPrefabPath);
        var prefab = PrefabUtility.SaveAsPrefabAsset(ball, PlayerPrefabPath);
        Object.DestroyImmediate(ball);

        // ---------- NetworkManager ----------
        var nmGo = new GameObject("NetworkManager");
        var nm = nmGo.AddComponent<NetworkManager>();
        var utp = nmGo.AddComponent<UnityTransport>();
        if (nm.NetworkConfig == null) nm.NetworkConfig = new NetworkConfig();
        nm.NetworkConfig.NetworkTransport = utp;
        nm.NetworkConfig.PlayerPrefab = prefab;
        nm.NetworkConfig.ConnectionApproval = true;
        nmGo.AddComponent<NetworkLauncher>();

        // ---------- Yarış yöneticisi ----------
        var raceGo = new GameObject("RaceManager");
        raceGo.AddComponent<NetworkObject>();
        raceGo.AddComponent<RaceManager>();

        // ---------- Kamera (hedefi oyuncu doğunca kendisi bulur) ----------
        SetupCamera();

        return nmGo;
    }

    // ---------------- Ağ objeleri ----------------

    /// <summary>
    /// Sahnedeki NetworkObject'leri "sahnede yerleşik" olarak işaretle. Netcode bunu ancak sahne kaydedilmiş ve
    /// Build listesindeyken yapar; kodla kurduğumuz sahnede elle tetikliyoruz (yoksa "not a registered prefab nor
    /// an in-scene placed NetworkObject" hatası çıkar ve RaceManager/engeller spawn olmaz).
    /// </summary>
    static void FinalizeNetworkScene(UnityEngine.SceneManagement.Scene scene, string path)
    {
        EditorSceneManager.SaveScene(scene, path);
        AddSceneToBuildFirst(path);
        var validate = typeof(NetworkObject).GetMethod("OnValidate", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        int n = 0;
        foreach (var no in Object.FindObjectsByType<NetworkObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (validate != null) validate.Invoke(no, null);
            EditorUtility.SetDirty(no);
            n++;
        }
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, path);
        Debug.Log($"Kartopu: {n} ağ objesi sahneye kaydedildi.");
    }

    [MenuItem("Kartopu/Ağ Objelerini Onar (açık sahne)")]
    public static void RepairNetworkObjectsMenu()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (string.IsNullOrEmpty(scene.path)) { Debug.LogWarning("Kartopu: önce sahneyi kaydedin."); return; }
        FinalizeNetworkScene(scene, scene.path);
    }

    // ---------------- Engeller ----------------

    [MenuItem("Kartopu/Engelleri Yerleştir (açık sahneye)")]
    public static void PlaceObstaclesMenu()
    {
        PlaceObstacles();
        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        if (!string.IsNullOrEmpty(scene.path)) EditorSceneManager.SaveScene(scene);
        Debug.Log("Kartopu: engeller yerleştirildi. 'Engeller' objesinin altından istediğini taşıyabilir/silebilirsin.");
    }

    /// <summary>Taş/Kaya/Ağaç prefab'larını hazırla ve açık sahneye dağıt (eskileri silinir).</summary>
    static void PlaceObstacles()
    {
        EnsureFolder("Assets/Kartopu");
        EnsureFolder(Folder);
        var prefabs = CreateObstaclePrefabs();

        var old = GameObject.Find("Engeller");
        if (old) Object.DestroyImmediate(old);
        var root = new GameObject("Engeller");

        var rng = new System.Random(42);
        void Scatter(GameObject prefab, int count, float scaleMin, float scaleMax)
        {
            for (int i = 0; i < count; i++)
            {
                // Başlangıç alanını (yarıçap 14 m) boş bırak.
                float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
                float dist = Mathf.Lerp(14f, 150f, Mathf.Sqrt((float)rng.NextDouble()));
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                go.transform.SetParent(root.transform, true);
                go.transform.position = new Vector3(Mathf.Cos(ang) * dist, go.transform.position.y, Mathf.Sin(ang) * dist);
                go.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                go.transform.localScale *= Mathf.Lerp(scaleMin, scaleMax, (float)rng.NextDouble());
            }
        }
        Scatter(prefabs[0], 45, 0.8f, 1.3f);  // taş
        Scatter(prefabs[1], 18, 0.8f, 1.2f);  // kaya
        Scatter(prefabs[2], 22, 0.9f, 1.2f);  // ağaç

        // Başlangıçtan hemen ileride birer örnek: hemen denensin.
        Place(prefabs[0], root, new Vector3(-2f, 0f, 16f));
        Place(prefabs[1], root, new Vector3(3f, 0f, 24f));
        Place(prefabs[2], root, new Vector3(-4f, 0f, 32f));
    }

    static void Place(GameObject prefab, GameObject root, Vector3 xz)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        go.transform.SetParent(root.transform, true);
        go.transform.position = new Vector3(xz.x, go.transform.position.y, xz.z);
    }

    static GameObject[] CreateObstaclePrefabs()
    {
        Shader shader = FindLitShader();
        var stone = GetOrCreateMaterial(shader, Folder + "/Tas.mat", new Color(0.55f, 0.57f, 0.6f), 0.2f);
        var rock = GetOrCreateMaterial(shader, Folder + "/Kaya.mat", new Color(0.38f, 0.4f, 0.44f), 0.15f);
        var bark = GetOrCreateMaterial(shader, Folder + "/Kabuk.mat", new Color(0.4f, 0.27f, 0.17f), 0.1f);
        var leaf = GetOrCreateMaterial(shader, Folder + "/Yaprak.mat", new Color(0.2f, 0.45f, 0.3f), 0.1f);

        // Taş: küçük, yassı.
        var tas = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        tas.name = "Tas";
        tas.transform.position = new Vector3(0f, 0.15f, 0f);
        tas.transform.localScale = new Vector3(0.9f, 0.6f, 0.8f);
        tas.GetComponent<Renderer>().sharedMaterial = stone;
        SetupObstacle(tas, ObstacleType.Tas);

        // Kaya: büyük.
        var kaya = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        kaya.name = "Kaya";
        kaya.transform.position = new Vector3(0f, 0.45f, 0f);
        kaya.transform.localScale = new Vector3(2.6f, 1.8f, 2.3f);
        kaya.GetComponent<Renderer>().sharedMaterial = rock;
        SetupObstacle(kaya, ObstacleType.Kaya);

        // Ağaç: gövde (çarpışan) + yaprak (sadece görüntü).
        var agac = new GameObject("Agac");
        var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        trunk.name = "Govde";
        trunk.transform.SetParent(agac.transform, false);
        trunk.transform.localPosition = new Vector3(0f, 1.2f, 0f);
        trunk.transform.localScale = new Vector3(0.6f, 1.2f, 0.6f);
        trunk.GetComponent<Renderer>().sharedMaterial = bark;
        var crown = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        crown.name = "Yaprak";
        Object.DestroyImmediate(crown.GetComponent<Collider>());
        crown.transform.SetParent(agac.transform, false);
        crown.transform.localPosition = new Vector3(0f, 3.4f, 0f);
        crown.transform.localScale = new Vector3(2.6f, 3.2f, 2.6f);
        crown.GetComponent<Renderer>().sharedMaterial = leaf;
        SetupObstacle(agac, ObstacleType.Agac);

        var result = new[]
        {
            PrefabUtility.SaveAsPrefabAsset(tas, Folder + "/Tas.prefab"),
            PrefabUtility.SaveAsPrefabAsset(kaya, Folder + "/Kaya.prefab"),
            PrefabUtility.SaveAsPrefabAsset(agac, Folder + "/Agac.prefab"),
        };
        Object.DestroyImmediate(tas);
        Object.DestroyImmediate(kaya);
        Object.DestroyImmediate(agac);
        return result;
    }

    static void SetupObstacle(GameObject go, ObstacleType type)
    {
        go.isStatic = false;
        go.AddComponent<NetworkObject>();          // online'da kırılma herkese gitsin
        go.AddComponent<Obstacle>().ApplyPreset(type);
        go.AddComponent<ObstacleNetSync>();
    }

    static Material GetOrCreateMaterial(Shader shader, string path, Color color, float smoothness)
    {
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing) return existing;
        var m = MakeMaterial(shader, color, smoothness);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    // ---------------- Ortak parçalar ----------------

    static Mats CreateMaterials()
    {
        EnsureFolder("Assets/Kartopu");
        EnsureFolder(Folder);
        Shader shader = FindLitShader();

        var checker = MakeChecker(new Color(0.94f, 0.96f, 0.99f), new Color(0.80f, 0.86f, 0.93f));
        SaveAsset(checker, Folder + "/ZeminDama.asset");

        var m = new Mats();
        m.ground = MakeMaterial(shader, Color.white, 0.15f);
        m.ground.mainTexture = checker;
        m.ground.mainTextureScale = new Vector2(100f, 100f); // 400 m zemin → 2 m kareler
        SaveAsset(m.ground, Folder + "/Zemin.mat");

        m.snow = MakeMaterial(shader, SnowColor, 0.2f);
        SaveAsset(m.snow, Folder + "/Kar.mat");

        m.line = MakeMaterial(shader, new Color(0.25f, 0.3f, 0.45f), 0.1f);
        SaveAsset(m.line, Folder + "/Cizgi.mat");

        // Top kendi sürtünmesini kodla yönetiyor; fizik sürtünmesi sıfır olmalı.
        m.slippery = new PhysicsMaterial("Kaygan")
        {
            dynamicFriction = 0f, staticFriction = 0f, bounciness = 0f,
            frictionCombine = PhysicsMaterialCombine.Minimum,
            bounceCombine = PhysicsMaterialCombine.Minimum
        };
        SaveAsset(m.slippery, Folder + "/Kaygan.asset");
        return m;
    }

    static void CreateEnvironment(Mats mats)
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = SkyColor;
        RenderSettings.fogStartDistance = 60f;
        RenderSettings.fogEndDistance = 220f;

        var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.name = "Zemin";
        ground.transform.position = new Vector3(0f, -0.5f, 0f);
        ground.transform.localScale = new Vector3(400f, 1f, 400f);
        ground.GetComponent<Renderer>().sharedMaterial = mats.ground;
    }

    static GameObject CreateBall(Mats mats, string name)
    {
        var ball = new GameObject(name);
        var col = ball.AddComponent<SphereCollider>();
        col.radius = 0.5f;
        col.sharedMaterial = mats.slippery;
        ball.AddComponent<Rigidbody>();

        // Arkadaşın kartopu modeli varsa o, yoksa düz küre
        var visual = MakeBallVisual(mats.snow);
        visual.name = "Gorsel";
        visual.transform.SetParent(ball.transform, false);

        var ctrl = ball.AddComponent<SnowballController>();
        ctrl.visual = visual.transform;
        ball.AddComponent<SnowballVisualRoll>().visual = visual.transform;
        ball.AddComponent<SnowballThrower>();
        ball.AddComponent<SnowballBuffs>();
        ball.AddComponent<SnowballFX>();
        ball.AddComponent<SnowballCosmetics>();
        ball.AddComponent<SnowballKeyboardInput>();
        ball.AddComponent<SnowballDebugHUD>().ball = ctrl;
        return ball;
    }

    static Camera SetupCamera()
    {
        var cam = Camera.main;
        if (!cam)
        {
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            cam = camGo.AddComponent<Camera>();
        }
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = SkyColor;
        cam.farClipPlane = 400f;
        cam.transform.position = new Vector3(0f, 2.8f, -5.5f);
        cam.transform.LookAt(new Vector3(0f, 0.5f, 0f));
        if (!cam.GetComponent<SnowballCamera>()) cam.gameObject.AddComponent<SnowballCamera>();
        return cam;
    }

    // ---------------- Yardımcılar ----------------

    static void AddSceneToBuildFirst(string path)
    {
        var scenes = EditorBuildSettings.scenes.Where(s => s.path != path).ToList();
        scenes.Insert(0, new EditorBuildSettingsScene(path, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    static Shader FindLitShader()
    {
        return Shader.Find("Universal Render Pipeline/Lit")
            ?? Shader.Find("HDRP/Lit")
            ?? Shader.Find("Standard");
    }

    static Material MakeMaterial(Shader shader, Color color, float smoothness)
    {
        var m = new Material(shader) { color = color };
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
        return m;
    }

    static Texture2D MakeChecker(Color a, Color b, int size = 64)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "ZeminDama" };
        int half = size / 2;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                tex.SetPixel(x, y, ((x / half) + (y / half)) % 2 == 0 ? a : b);
        tex.wrapMode = TextureWrapMode.Repeat;
        tex.filterMode = FilterMode.Bilinear;
        tex.anisoLevel = 8;
        tex.Apply(true);
        return tex;
    }

    static void SaveAsset(Object obj, string path)
    {
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(obj, path);
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int slash = path.LastIndexOf('/');
        AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
    }
}
