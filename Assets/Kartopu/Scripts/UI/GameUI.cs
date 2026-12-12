using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
#endif

/// <summary>
/// Kış temalı oyun arayüzü (tasarım: "Kartopu Yarışı arayüz tasarımları").
/// Oyun açılınca kendiliğinden kurulur, sahneye bir şey eklemek gerekmez.
/// Ekranlar: Ana menü → Lobi (3B dönen kartopu portreleri) → Yarış HUD'u → TV stüdyosu podyumu.
/// Eski OnGUI ekranları bu arayüz açıkken kendini gizler; F1 test bilgilerini açar.
/// </summary>
public partial class GameUI : MonoBehaviour
{
    public static GameUI Instance { get; private set; }
    public static bool Active => Instance != null;
    /// <summary>F1 ile açılan eski test göstergesi.</summary>
    public static bool ShowDebug;

    enum View { None, Menu, Lobby, LobbyCompact, Hud, Results, Finale }

    RectTransform canvasRt;
    RectTransform menuRoot, lobbyRoot, compactRoot, hudRoot, resultsRoot, modalRoot, toastRoot, fadeRoot;
    Image fade;
    View view = View.None;
    NetworkLauncher launcher;
    SnowballController offlineBall;
    bool lobbyCollapsed;
    RaceState lastState = RaceState.Lobi;
    float viewSince;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (FindFirstObjectByType<GameUI>()) return;
        new GameObject("KisArayuzu").AddComponent<GameUI>();
    }

    void Awake()
    {
        if (Instance && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        launcher = FindFirstObjectByType<NetworkLauncher>();
        Build();
        if (!FindFirstObjectByType<MusicPlayer>()) gameObject.AddComponent<MusicPlayer>();
        ShowcaseStage.Ensure();
    }

    void OnDestroy()
    {
        OnDisableFeedback();
        if (Instance == this) Instance = null;
    }

    // ---------------- Kurulum ----------------

    void Build()
    {
        EnsureEventSystem();

        var canvasGo = new GameObject("Tuval", typeof(RectTransform));
        canvasGo.transform.SetParent(transform, false);
        canvasGo.layer = 5;
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
        canvasGo.AddComponent<GraphicRaycaster>();
        canvasRt = (RectTransform)canvasGo.transform;

        menuRoot = Layer("Menu");
        lobbyRoot = Layer("Lobi");
        hudRoot = Layer("HUD");
        compactRoot = Layer("LobiKucuk");
        resultsRoot = Layer("Sonuc");
        toastRoot = Layer("Bildirimler");
        modalRoot = Layer("Pencereler");
        fadeRoot = Layer("Gecis");

        BuildMenu();
        BuildLobby();
        BuildCompact();
        BuildHud();
        BuildFeedback();
        BuildResults();
        BuildModals();
        BuildToasts();

        fade = fadeRoot.gameObject.AddComponent<Image>();
        fade.color = new Color(1f, 1f, 1f, 0f);
        fade.raycastTarget = false;

        foreach (var r in new[] { menuRoot, lobbyRoot, hudRoot, compactRoot, resultsRoot, modalRoot })
            r.gameObject.SetActive(false);
    }

    RectTransform Layer(string name)
    {
        var rt = KisUI.Node(canvasRt, name);
        KisUI.Stretch(rt);
        return rt;
    }

    static void EnsureEventSystem()
    {
        if (FindFirstObjectByType<EventSystem>()) return;
        var go = new GameObject("EventSystem");
        go.AddComponent<EventSystem>();
#if ENABLE_INPUT_SYSTEM
        go.AddComponent<InputSystemUIInputModule>();
#else
        go.AddComponent<StandaloneInputModule>();
#endif
    }

    /// <summary>Tam ekran arka plan görseli (Resources/UI/...), oranı koruyarak ekranı kaplar.</summary>
    static Image Backdrop(RectTransform parent, string resource, Color fallback)
    {
        var holder = KisUI.Node(parent, "Arkaplan");
        KisUI.Stretch(holder);
        var bgColor = holder.gameObject.AddComponent<Image>();
        bgColor.color = fallback;
        bgColor.raycastTarget = false;
        var tex = Resources.Load<Texture2D>(resource);
        if (!tex) return bgColor;
        var pic = KisUI.Node(holder, "Gorsel");
        var img = pic.gameObject.AddComponent<Image>();
        img.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        img.raycastTarget = false;
        pic.anchorMin = pic.anchorMax = new Vector2(0.5f, 0.5f);
        pic.sizeDelta = new Vector2(1920f, 1080f);
        var fit = pic.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        fit.aspectRatio = (float)tex.width / tex.height;
        return img;
    }

    // ---------------- Akış ----------------

    void Update()
    {
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        if (kb != null && kb.f1Key.wasPressedThisFrame) ShowDebug = !ShowDebug;
        bool esc = kb != null && kb.escapeKey.wasPressedThisFrame;
#else
        if (Input.GetKeyDown(KeyCode.F1)) ShowDebug = !ShowDebug;
        bool esc = Input.GetKeyDown(KeyCode.Escape);
#endif
        if (esc)
        {
            bool inGame = view == View.Hud || view == View.LobbyCompact || view == View.Results;
            if (modalRoot.gameObject.activeSelf)
            {
                // Ayarlar ESC menüsünden açıldıysa ESC menüye geri döner
                if (inGame && settingsPanel.gameObject.activeSelf) OpenPause();
                else CloseModals();
            }
            else if (inGame) OpenPause();
        }

        if (!launcher) launcher = FindFirstObjectByType<NetworkLauncher>();
        var nm = NetworkManager.Singleton;
        bool online = nm && (nm.IsClient || nm.IsServer);
        var race = RaceManager.Instance;

        View want;
        if (launcher && !online) want = View.Menu;
        else if (online && (!race || !race.IsSpawned)) want = View.Lobby;
        else if (!race) want = View.Hud;
        else
        {
            switch (race.State)
            {
                case RaceState.Lobi: want = lobbyCollapsed ? View.LobbyCompact : View.Lobby; break;
                case RaceState.Bitti: want = View.Results; break;
                default: want = View.Hud; break;
            }
            if (race.IsSpawned && race.State != lastState)
            {
                OnRaceStateChanged(lastState, race.State);
                lastState = race.State;
            }
        }
        if (!online) { lobbyCollapsed = false; lastState = RaceState.Lobi; }

        // Son sinematik (Kardan Dayı) oynarken arayüz gizli; bitince liderlik tablosu gelir.
        if (DayiFinale.Playing)
        {
            if (race && race.IsSpawned && race.State == RaceState.Bitti) want = View.Finale;
            else DayiFinale.Stop(); // host lobiye döndürdü / bağlantı koptu
        }
        if (want != view) SwitchTo(want);

        switch (view)
        {
            case View.Menu: UpdateMenu(); break;
            case View.Lobby: UpdateLobby(); break;
            case View.LobbyCompact: UpdateCompact(); UpdateHud(); break;
            case View.Hud: UpdateHud(); break;
            case View.Results: UpdateResults(); break;
        }
        UpdateToasts();

        if (fade.color.a > 0f)
        {
            var c = fade.color;
            c.a = Mathf.MoveTowards(c.a, 0f, Time.unscaledDeltaTime * 1.8f);
            fade.color = c;
        }

        var stage = ShowcaseStage.Instance;
        if (stage)
        {
            var mode = view == View.Lobby ? ShowcaseStage.Mode.Lobby
                     : view == View.Results && Time.time - viewSince > 0.35f ? ShowcaseStage.Mode.Podium
                     : view == View.Results ? stage.CurrentMode
                     : ShowcaseStage.Mode.Off;
            stage.SetMode(mode);
        }

        var music = MusicPlayer.Instance;
        if (music)
            music.Play(view == View.Results ? MusicPlayer.Track.Podyum
                     : view == View.Hud || view == View.Finale ? MusicPlayer.Track.Yaris
                     : MusicPlayer.Track.Menu);
    }

    void SwitchTo(View v)
    {
        var old = view;
        view = v;
        viewSince = Time.time;
        menuRoot.gameObject.SetActive(v == View.Menu);
        lobbyRoot.gameObject.SetActive(v == View.Lobby);
        compactRoot.gameObject.SetActive(v == View.LobbyCompact);
        hudRoot.gameObject.SetActive(v == View.Hud || v == View.LobbyCompact);
        resultsRoot.gameObject.SetActive(v == View.Results);
        if (v != View.Menu) CloseModals();
        if (v == View.Results) { OnResultsShown(); Flash(new Color(1f, 1f, 1f, 1f)); }
        else if (old == View.Results) Flash(new Color(1f, 1f, 1f, 0.8f));
        else if (old == View.Menu && v == View.Lobby) Flash(new Color(0.97f, 0.98f, 1f, 0.9f));
    }

    void Flash(Color c) => fade.color = c;

    void OnRaceStateChanged(RaceState from, RaceState to)
    {
        // Köy yıkımından sonra: Kardan Dayı sinematiği, ardından liderlik tablosu
        if (to == RaceState.Bitti && from == RaceState.Yaris) DayiFinale.Play();
        if (to == RaceState.GeriSayim)
        {
            // Yarış başı kamera turu
            var race = RaceManager.Instance;
            if (SnowballCamera.Main && race) SnowballCamera.Main.PlayIntro(race.introSeconds + 0.6f);
            Banner("KARTOPU YARIŞI", "Uludağ Zirve · hazır ol!", KisUI.Gold, Mathf.Max(1.5f, race ? race.introSeconds : 2f));
            lobbyCollapsed = false;
            var me = LocalNet();
            if (me) me.SetReady(false);
        }
        if (to == RaceState.Yaris && PhoneLink.Instance) PhoneLink.Instance.Buzz(PhoneHaptics.Go); // "BAŞLA!" telefonda hissedilsin
    }

    // ---------------- Ortak yardımcılar ----------------

    static SnowballNetwork LocalNet()
    {
        foreach (var p in SnowballNetwork.All)
            if (p && p.IsOwner) return p;
        return null;
    }

    SnowballController LocalBall()
    {
        var n = LocalNet();
        if (n) return n.Ball;
        var nm = NetworkManager.Singleton;
        if (nm && nm.IsListening) return null;
        if (!offlineBall) offlineBall = FindFirstObjectByType<SnowballController>();
        return offlineBall;
    }

    static SnowballNetwork PlayerInSlot(int slot)
    {
        foreach (var p in SnowballNetwork.All)
            if (p && p.Slot == slot) return p;
        return null;
    }

    static bool IsHost => NetworkManager.Singleton && NetworkManager.Singleton.IsServer;

    /// <summary>Uzun takma adı kısalt ("Kartopuİmparatoru" → "Kartopuİm…").</summary>
    static string ShortName(string name, int max)
    {
        if (string.IsNullOrEmpty(name) || name.Length <= max) return name;
        return name.Substring(0, Mathf.Max(1, max - 1)) + "…";
    }

    static string AccessoryName(int slot)
    {
        var list = SnowballCosmetics.Catalog;
        if (list == null || list.Length == 0 || slot < 0) return "";
        string n = list[slot % list.Length].name.ToLowerInvariant();
        if (n.Contains("geyik")) return "Geyik boynuzu";
        if (n.Contains("agac") || n.Contains("toka")) return "Yılbaşı ağacı toka";
        if (n.Contains("sapka") || n.Contains("şapka")) return "Yılbaşı şapkası";
        if (n.Contains("tac") || n.Contains("taç")) return "Taç";
        return "Aksesuar";
    }

    /// <summary>Bir yazıyı kısa süre büyütüp yerine oturtan "pop" efekti için ölçek.</summary>
    static float Pop(float since, float strength = 0.35f)
    {
        if (since < 0f) return 1f;
        float t = Mathf.Clamp01(since / 0.35f);
        return 1f + strength * (1f - t) * (1f - t) * Mathf.Cos(t * 8f);
    }
}
