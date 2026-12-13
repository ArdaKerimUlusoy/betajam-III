using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Tanıtım videosu modu: oyun kendi kendini oynar ve tüm mekanikleri gösterir.
/// Akış: ana menü (4 sn) → AI VS lobisi (5 sn) → 4 yapay zekâ yarışır → köy → sonuç + Noel Dayı finali → biter.
/// Yönetmen kamera ilginç olaylara geçer; sırayla 7 buff'ın hepsi kullandırılır, bir yutma sahnesi kurulur.
/// Alt köşede o an görünen mekaniğin kısa açıklaması çıkar (ShowCaptions).
/// Başlatma: Unity menüsü Kartopu → Tanıtım Videosu, ya da ana menüdeyken Ctrl+F9 (kayıt için OBS / Win+Alt+R).
/// </summary>
public class DemoMode : MonoBehaviour
{
    public static bool Active { get; private set; }
    public static bool ShowCaptions = true;
    /// <summary>Tanıtım bitti (kayıt durdurulabilir).</summary>
    public static event Action Finished;

    static DemoMode instance;
    CinematicCam cine;
    SnowballController hero;
    bool heroFinished;

    enum Phase { Idle, Menu, Lobby, Race, End }
    Phase phase;
    float phaseStart, raceStart, lastSwitch, focusUntil, nextBuffAt, endAt = -1f;
    int buffIndex, swallowShows;
    SnowballController focus;
    readonly Dictionary<string, float> captionLast = new Dictionary<string, float>();
    readonly Dictionary<string, int> captionCount = new Dictionary<string, int>();
    float nextFeatureCheck;
    bool sawFinale, sawVillage;
    readonly HashSet<SnowballController> hooked = new HashSet<SnowballController>();

    static readonly BuffType[] BuffOrder =
    {
        BuffType.Turbo, BuffType.KarFirtinasi, BuffType.GudumluKartopu, BuffType.BuzMayini,
        BuffType.BuzZirhi, BuffType.SinirsizKar, BuffType.CigDalgasi,
    };

    // Alt yazı
    Canvas capCanvas;
    RectTransform capBox;
    Text capTitle, capText;
    float capUntil = -1f, capShownAt;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (instance) return;
        var go = new GameObject("DemoMode");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<DemoMode>();
    }

    /// <summary>Tanıtımı başlat (ana menüdeyken).</summary>
    public static void Begin(bool captions)
    {
        ShowCaptions = captions;
        if (!instance) Boot();
        instance.StartDemo();
    }

    void StartDemo()
    {
        Active = true;
        phase = Phase.Menu;
        phaseStart = Time.time;
        buffIndex = swallowShows = 0;
        focus = null;
        endAt = -1f;
        sawFinale = sawVillage = false;
        captionLast.Clear();
        captionCount.Clear();
        hooked.Clear();
        hero = null;
        heroFinished = false;
        if (!cine) cine = gameObject.AddComponent<CinematicCam>();
        cine.StopAll();
        cine.ResetShot();
    }

    void Finish()
    {
        if (!Active) return;
        Active = false;
        phase = Phase.Idle;
        HideCaption();
        if (cine) cine.StopAll();
        Finished?.Invoke();
    }

    void Update()
    {
        // Elle başlatma: ana menüde Ctrl+F9
        var kb = Keyboard.current;
        if (!Active && kb != null && kb.f9Key.wasPressedThisFrame && (kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed))
        {
            var nmk = NetworkManager.Singleton;
            if (!nmk || !nmk.IsListening) Begin(!kb.leftShiftKey.isPressed);
        }
        UpdateCaption();
        if (!Active) return;

        var nm = NetworkManager.Singleton;
        var race = RaceManager.Instance;
        switch (phase)
        {
            case Phase.Menu:
                if (Time.time - phaseStart < 4f) return;
                var launcher = FindFirstObjectByType<NetworkLauncher>();
                if (!launcher) { Finish(); return; }
                AiMode.Begin(launcher);
                phase = Phase.Lobby;
                phaseStart = Time.time;
                Caption("KARTOPU YARIŞI", "4 oyuncu · her biri kendi bilgisayarında · telefon kumanda", 4.5f);
                break;

            case Phase.Lobby:
                if (!nm || !nm.IsListening) { if (Time.time - phaseStart > 3f) Finish(); return; }
                if (Time.time - phaseStart > 1.5f && Time.time - phaseStart < 2f)
                    Caption("LOBİ", "QR'ı telefonla okut → telefon kumanda olur (eğ: dön, öne eğ: hızlan)", 4f);
                if (Time.time - phaseStart < 6f || !race || race.State != RaceState.Lobi || SnowballNetwork.All.Count < 4) return;
                race.ServerStartRace();
                phase = Phase.Race;
                phaseStart = Time.time;
                raceStart = -1f;
                break;

            case Phase.Race:
                if (!nm || !nm.IsListening) { Finish(); return; }
                RaceStep(race);
                break;

            case Phase.End:
                if (Time.time >= endAt - 4.5f && cine) cine.ShowEndCard();
                if (Time.time >= endAt) Finish();
                break;
        }
    }

    // ---------------------------------------------------------------- Yarış

    void RaceStep(RaceManager race)
    {
        if (!race) return;
        HookBalls();

        if (race.State == RaceState.Yaris && raceStart < 0f)
        {
            raceStart = Time.time;
            nextBuffAt = Time.time + 9f;
            foreach (var n in SnowballNetwork.All) if (n && n.IsMine) hero = n.Ball;
            cine.Running = true;
            Caption("YARIŞ BAŞLADI", "Yokuş aşağı yuvarlan, kar topla, büyü!", 4f);
        }

        if (race.State == RaceState.Yaris)
        {
            float t = Time.time - raceStart;
            Director();
            if (hero && !heroFinished && race.HasFinished(hero.GetComponent<SnowballNetwork>().Slot))
            {
                heroFinished = true;
                Focus(hero, 4f);
                cine.Event(hero, "bitis", 3.5f);
                Caption("BİTİŞ!", "Ama yarış bitmedi: sırada köy var", 3.5f);
            }
            if (Time.time >= nextBuffAt) ShowNextBuff();
            if (swallowShows == 0 && t > 40f) StageSwallow();
            else if (swallowShows == 1 && t > 95f) StageSwallow();
            if (Time.time >= nextFeatureCheck) { nextFeatureCheck = Time.time + 0.5f; FeatureCaptions(); }
        }
        else if (race.State == RaceState.Bitti)
        {
            if (DayiFinale.Playing)
            {
                if (!sawFinale) { sawFinale = true; Caption("NOEL DAYI FİNALİ", "Kazanan kutlanır!", 4f); }
            }
            else if (endAt < 0f && (sawFinale || Time.time - phaseStart > 20f))
            {
                endAt = Time.time + 11f; // sonuç ekranı + kapanış kartı
                Caption("SONUÇLAR", "Puan = varış sırası + topun boyu + köyde yıktıkların", 5f);
                phase = Phase.End;
            }
        }
        // Güvenlik: tanıtım 7 dakikayı geçmesin
        if (Time.time - phaseStart > 420f) Finish();
    }

    void HookBalls()
    {
        foreach (var n in SnowballNetwork.All)
        {
            if (!n || !n.Ball || hooked.Contains(n.Ball)) continue;
            var b = n.Ball;
            hooked.Add(b);
            var buffs = b.GetComponent<SnowballBuffs>();
            if (buffs) buffs.Used += t => OnBuffUsed(b, t);
            b.TierChanged += (from, to) => { if (to > from && b == focus && to == SnowballTier.Dev) cine.Event(b, "dev", 2.5f); if (to > from && b == focus) CaptionOnce("buyume", "BÜYÜME ÖDÜLÜ", "Büyüdükçe topa dal, kozalak, hediye yapışır", 3.5f, 60f, 1); };
            var thr = b.GetComponent<SnowballThrower>();
            if (thr) thr.Launched += _ => { if (b == focus) CaptionOnce("kar", "KAR AT", "Önündekini vur, yavaşlat — ama atmak topunu biraz küçültür", 3.5f, 45f, 2); };
        }
        if (!sawVillage)
        {
            sawVillage = true;
            VillageField.Smashed += OnSmashed;
            SnowballSwallow.AnySwallowed += OnSwallowed;
            SnowballSwallow.AnyEscaped += OnEscaped;
        }
    }

    void OnDestroy()
    {
        VillageField.Smashed -= OnSmashed;
        SnowballSwallow.AnySwallowed -= OnSwallowed;
        SnowballSwallow.AnyEscaped -= OnEscaped;
    }

    void OnBuffUsed(SnowballController b, BuffType t)
    {
        if (!Active || b != focus) return; // başka topa zıplama: yalnızca izlediğimiz top
        focusUntil = Mathf.Max(focusUntil, Time.time + 4f);
        if (t == BuffType.CigDalgasi) cine.Event(b, "cig", 3f);
        Caption("BUFF: " + SnowballBuffs.Names[(int)t].ToUpperInvariant(), BuffLine(t), 4f);
    }

    static string BuffLine(BuffType t)
    {
        switch (t)
        {
            case BuffType.Turbo: return "Kısa süre çok hızlı";
            case BuffType.KarFirtinasi: return "Etraftaki kar seni hızla büyütür";
            case BuffType.SinirsizKar: return "Kar atmak seni küçültmez";
            case BuffType.BuzZirhi: return "Bir sonraki çarpmayı/isabeti emer";
            case BuffType.GudumluKartopu: return "Öndeki rakibi kendisi bulur";
            case BuffType.BuzMayini: return "Arkana mayın bırak, üstünden geçen kayar";
            case BuffType.CigDalgasi: return "Öndekilerin üstüne çığ";
        }
        return "";
    }

    void OnSwallowed(SnowballController captor, SnowballController victim)
    {
        if (!Active) return;
        Focus(captor, 6f);
        cine.Event(captor, "yutma", 4f);
        Caption("YUTMA!", "Büyük top küçüğü yutar, karını emer — telefonu salla, kurtul!", 5f);
    }

    void OnEscaped(SnowballController captor, SnowballController victim)
    {
        if (!Active) return;
    }

    void OnSmashed(SnowballController ball, Vector3 pos, int award, int combo)
    {
        if (!Active) return;
        if (combo == 10) cine.Event(ball, "kombo", 3f);
        CaptionOnce("koy", "KÖYÜ YIK", "Bitişten sonra köy: yıktığın her ev puan, art arda yıkım = kombo", 5f, 999f, 1);
    }

    // ---------------------------------------------------------------- Yönetmen

    void Focus(SnowballController b, float seconds)
    {
        if (!b) return;
        focus = b;
        focusUntil = Time.time + seconds;
        lastSwitch = Time.time;
        ApplyFocus();
    }

    void ApplyFocus()
    {
        var cam = SnowballCamera.Main;
        if (cam && focus && cam.target != focus && !cam.IntroPlaying) cam.target = focus;
    }

    void Director()
    {
        if (focus && Time.time < focusUntil) { ApplyFocus(); return; }
        if (focus && Time.time - lastSwitch < (focus == hero ? 18f : 10f) && !focus.Consumed) { ApplyFocus(); return; }

        // Sıradaki ilginç top: önünde bir engel/özellik olan, buff tutan, rastgele biraz
        SnowballController best = null;
        float bestScore = float.MinValue;
        foreach (var n in SnowballNetwork.All)
        {
            if (!n || !n.Ball || n.Ball.Consumed) continue;
            float s = UnityEngine.Random.value;
            if (n.Ball == focus) s -= 1.5f; // aynı topta takılı kalmasın
            if (FeatureAhead(n.Ball) != null) s += 2f;
            var bf = n.GetComponent<SnowballBuffs>();
            if (bf && bf.Held != BuffType.Yok) s += 0.7f;
            s += n.Ball.CurrentSize * 0.3f;
            if (s > bestScore) { bestScore = s; best = n.Ball; }
        }
        // "Kendi şahsımızdan": çoğu zaman kendi topumuz, arada rakipler
        // Rakipten sonra hep kendi topumuza dön; kendi topumuzdan sonra %30 ihtimalle bir rakibe
        if (hero && !hero.Consumed && (focus != hero || UnityEngine.Random.value < 0.7f || best == null)) best = hero;
        if (best == focus) { lastSwitch = Time.time; ApplyFocus(); return; }
        if (best) { focus = best; lastSwitch = Time.time; focusUntil = 0f; ApplyFocus(); }
    }

    void ShowNextBuff()
    {
        nextBuffAt = Time.time + 16f;
        if (buffIndex >= BuffOrder.Length) return;
        // Odaktaki topa (yoksa birine) sıradaki buff'ı ver; YZ onu birkaç saniye içinde kullanır
        var target = hero ? hero.GetComponent<SnowballBuffs>() : focus ? focus.GetComponent<SnowballBuffs>() : null;
        if (!target || target.Held != BuffType.Yok)
            foreach (var n in SnowballNetwork.All)
            {
                var bf = n ? n.GetComponent<SnowballBuffs>() : null;
                if (bf && bf.Held == BuffType.Yok && !n.Ball.Consumed) { target = bf; break; }
            }
        if (!target) return;
        target.ServerGive(BuffOrder[buffIndex++]);
        var tb = target.GetComponent<SnowballController>();
        if (tb != focus) Focus(tb, 8f); else focusUntil = Time.time + 6f;
    }

    void StageSwallow()
    {
        swallowShows++;
        // Odaktaki topa en yakın rakibi bul; birini büyüt, diğerini küçült, büyüğü küçüğün peşine sal
        SnowballNetwork a = null, b = null;
        float best = 40f * 40f;
        foreach (var x in SnowballNetwork.All)
            foreach (var y in SnowballNetwork.All)
            {
                if (!x || !y || x == y || x.Ball.Consumed || y.Ball.Consumed || x.Bot == null) continue;
                float d = (x.transform.position - y.transform.position).sqrMagnitude;
                if (focus && x.Ball != focus && y.Ball != focus) d += 400f;
                if (d < best) { best = d; a = x; b = y; }
            }
        if (!a || !b) { swallowShows--; return; }
        b.Ball.SetSize(Mathf.Min(b.Ball.TargetSize, 1.0f));
        a.Ball.SetSize(Mathf.Max(a.Ball.TargetSize, 2.1f));
        a.Bot.Hunt = b.Ball;
        a.Bot.HuntUntil = Time.time + 10f;
        Focus(a.Ball, 8f);
        CaptionOnce("avci", "BÜYÜK TOP AVDA", "Çok büyüksen küçük rakibi yutabilirsin…", 3.5f, 999f, 1);
    }

    // ---------------------------------------------------------------- Özellik alt yazıları

    static Component FeatureAhead(SnowballController b)
    {
        Vector3 p = b.transform.position;
        Vector3 f = b.Forward;
        Component best = null;
        float bestD = float.MaxValue;
        foreach (var c in Features())
        {
            if (!c) continue;
            Vector3 v = c.transform.position - p;
            float along = Vector3.Dot(v, f);
            if (along < -5f || along > 45f) continue;
            if (Mathf.Abs(Vector3.Dot(v, Vector3.Cross(Vector3.up, f))) > 30f) continue;
            if (along < bestD) { bestD = along; best = c; }
        }
        return best;
    }

    static List<Component> featureCache;
    static float featureCacheTime = -10f;

    static List<Component> Features()
    {
        if (featureCache != null && Time.time - featureCacheTime < 10f) return featureCache;
        featureCacheTime = Time.time;
        featureCache = new List<Component>();
        foreach (var g in FindObjectsByType<SizeGate>(FindObjectsSortMode.None)) if (g.entrance) featureCache.Add(g);
        foreach (var o in FindObjectsByType<Obstacle>(FindObjectsSortMode.None)) if (o.type == ObstacleType.BuzDuvar) featureCache.Add(o);
        foreach (var p in FindObjectsByType<Pendulum>(FindObjectsSortMode.None)) featureCache.Add(p);
        foreach (var s in FindObjectsByType<SlalomGate>(FindObjectsSortMode.None)) featureCache.Add(s);
        foreach (var b in FindObjectsByType<BuffBox>(FindObjectsSortMode.None)) featureCache.Add(b);
        return featureCache;
    }

    void FeatureCaptions()
    {
        if (!focus) return;
        var c = FeatureAhead(focus);
        if (!c) return;
        if (c is SizeGate) CaptionOnce("tunel", "ALÇAK TÜNEL", "Büyük top sığmaz → üst yoldan gitmek zorunda; küçükler tünelden", 4.5f, 40f, 2);
        else if (c is Obstacle) CaptionOnce("buz", "BUZ KALESİ", "Büyük top buz duvarını kırar, küçük top aradan dolanır", 4.5f, 40f, 1);
        else if (c is Pendulum) CaptionOnce("sarkac", "SARKAÇLAR", "Zamanlamayı tuttur — çarparsan savrulursun", 4f, 40f, 1);
        else if (c is SlalomGate) CaptionOnce("slalom", "SLALOM", "Kapılardan geç, hızlan", 3.5f, 40f, 1);
        else if (c is BuffBox) CaptionOnce("kutu", "BUFF KUTUSU", "Geçerken al: rastgele bir güç", 3.5f, 50f, 2);
    }

    void CaptionOnce(string key, string title, string text, float seconds, float cooldown, int maxTimes)
    {
        captionCount.TryGetValue(key, out int n);
        if (n >= maxTimes) return;
        if (captionLast.TryGetValue(key, out float last) && Time.time - last < cooldown) return;
        if (Time.time < capUntil - 1f) return; // başka yazı daha yeni çıktı
        captionLast[key] = Time.time;
        captionCount[key] = n + 1;
        Caption(title, text, seconds);
    }

    // ---------------------------------------------------------------- Alt yazı görseli

    void Caption(string title, string text, float seconds)
    {
        if (!ShowCaptions) return;
        EnsureCaptionUi();
        capTitle.text = title;
        capText.text = text;
        capUntil = Time.time + seconds;
        capShownAt = Time.time;
        capBox.gameObject.SetActive(true);
    }

    void HideCaption()
    {
        capUntil = -1f;
        if (capBox) capBox.gameObject.SetActive(false);
    }

    void UpdateCaption()
    {
        if (!capBox || !capBox.gameObject.activeSelf) return;
        float t = Time.time - capShownAt;
        float outT = capUntil - Time.time;
        float a = Mathf.Clamp01(Mathf.Min(t / 0.25f, outT / 0.35f));
        var g = capBox.GetComponent<CanvasGroup>();
        g.alpha = a;
        capBox.anchoredPosition = new Vector2(60f - (1f - Mathf.Clamp01(t / 0.25f)) * 40f, 70f);
        if (outT <= 0f) capBox.gameObject.SetActive(false);
    }

    void EnsureCaptionUi()
    {
        if (capBox) return;
        var go = new GameObject("TanitimYazisi");
        DontDestroyOnLoad(go);
        capCanvas = go.AddComponent<Canvas>();
        capCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        capCanvas.sortingOrder = 5000;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        var box = new GameObject("Kutu");
        box.transform.SetParent(go.transform, false);
        capBox = box.AddComponent<RectTransform>();
        capBox.anchorMin = capBox.anchorMax = capBox.pivot = Vector2.zero;
        capBox.sizeDelta = new Vector2(980f, 120f);
        box.AddComponent<CanvasGroup>();
        var bg = box.AddComponent<Image>();
        bg.color = new Color(0.10f, 0.14f, 0.26f, 0.82f);
        bg.raycastTarget = false;

        var strip = new GameObject("Serit").AddComponent<Image>();
        strip.transform.SetParent(box.transform, false);
        strip.color = KisUI.Gold;
        strip.raycastTarget = false;
        var sr = strip.rectTransform;
        sr.anchorMin = new Vector2(0f, 0f); sr.anchorMax = new Vector2(0f, 1f); sr.pivot = new Vector2(0f, 0.5f);
        sr.sizeDelta = new Vector2(10f, 0f); sr.anchoredPosition = Vector2.zero;

        capTitle = MakeText(box.transform, 44, KisUI.Gold, new Vector2(34f, -12f), 56f);
        capText = MakeText(box.transform, 30, Color.white, new Vector2(34f, -66f), 44f);
    }

    static Text MakeText(Transform parent, int size, Color color, Vector2 pos, float height)
    {
        var t = new GameObject("Yazi").AddComponent<Text>();
        t.transform.SetParent(parent, false);
        var font = Resources.Load<Font>("UI/Baloo2-ExtraBold");
        t.font = font ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.fontSize = size;
        t.color = color;
        t.alignment = TextAnchor.MiddleLeft;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.raycastTarget = false;
        var r = t.rectTransform;
        r.anchorMin = new Vector2(0f, 1f); r.anchorMax = new Vector2(1f, 1f); r.pivot = new Vector2(0f, 1f);
        r.anchoredPosition = pos;
        r.sizeDelta = new Vector2(-50f, height);
        return t;
    }
}

/// <summary>
/// Tanıtımın sinematik kamerası: SnowballCamera'dan SONRA çalışır ve gerektiğinde onun yerine geçer.
/// Çekimler: takip (oyunun kamerası), yandan kayan, önden yüze bakan, yerden alçak sabit, tepeden dron;
/// olaylarda yavaş çekim + yakın yörünge. Üst/alt sinema bantları ve kapanış kartı da burada.
/// </summary>
[DefaultExecutionOrder(10000)]
public class CinematicCam : MonoBehaviour
{
    enum Shot { Chase, Side, Front, Low, Drone, Orbit }

    Shot shot = Shot.Chase;
    float shotStart, shotLen, orbitAngle, side = 1f, slowUntil = -1f;
    Vector3 lowPos, smoothPos;
    bool hasSmooth;
    SnowballController subject;
    int hint;

    RectTransform barTop, barBottom;
    CanvasGroup endCard;
    float barsT, endT = -1f;

    public bool Running { get; set; }

    readonly HashSet<string> slowUsed = new HashSet<string>();
    float lastSlow = -100f;

    /// <summary>Olay oldu: bu topa yakın yörünge çekimi. slowKey verilirse o olay türü videoda yalnızca
    /// bir kez ve son ağır çekimden en az 30 sn sonra ağır çekime girer.</summary>
    public void Event(SnowballController ball, string slowKey, float seconds = 3f)
    {
        if (!Running || !ball) return;
        bool slowMotion = false;
        if (slowKey != null && !slowUsed.Contains(slowKey) && Time.unscaledTime - lastSlow > 30f)
        {
            slowUsed.Add(slowKey);
            lastSlow = Time.unscaledTime;
            slowMotion = true;
        }
        // Ağır çekimsiz olaylarda da her seferinde kamerayı çevirmeyelim: arada bir yeter
        // Ağır çekimsiz olaylarda kamerayı hiç çevirme (gereksiz kesme olmasın)
        if (!slowMotion) return;
        subject = ball;
        Begin(Shot.Orbit, seconds);
        orbitAngle = UnityEngine.Random.Range(0f, 360f);
        if (slowMotion) slowUntil = Time.unscaledTime + 1.1f;
    }

    public void ShowEndCard() => endT = Time.unscaledTime;

    public void ResetShot() => Begin(Shot.Chase, 16f);

    public void StopAll()
    {
        Running = false;
        slowUsed.Clear();
        lastSlow = -100f;
        Time.timeScale = 1f;
        shot = Shot.Chase;
        barsT = 0f;
        endT = -1f;
        if (barTop) { barTop.gameObject.SetActive(false); barBottom.gameObject.SetActive(false); }
        if (endCard) endCard.gameObject.SetActive(false);
    }

    void Begin(Shot s, float seconds)
    {
        shot = s;
        shotStart = Time.unscaledTime;
        shotLen = seconds;
        hasSmooth = false;
        side = UnityEngine.Random.value < 0.5f ? -1f : 1f;
        if (s == Shot.Low) PickLowSpot();
    }

    void LateUpdate()
    {
        UpdateBars();
        if (!Running) return;

        // Yavaş çekim: 1 sn ağır, sonra yumuşakça normale
        float slow = slowUntil - Time.unscaledTime;
        Time.timeScale = slow > 0f ? 0.3f : Mathf.MoveTowards(Time.timeScale, 1f, Time.unscaledDeltaTime * 1.8f);

        var sc = SnowballCamera.Main;
        if (!sc || sc.IntroPlaying || DayiFinale.Playing) return;
        var cam = sc.GetComponent<Camera>();
        if (!cam) return;
        var focus = sc.target;
        if (!focus) return;
        if (shot != Shot.Orbit && subject && subject != focus && shot != Shot.Chase) Begin(Shot.Chase, 14f);
        if (shot != Shot.Orbit) subject = focus;
        if (!subject) subject = focus;

        if (Time.unscaledTime - shotStart > shotLen) NextShot();
        if (shot == Shot.Chase) return; // oyunun kendi takip kamerası

        Vector3 p = subject.transform.position;
        float R = subject.Radius;
        Vector3 fwd = subject.Forward;
        Vector3 right = Vector3.Cross(Vector3.up, fwd);
        Vector3 v = subject.CurrentVelocity; v.y = 0f;
        float t = Time.unscaledTime - shotStart;
        Vector3 goal; Vector3 look = p + Vector3.up * R * 0.3f; float fov;

        switch (shot)
        {
            case Shot.Side:
                goal = p + right * side * (7f + R * 2.5f) + Vector3.up * (1.0f + R) + fwd * (2f - t * 0.6f);
                fov = 36f; break;
            case Shot.Front:
                goal = p + fwd * (6.5f + R * 2.5f) + Vector3.up * (0.8f + R * 0.7f) + right * side * 1.5f;
                look = p + Vector3.up * R * 0.45f;
                fov = 42f; break;
            case Shot.Low:
                goal = lowPos;
                fov = Mathf.Lerp(30f, 52f, Mathf.Clamp01(1f - (lowPos - p).magnitude / 40f));
                if (Vector3.Dot(p - lowPos, fwd) > 12f) NextShot();
                break;
            case Shot.Drone:
                orbitAngle += 9f * Time.unscaledDeltaTime;
                goal = p + Quaternion.Euler(0f, orbitAngle, 0f) * new Vector3(0f, 0f, -12f - R * 3f) + Vector3.up * (24f + R * 4f);
                fov = 50f; break;
            default: // Orbit
                orbitAngle += 38f * Time.unscaledDeltaTime;
                goal = p + Quaternion.Euler(0f, orbitAngle, 0f) * new Vector3(0f, 0f, 4.5f + R * 3f) + Vector3.up * (1.2f + R * 0.9f);
                look = p + Vector3.up * R * 0.4f;
                fov = 40f; break;
        }

        // Kamera ile top arasında duvar varsa bu çekimi bırak
        Vector3 dir = goal - look;
        if (shot != Shot.Drone && Physics.Raycast(look, dir.normalized, out RaycastHit hit, dir.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !hit.collider.transform.IsChildOf(subject.transform))
        {
            if (shot == Shot.Orbit) goal = hit.point - dir.normalized * 0.4f;
            else { Begin(Shot.Chase, 3f); return; }
        }

        if (shot == Shot.Low) smoothPos = goal;
        else
        {
            if (!hasSmooth) { smoothPos = goal; hasSmooth = true; }
            smoothPos = Vector3.Lerp(smoothPos, goal, 1f - Mathf.Exp(-3.5f * Time.unscaledDeltaTime));
        }
        cam.transform.position = smoothPos;
        cam.transform.rotation = Quaternion.LookRotation(look - smoothPos, Vector3.up);
        cam.fieldOfView = fov;
    }

    void NextShot()
    {
        // Ağırlıklı seçim: çoğu zaman oyunun kamerası, araya farklı açılar
        // Sakin kurgu: özel açıdan sonra hep takip kamerasına dön; takipten sonra ara sıra tek bir özel açı
        Shot s;
        if (shot != Shot.Chase) s = Shot.Chase;
        else
        {
            float r = UnityEngine.Random.value;
            s = r < 0.45f ? Shot.Chase : r < 0.70f ? Shot.Side : r < 0.88f ? Shot.Front : Shot.Drone;
        }
        float len = s == Shot.Chase ? UnityEngine.Random.Range(14f, 20f) : UnityEngine.Random.Range(6f, 8f);
        Begin(s, len);
    }

    void PickLowSpot()
    {
        var path = TrackPath.Instance;
        if (!path || !subject || path.points.Length < 2) { shot = Shot.Chase; return; }
        int i = path.Nearest(subject.transform.position, ref hint);
        int j = Mathf.Min(path.points.Length - 1, i + Mathf.CeilToInt((22f + subject.Speed * 1.2f) / path.step));
        float hw = (j < path.widths.Length ? path.widths[j] : 20f) * 0.5f;
        Vector3 basePos = path.points[j] + path.rights[j] * side * Mathf.Max(2f, hw - 3f);
        // Yere otur
        if (Physics.Raycast(basePos + Vector3.up * 20f, Vector3.down, out RaycastHit h, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            basePos = h.point;
        lowPos = basePos + Vector3.up * 0.7f;
    }

    // ---------------- Sinema bantları + kapanış kartı ----------------

    void UpdateBars()
    {
        if (endT < 0f) { if (barTop) { barTop.gameObject.SetActive(false); barBottom.gameObject.SetActive(false); } return; }
        EnsureUi();
        barsT = 0f; // sinema bantları kapalı (oyun arayüzünü örtüyordu); yalnızca kapanış kartı
        float h = 120f * Mathf.SmoothStep(0f, 1f, barsT);
        barTop.sizeDelta = new Vector2(0f, h);
        barBottom.sizeDelta = new Vector2(0f, h);
        barTop.gameObject.SetActive(h > 0.5f);
        barBottom.gameObject.SetActive(h > 0.5f);
        if (endT >= 0f)
        {
            endCard.gameObject.SetActive(true);
            endCard.alpha = Mathf.Clamp01((Time.unscaledTime - endT) / 1.2f);
        }
    }

    void EnsureUi()
    {
        if (barTop) return;
        var go = new GameObject("SinemaBantlari");
        DontDestroyOnLoad(go);
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 4990;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 1f;
        barTop = Bar(go.transform, true);
        barBottom = Bar(go.transform, false);

        var card = new GameObject("KapanisKarti");
        card.transform.SetParent(go.transform, false);
        var cr = card.AddComponent<RectTransform>();
        cr.anchorMin = Vector2.zero; cr.anchorMax = Vector2.one; cr.offsetMin = cr.offsetMax = Vector2.zero;
        endCard = card.AddComponent<CanvasGroup>();
        var bg = card.AddComponent<Image>();
        bg.color = new Color(0.06f, 0.08f, 0.16f, 1f);
        var logo = Resources.Load<Texture2D>("UI/El/Logo");
        if (logo)
        {
            var li = new GameObject("Logo").AddComponent<RawImage>();
            li.transform.SetParent(card.transform, false);
            li.texture = logo;
            var lr = li.rectTransform;
            lr.anchorMin = lr.anchorMax = new Vector2(0.5f, 0.58f);
            lr.sizeDelta = new Vector2(900f, 900f * logo.height / Mathf.Max(1f, logo.width));
        }
        var t = new GameObject("Alt").AddComponent<Text>();
        t.transform.SetParent(card.transform, false);
        var font = Resources.Load<Font>("UI/Baloo2-ExtraBold");
        t.font = font ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.text = "Yuvarlan · büyü · kar at · köyü yık!\nZIRVE GAMES · BetaJam III";
        t.fontSize = 46;
        t.alignment = TextAnchor.MiddleCenter;
        t.color = Color.white;
        var tr = t.rectTransform;
        tr.anchorMin = tr.anchorMax = new Vector2(0.5f, 0.25f);
        tr.sizeDelta = new Vector2(1400f, 160f);
        card.SetActive(false);
    }

    static RectTransform Bar(Transform parent, bool top)
    {
        var img = new GameObject(top ? "Ust" : "Alt").AddComponent<Image>();
        img.transform.SetParent(parent, false);
        img.color = Color.black;
        img.raycastTarget = false;
        var r = img.rectTransform;
        r.anchorMin = new Vector2(0f, top ? 1f : 0f);
        r.anchorMax = new Vector2(1f, top ? 1f : 0f);
        r.pivot = new Vector2(0.5f, top ? 1f : 0f);
        r.sizeDelta = Vector2.zero;
        return r;
    }
}
