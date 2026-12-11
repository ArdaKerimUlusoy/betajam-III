using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Menü:
///  Kartopu > Düz Zemin Prototipini Kur   → tek oyunculu, ağsız test sahnesi
///  Kartopu > Online Sahneyi Kur (4 Oyuncu) → NetworkManager + oyuncu prefab'ı + yarış yöneticisi
/// Tekrar çalıştırmak güvenlidir; sahneler ve malzemeler yeniden oluşturulur.
/// </summary>
public static class PrototypeSceneBuilder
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

        // Başlangıç çizgisi (4 oyuncu yan yana dizilir).
        var line = GameObject.CreatePrimitive(PrimitiveType.Cube);
        line.name = "BaslangicCizgisi";
        Object.DestroyImmediate(line.GetComponent<Collider>());
        line.transform.position = new Vector3(0f, 0.01f, 1.2f);
        line.transform.localScale = new Vector3(14f, 0.02f, 0.4f);
        line.GetComponent<Renderer>().sharedMaterial = mats.line;

        // ---------- Oyuncu prefab'ı ----------
        var ball = CreateBall(mats, "KartopuOyuncu");
        ball.AddComponent<NetworkObject>();
        var nt = ball.AddComponent<NetworkTransform>();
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
        var cam = SetupCamera();
        cam.transform.position = new Vector3(0f, 6f, -12f);
        cam.transform.LookAt(Vector3.zero);

        EditorSceneManager.SaveScene(scene, OnlineScene);
        AddSceneToBuildFirst(OnlineScene);
        PlayerSettings.runInBackground = true; // birden fazla pencereyle test için
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = nmGo;
        Debug.Log("Kartopu: online sahne kuruldu → " + OnlineScene + " (Build Settings'e de eklendi).");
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

        var visual = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        visual.name = "Gorsel";
        Object.DestroyImmediate(visual.GetComponent<Collider>());
        visual.transform.SetParent(ball.transform, false);
        visual.GetComponent<Renderer>().sharedMaterial = mats.snow;

        var ctrl = ball.AddComponent<SnowballController>();
        ctrl.visual = visual.transform;
        ball.AddComponent<SnowballVisualRoll>().visual = visual.transform;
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
