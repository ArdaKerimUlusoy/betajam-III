using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Kartopu → Tanıtım Videosu menüsü: parkur sahnesini açar, Play'e girer, oyunu kendi kendine oynatır
/// (DemoMode) ve Unity Recorder ile 1920x1080 60fps MP4 kaydeder. Tanıtım bitince kayıt durur, Play kapanır,
/// video klasörü açılır. Recorder paketi yoksa yalnızca oynatır (o zaman OBS ya da Win+Alt+R ile kaydedin).
/// Video: proje klasöründe Kayitlar/KartopuTanitim.mp4
/// </summary>
[InitializeOnLoad]
public static class DemoRecorder
{
    const string ScenePath = "Assets/Kartopu/Prototip/OnlineParkur.unity";
    const string KeyPending = "Kartopu.Demo.Pending";   // 0 yok, 1 yazılı kayıt, 2 yazısız kayıt, 3 sadece oynat
    static object controller;
    static string outputName = "KartopuTanitim";
    static Type controllerType;

    static DemoRecorder()
    {
        EditorApplication.playModeStateChanged += OnPlayMode;
    }

    [MenuItem("Kartopu/Tanıtım Videosu/Kaydet (alt yazılı)", priority = 200)]
    static void RecordWithCaptions() => Launch(1);

    [MenuItem("Kartopu/Tanıtım Videosu/Kaydet (alt yazısız)", priority = 201)]
    static void RecordClean() => Launch(2);

    [MenuItem("Kartopu/Tanıtım Videosu/Sadece Oynat (kayıt yok)", priority = 202)]
    static void PlayOnly() => Launch(3);

    static void Launch(int mode)
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("[Tanıtım] Önce Play'den çıkın."); return; }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (File.Exists(ScenePath)) EditorSceneManager.OpenScene(ScenePath);
        SessionState.SetInt(KeyPending, mode);
        EditorApplication.EnterPlaymode();
    }

    static void OnPlayMode(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.EnteredPlayMode)
        {
            int mode = SessionState.GetInt(KeyPending, 0);
            if (mode == 0) return;
            SessionState.SetInt(KeyPending, 0);
            DemoMode.Finished -= OnDemoFinished;
            DemoMode.Finished += OnDemoFinished;
            if (mode != 3) StartRecording();
            DemoMode.Begin(mode != 2);
        }
        else if (change == PlayModeStateChange.ExitingPlayMode)
        {
            DemoMode.Finished -= OnDemoFinished;
            StopRecording();
        }
    }

    static void OnDemoFinished()
    {
        DemoMode.Finished -= OnDemoFinished;
        bool recorded = controller != null;
        StopRecording();
        EditorApplication.ExitPlaymode();
        if (recorded)
        {
            string dir = Path.GetFullPath("Kayitlar");
            string file = Path.Combine(dir, outputName + ".mp4");
            Debug.Log("[Tanıtım] Video kaydedildi: " + file);
            EditorUtility.RevealInFinder(File.Exists(file) ? file : dir);
        }
    }

    // ---------------- Unity Recorder (paket bağımlılığı olmasın diye yansımayla) ----------------

    static Type T(string name)
    {
        foreach (var ns in new[] { "UnityEditor.Recorder.", "UnityEditor.Recorder.Input." })
        {
            var t = Type.GetType(ns + name + ", Unity.Recorder.Editor");
            if (t != null) return t;
        }
        return null;
    }

    static void Set(object o, string member, object value)
    {
        var t = o.GetType();
        var p = t.GetProperty(member, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (p != null && p.CanWrite) { p.SetValue(o, value); return; }
        var f = t.GetField(member, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (f != null) f.SetValue(o, value);
    }

    static object Get(object o, string member)
    {
        var p = o.GetType().GetProperty(member, BindingFlags.Public | BindingFlags.Instance);
        return p != null ? p.GetValue(o) : null;
    }

    static void StartRecording()
    {
        var tSettings = T("RecorderControllerSettings");
        var tMovie = T("MovieRecorderSettings");
        var tGame = T("GameViewInputSettings");
        controllerType = T("RecorderController");
        if (tSettings == null || tMovie == null || tGame == null || controllerType == null)
        {
            Debug.LogWarning("[Tanıtım] Unity Recorder paketi yok: tanıtım kayıtsız oynuyor. " +
                             "Window → Package Manager → Unity Registry → Recorder'ı kurun ya da OBS / Win+Alt+R ile kaydedin.");
            return;
        }
        try
        {
            Directory.CreateDirectory("Kayitlar");
            var settings = ScriptableObject.CreateInstance(tSettings);
            var movie = ScriptableObject.CreateInstance(tMovie);
            movie.name = "KartopuTanitim";
            Set(movie, "Enabled", true);
            // Her kayıt yeni dosya: eskisi bir oynatıcıda açıksa (kilitliyse) kayıt yine başlar, eski videolar da kalır
            outputName = "KartopuTanitim_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
            Set(movie, "OutputFile", Path.GetFullPath(Path.Combine("Kayitlar", outputName)));
            var game = Activator.CreateInstance(tGame);
            Set(game, "OutputWidth", 1920);
            Set(game, "OutputHeight", 1080);
            Set(movie, "ImageInputSettings", game);
            var audio = Get(movie, "AudioInputSettings");
            if (audio != null) Set(audio, "PreserveAudio", true);

            tSettings.GetMethod("AddRecorderSettings").Invoke(settings, new object[] { movie });
            tSettings.GetMethod("SetRecordModeToManual").Invoke(settings, null);
            Set(settings, "FrameRate", 60f);
            Set(settings, "CapFrameRate", true);

            // Dikkat: Unity nesneleri bool'a dönüşebildiği için diziyle veriyoruz (yoksa CreateInstance(Type, bool) seçiliyor)
            controller = Activator.CreateInstance(controllerType, new object[] { settings });
            controllerType.GetMethod("PrepareRecording").Invoke(controller, null);
            controllerType.GetMethod("StartRecording").Invoke(controller, null);
            Debug.Log("[Tanıtım] Kayıt başladı (1920x1080, 60 fps) → Kayitlar/" + outputName + ".mp4");
        }
        catch (Exception e)
        {
            controller = null;
            Debug.LogWarning("[Tanıtım] Kayıt başlatılamadı, kayıtsız oynuyor: " + (e.InnerException ?? e).Message);
        }
    }

    static void StopRecording()
    {
        if (controller == null) return;
        try
        {
            var isRec = controllerType.GetMethod("IsRecording");
            if (isRec == null || (bool)isRec.Invoke(controller, null))
                controllerType.GetMethod("StopRecording").Invoke(controller, null);
        }
        catch (Exception e) { Debug.LogWarning("[Tanıtım] Kayıt durdurulurken: " + (e.InnerException ?? e).Message); }
        controller = null;
    }
}
