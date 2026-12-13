using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Kartopu → Mekanik Klipleri menüsü: parkur sahnesini açar, Play'e girer, MechanicClips'i başlatır ve her
/// mekaniği Unity Recorder ile AYRI bir MP4 olarak kaydeder (1920x1080, 60 fps):
///   Kayitlar/Klipler_TARIH/01_Telefon_Kumanda.mp4, 02_Buyume.mp4, 03_Kar_Atma.mp4 ...
/// Recorder paketi yoksa yalnızca oynatır: OBS / Win+Alt+R ile kaydedin, klipler arasında 1 sn siyah ekran olur,
/// klip adları ve süreleri Kayitlar/klipler.txt'ye yazılır.
/// </summary>
[InitializeOnLoad]
public static class MechanicClipRecorder
{
    const string ScenePath = "Assets/Kartopu/Prototip/OnlineParkur.unity";
    const string KeyPending = "Kartopu.Clips.Pending";   // 0 yok, 1 yazılı kayıt, 2 yazısız kayıt, 3 sadece oynat
    static bool recordClips;
    static string folder;
    static object controller;
    static Type controllerType;

    static MechanicClipRecorder()
    {
        EditorApplication.playModeStateChanged += OnPlayMode;
    }

    [MenuItem("Kartopu/Mekanik Klipleri/Kaydet - her mekanik ayrı video (alt yazılı)", priority = 210)]
    static void RecordWithCaptions() => Launch(1);

    [MenuItem("Kartopu/Mekanik Klipleri/Kaydet - her mekanik ayrı video (alt yazısız)", priority = 211)]
    static void RecordClean() => Launch(2);

    [MenuItem("Kartopu/Mekanik Klipleri/Sadece Oynat (kayıt yok)", priority = 212)]
    static void PlayOnly() => Launch(3);

    static void Launch(int mode)
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("[Klipler] Önce Play'den çıkın."); return; }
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
            recordClips = mode != 3;
            folder = Path.GetFullPath(Path.Combine("Kayitlar", "Klipler_" + DateTime.Now.ToString("yyyyMMdd_HHmmss")));
            if (recordClips && !RecorderAvailable())
            {
                recordClips = false;
                Debug.LogWarning("[Klipler] Unity Recorder paketi yok: klipler kayıtsız oynuyor. " +
                                 "Window → Package Manager → Unity Registry → Recorder'ı kurun ya da OBS / Win+Alt+R ile kaydedin.");
            }
            MechanicClips.ClipStarted -= OnClipStarted;
            MechanicClips.ClipEnded -= OnClipEnded;
            MechanicClips.Finished -= OnFinished;
            MechanicClips.ClipStarted += OnClipStarted;
            MechanicClips.ClipEnded += OnClipEnded;
            MechanicClips.Finished += OnFinished;
            MechanicClips.Begin(mode != 2);
        }
        else if (change == PlayModeStateChange.ExitingPlayMode)
        {
            MechanicClips.ClipStarted -= OnClipStarted;
            MechanicClips.ClipEnded -= OnClipEnded;
            MechanicClips.Finished -= OnFinished;
            StopRecording();
        }
    }

    static void OnClipStarted(string name)
    {
        if (recordClips) StartRecording(name);
    }

    static void OnClipEnded() => StopRecording();

    static void OnFinished()
    {
        MechanicClips.ClipStarted -= OnClipStarted;
        MechanicClips.ClipEnded -= OnClipEnded;
        MechanicClips.Finished -= OnFinished;
        StopRecording();
        EditorApplication.ExitPlaymode();
        if (recordClips && Directory.Exists(folder))
        {
            Debug.Log("[Klipler] Klipler kaydedildi: " + folder);
            EditorUtility.RevealInFinder(folder);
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

    static bool RecorderAvailable() =>
        T("RecorderControllerSettings") != null && T("MovieRecorderSettings") != null &&
        T("GameViewInputSettings") != null && T("RecorderController") != null;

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

    static void StartRecording(string clipName)
    {
        StopRecording();
        var tSettings = T("RecorderControllerSettings");
        var tMovie = T("MovieRecorderSettings");
        var tGame = T("GameViewInputSettings");
        controllerType = T("RecorderController");
        try
        {
            Directory.CreateDirectory(folder);
            var settings = ScriptableObject.CreateInstance(tSettings);
            var movie = ScriptableObject.CreateInstance(tMovie);
            movie.name = clipName;
            Set(movie, "Enabled", true);
            Set(movie, "OutputFile", Path.Combine(folder, clipName));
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

            controller = Activator.CreateInstance(controllerType, new object[] { settings });
            controllerType.GetMethod("PrepareRecording").Invoke(controller, null);
            controllerType.GetMethod("StartRecording").Invoke(controller, null);
            Debug.Log("[Klipler] Kayıt: " + clipName + ".mp4");
        }
        catch (Exception e)
        {
            controller = null;
            Debug.LogWarning("[Klipler] '" + clipName + "' kaydı başlatılamadı: " + (e.InnerException ?? e).Message);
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
        catch (Exception e) { Debug.LogWarning("[Klipler] Kayıt durdurulurken: " + (e.InnerException ?? e).Message); }
        controller = null;
    }
}
