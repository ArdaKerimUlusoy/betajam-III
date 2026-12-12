using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Arayüz ve müzik dosyalarının içe aktarma ayarları + yeni aksesuar FBX'i gelince prefab'ları kendiliğinden kur.
/// </summary>
public class KartopuAssetSetup : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetPath.Replace('\\', '/').Contains("/Resources/UI/")) return;
        var ti = (TextureImporter)assetImporter;
        ti.textureType = TextureImporterType.Default;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.mipmapEnabled = false;
        ti.npotScale = TextureImporterNPOTScale.None;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.maxTextureSize = 2048;
        ti.alphaIsTransparency = true;
    }

    void OnPreprocessAudio()
    {
        if (!assetPath.Replace('\\', '/').Contains("/Resources/Muzik/")) return;
        var ai = (AudioImporter)assetImporter;
        var s = ai.defaultSampleSettings;
        s.loadType = AudioClipLoadType.Streaming;
        ai.defaultSampleSettings = s;
    }
}

[InitializeOnLoad]
static class KartopuAccessoryAutoBuild
{
    const string FbxDir = "Assets/Kartopu/Modeller/Aksesuarlar";
    const string PrefabDir = "Assets/Kartopu/Resources/Aksesuarlar";
    const int FitVersion = 3; // 2: tokalar (geyik, ağaç) topu sarar, küçültülmez · 3: ağaç tokası da geyik gibi topu sarar

    static KartopuAccessoryAutoBuild()
    {
        EditorApplication.delayCall += Check;
    }

    static void Check()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || !Directory.Exists(FbxDir)) return;
        var fbxFiles = Directory.GetFiles(FbxDir, "*.fbx");
        var prefabFiles = Directory.Exists(PrefabDir) ? Directory.GetFiles(PrefabDir, "*.prefab") : new string[0];
        System.DateTime newestFbx = System.DateTime.MinValue, oldestPrefab = System.DateTime.MaxValue;
        foreach (var f in fbxFiles) { var t = File.GetLastWriteTimeUtc(f); if (t > newestFbx) newestFbx = t; }
        foreach (var f in prefabFiles) { var t = File.GetLastWriteTimeUtc(f); if (t < oldestPrefab) oldestPrefab = t; }
        // Yeni ya da değişmiş aksesuar modeli varsa prefab'ları yeniden kur.
        // Yerleştirme kuralı değişince (FitVersion) de bir kez yeniden kur.
        bool oldRules = EditorPrefs.GetInt("kartopu_aksesuar_surum", 0) < FitVersion;
        if (fbxFiles.Length > prefabFiles.Length || newestFbx > oldestPrefab || oldRules)
        {
            EditorPrefs.SetInt("kartopu_aksesuar_surum", FitVersion);
            Debug.Log($"Kartopu: aksesuar modelleri değişmiş ({fbxFiles.Length} model) — aksesuarlar yeniden kuruluyor.");
            PrototypeSceneBuilder.BuildAccessories();
        }
    }
}
