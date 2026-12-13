using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Mekanik klipleri: montajda kullanılmak üzere her mekaniği ayrı, kısa ve kurgulanmış bir çekimle gösterir.
/// Toplar doğru yere ışınlanır, rakip doğru mesafeye konur, kamera o mekaniği en iyi gösteren açıya geçer.
/// Her klip başlarken ClipStarted(dosyaAdı), bitince ClipEnded olayı çıkar: Editor'deki kaydedici (Unity Recorder)
/// her klibi ayrı MP4 olarak yazar. Recorder yoksa klipler arasında 1 sn siyah ekran olur (OBS kaydından kesmek kolay).
/// Başlatma: Unity menüsü Kartopu → Mekanik Klipleri, ya da ana menüdeyken Ctrl+F10 (Shift ile alt yazısız).
/// Kendi başına host olur (AI VS gibi 3 rakip ekler), yarışı başlatır, klipleri sırayla çeker, sonunda Noel Dayı finali.
/// </summary>
public class MechanicClips : MonoBehaviour
{
    public static bool Active { get; private set; }
    public static bool ShowCaptions = true;
    /// <summary>Klipler çekilirken yarış kendiliğinden bitmesin (finali klip kendisi başlatır).</summary>
    public static bool HoldRaceEnd { get; private set; }
    /// <summary>Bir klip başladı (dosya adı, ör. "03_Kar_Atma").</summary>
    public static event Action<string> ClipStarted;
    /// <summary>Klip bitti.</summary>
    public static event Action ClipEnded;
    /// <summary>Hepsi bitti.</summary>
    public static event Action Finished;
    /// <summary>Çekilen kliplerin adları ve süreleri (OBS kullananlar için Kayitlar/klipler.txt'ye de yazılır).</summary>
    public static readonly List<string> Log = new List<string>();

    static MechanicClips instance;
    Coroutine run;

    // Sahne
    SnowballNetwork hero;
    readonly List<SnowballNetwork> rivals = new List<SnowballNetwork>();
    readonly Dictionary<SnowballNetwork, Vector2> drive = new Dictionary<SnowballNetwork, Vector2>();
    readonly Dictionary<SnowballNetwork, float> lanes = new Dictionary<SnowballNetwork, float>();
    readonly Dictionary<SnowballNetwork, int> hints = new Dictionary<SnowballNetwork, int>();
    float heroSteerShown, heroThrottleShown;

    // Görsel katman
    Canvas canvas;
    Image fade;
    RectTransform capBox;
    Text capTitle, capText;
    RectTransform phone;
    Image phoneFire, phoneBuff, phoneDot;
    Vector2 fireBase, buffBase;
    float phoneFireAt = -10f, phoneBuffAt = -10f;
    ClipCam cam;
    float clipStart;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (instance) return;
        var go = new GameObject("MechanicClips");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<MechanicClips>();
    }

    public static void Begin(bool captions)
    {
        ShowCaptions = captions;
        if (!instance) Boot();
        if (Active) return;
        instance.run = instance.StartCoroutine(instance.Run());
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (!Active && kb != null && kb.f10Key.wasPressedThisFrame && (kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed))
        {
            var nm = NetworkManager.Singleton;
            if (!nm || !nm.IsListening) Begin(!kb.leftShiftKey.isPressed);
        }
        if (Active) UpdatePhone();
    }

    // ================================================================ Akış

    IEnumerator Run()
    {
        Active = true;
        HoldRaceEnd = true;
        Log.Clear();
        BuildUi();
        SetFade(1f);

        // 1) Host ol + 3 YZ rakip
        var launcher = FindFirstObjectByType<NetworkLauncher>();
        if (!launcher) { Debug.LogWarning("[Klipler] NetworkLauncher yok."); Stop(); yield break; }
        AiMode.Begin(launcher);
        float t0 = Time.time;
        while (SnowballNetwork.All.Count < 4 || !RaceManager.Instance || !RaceManager.Instance.IsSpawned)
        {
            if (Time.time - t0 > 20f) { Debug.LogWarning("[Klipler] Oda kurulamadı."); Stop(); yield break; }
            yield return null;
        }
        yield return new WaitForSeconds(1f);

        // 2) Yarışı başlat, geri sayımı bekle
        var race = RaceManager.Instance;
        race.ServerStartRace();
        while (race.State != RaceState.Yaris) yield return null;
        var sc = SnowballCamera.Main;
        if (sc) sc.StopIntro();

        hero = null;
        rivals.Clear();
        foreach (var n in SnowballNetwork.All)
        {
            if (!n) continue;
            if (n.IsMine) hero = n; else rivals.Add(n);
        }
        if (!hero || rivals.Count < 3) { Debug.LogWarning("[Klipler] Oyuncular hazır değil."); Stop(); yield break; }
        foreach (var n in SnowballNetwork.All)
        {
            var nn = n;
            nn.ScriptDrive = () => drive.TryGetValue(nn, out var v) ? v : new Vector2(0f, -1f);
        }
        cam = SnowballCamera.Main ? SnowballCamera.Main.gameObject.AddComponent<ClipCam>() : null;

        // 3) Klipler
        yield return Clip_Phone();
        yield return Clip_Growth();
        yield return Clip_Throw();
        yield return Clip_Swallow();
        yield return Clip_Buff(BuffType.Turbo, "06_Buff_Turbo", "TURBO", "Kısa süre çok hızlı");
        yield return Clip_Buff(BuffType.KarFirtinasi, "07_Buff_Kar_Firtinasi", "KAR FIRTINASI", "3 saniye iki kat hızlı büyü");
        yield return Clip_Buff(BuffType.SinirsizKar, "08_Buff_Sinirsiz_Kar", "SINIRSIZ KAR", "5 saniye kar atmak seni küçültmez");
        yield return Clip_Buff(BuffType.BuzZirhi, "09_Buff_Buz_Zirhi", "BUZ ZIRHI", "Bir sonraki isabeti emer");
        yield return Clip_Buff(BuffType.GudumluKartopu, "10_Buff_Gudumlu_Kartopu", "GÜDÜMLÜ KARTOPU", "Öndeki rakibe kendisi kilitlenir");
        yield return Clip_Buff(BuffType.BuzMayini, "11_Buff_Buz_Mayini", "BUZ MAYINI", "Arkana bırak, üstünden geçen kayar");
        yield return Clip_Buff(BuffType.CigDalgasi, "12_Buff_Cig_Dalgasi", "ÇIĞ DALGASI", "Birincinin üstüne çığ salar");
        yield return Clip_IceWall(true);
        yield return Clip_IceWall(false);
        yield return Clip_SizeGate();
        yield return Clip_Pendulum();
        yield return Clip_Village();
        yield return Clip_Finale();

        WriteLog();
        Stop();
    }

    void Stop()
    {
        Active = false;
        HoldRaceEnd = false;
        foreach (var n in SnowballNetwork.All) if (n) { n.ScriptDrive = null; n.ScriptFree = false; }
        if (hero && hero.Ball) hero.Ball.growthMultiplier = 1f;
        if (cam) Destroy(cam);
        if (canvas) Destroy(canvas.gameObject);
        Finished?.Invoke();
    }

    // ================================================================ Klipler

    IEnumerator Clip_Phone()
    {
        float d = FreeSpot(0, 70f);
        yield return Setup(() =>
        {
            Place(hero, d, 0f, 1.2f, 12f);
            ParkRivals();
            hero.Ball.growthMultiplier = 0f;
            cam.Chase(hero.Ball, 1.25f);
            ShowPhone(true, true);
        });
        yield return Record("01_Telefon_Kumanda", "TELEFON KUMANDA", "Telefonu direksiyon gibi eğ: sağa sola dön, öne eğ hızlan", 7f, t =>
        {
            float s = Mathf.Sin(t * 2.6f) * 0.85f;
            Drive(hero, new Vector2(s, 0.9f));
            if (Mathf.Abs(t - 5f) < 0.02f) PressFire();
        });
        hero.Ball.growthMultiplier = 1f;
        ShowPhone(false, false);
    }

    IEnumerator Clip_Growth()
    {
        float d = FreeSpot(1, 70f);
        yield return Setup(() =>
        {
            Place(hero, d, 0f, 0.85f, 10f);
            ParkRivals();
            hero.Ball.growthMultiplier = 9f;   // klipte büyüme görünür hızda olsun
            cam.Side(hero.Ball, 1f, 7f, 1.2f);
        });
        yield return Record("02_Buyume", "KAR TOPLA, BÜYÜ", "Yuvarlandıkça kar toplarsın; büyüdükçe topun süslenir", 7f, t =>
        {
            LaneDrive(hero, 0f, 0.95f);
        });
        hero.Ball.growthMultiplier = 1f;
    }

    IEnumerator Clip_Throw()
    {
        float d = FreeSpot(2, 70f);
        var rival = rivals[0];
        yield return Setup(() =>
        {
            Place(hero, d, 0f, 1.5f, 12f);
            Place(rival, d + 17f, 0f, 1.3f, 9f);
            ParkRivals(rival);
            hero.Ball.growthMultiplier = 0f;
            cam.Behind(hero.Ball, 6.5f, 2.4f);
            ShowPhone(true, false);
        });
        bool f1 = false, f2 = false;
        yield return Record("03_Kar_Atma", "KAR AT!", "Öndekini vur, yavaşlat — ama atmak topunu biraz küçültür", 6.5f, t =>
        {
            LaneDrive(hero, 0f, 0.85f);
            LaneDrive(rival, 0f, 0.55f);
            if (!f1 && t > 1.2f) { f1 = true; Fire(hero); }
            if (!f2 && t > 3.3f) { f2 = true; Fire(hero); }
        });
        hero.Ball.growthMultiplier = 1f;
        ShowPhone(false, false);
    }

    IEnumerator Clip_Swallow()
    {
        float d = FreeSpot(3, 110f);
        var rival = rivals[1];
        yield return Setup(() =>
        {
            // Küçük top önde gidiyor; büyük top arkadan yetişip onu yutuyor, sonra içinde taşıyarak devam ediyor
            Place(hero, d, 0f, 2.5f, 13f);
            Place(rival, d + 24f, 0f, 0.9f, 6f);
            ParkRivals(rival);
            hero.Ball.growthMultiplier = 0f;
            cam.Side(hero.Ball, -1f, 12f, 3.2f);
        });
        var rs = rival.GetComponent<SnowballSwallow>();
        float swallowedAt = -1f, escapedAt = -1f;
        yield return Record("04_Yutma", "YUTMA!", "Büyük top küçüğü arkadan yakalar, yutar ve karını emer — telefonu salla, kurtul!", 15f, t =>
        {
            LaneDrive(hero, 0f, 1f);
            bool captive = rs && rs.IsCaptive;
            if (!captive) LaneDrive(rival, 0f, swallowedAt < 0f ? 0.35f : 0.8f);
            if (captive && swallowedAt < 0f)
            {
                swallowedAt = t;
                cam.Side(hero.Ball, -1f, 8f, 2.4f);   // yutma anı: daha yakın
            }
            if (!captive && swallowedAt >= 0f && escapedAt < 0f) escapedAt = t;
            // Yutamadıysa (rakip kaçtı / yetişemedi) rakibi yutanın önüne al
            if (swallowedAt < 0f && t > 7f)
            {
                Vector3 p = hero.transform.position + hero.Ball.Forward * (hero.Ball.Radius + 1.4f);
                rival.ServerPlace(p, hero.Ball.Heading, 0.9f, 3f);
            }
        }, () => escapedAt >= 0f && Time.time - clipStart - escapedAt > 2f);
        hero.Ball.growthMultiplier = 1f;
    }

    IEnumerator Clip_Buff(BuffType type, string file, string title, string line)
    {
        float d = FreeSpot(4 + (int)type, 80f);
        var r0 = rivals[0];
        var r1 = rivals[1];
        float heroSize = 1.5f, useAt = 1.2f, dur = 6.5f;
        Action<float> extra = null;

        yield return Setup(() =>
        {
            ParkRivals();
            hero.Ball.growthMultiplier = type == BuffType.KarFirtinasi ? 3f : 0f;
            switch (type)
            {
                case BuffType.Turbo:
                    Place(hero, d, 0f, 1.3f, 9f);
                    cam.Side(hero.Ball, 1f, 8f, 1.3f);
                    dur = 5.5f;
                    break;
                case BuffType.KarFirtinasi:
                    Place(hero, d, 0f, 1.0f, 10f);
                    cam.Side(hero.Ball, -1f, 7f, 1.6f);
                    dur = 6f;
                    break;
                case BuffType.SinirsizKar:
                    Place(hero, d, 0f, heroSize, 12f);
                    Place(r0, d + 18f, 0f, 1.3f, 9f);
                    cam.Behind(hero.Ball, 6.5f, 2.4f);
                    useAt = 0.6f;
                    float[] shots = { 1.2f, 2.8f, 4.4f };
                    int k = 0;
                    extra = t => { LaneDrive(r0, 0f, 0.5f); if (k < shots.Length && t > shots[k]) { k++; Fire(hero); } };
                    dur = 6.5f;
                    break;
                case BuffType.BuzZirhi:
                    Place(hero, d + 14f, 0f, heroSize, 9f);
                    Place(r0, d, 0f, 1.4f, 12f);
                    cam.Rear(hero.Ball, 9f, 2.6f);
                    useAt = 0.6f;
                    bool fired = false;
                    extra = t => { LaneDrive(r0, 0f, 0.8f); if (!fired && t > 1.6f) { fired = true; Fire(r0); } };
                    dur = 6f;
                    break;
                case BuffType.GudumluKartopu:
                    Place(hero, d, 0f, heroSize, 12f);
                    Place(r0, d + 26f, 3.5f, 1.3f, 9f);
                    cam.Behind(hero.Ball, 7.5f, 3.4f);
                    useAt = 1.0f;
                    extra = t => LaneDrive(r0, 3.5f, 0.55f);
                    dur = 6f;
                    break;
                case BuffType.BuzMayini:
                    Place(hero, d + 9f, 0f, heroSize, 10f);
                    Place(r0, d, 0f, 1.3f, 13f);
                    cam.Rear(hero.Ball, 12f, 3.2f);
                    useAt = 0.5f;
                    extra = t => LaneDrive(r0, 0f, 1f);
                    dur = 6f;
                    break;
                case BuffType.CigDalgasi:
                    Place(hero, d, 0f, heroSize, 11f);
                    Place(r0, d + 22f, -2.5f, 1.3f, 11f);
                    Place(r1, d + 34f, 2.5f, 1.3f, 11f);
                    ParkRivals(r0, r1);
                    cam.Behind(hero.Ball, 11f, 6f);
                    useAt = 1.0f;
                    extra = t => { LaneDrive(r0, -2.5f, 0.7f); LaneDrive(r1, 2.5f, 0.7f); };
                    dur = 7f;
                    break;
            }
            if (type == BuffType.SinirsizKar || type == BuffType.BuzZirhi || type == BuffType.GudumluKartopu || type == BuffType.BuzMayini)
                ParkRivals(r0);
            var bf = hero.GetComponent<SnowballBuffs>();
            if (bf) bf.ServerGive(type);
        });

        bool used = false;
        yield return Record(file, "BUFF: " + title, line, dur, t =>
        {
            LaneDrive(hero, 0f, type == BuffType.Turbo ? 0.7f : 0.85f);
            extra?.Invoke(t);
            if (!used && t > useAt) { used = true; hero.ServerUseBuffNow(); phoneBuffAt = Time.time; }
        });
        hero.Ball.growthMultiplier = 1f;
    }

    IEnumerator Clip_IceWall(bool big)
    {
        var path = TrackPath.Instance;
        Obstacle wall = null;
        float wallD = float.MaxValue;
        int h = 0;
        foreach (var o in Obstacle.All)
        {
            if (!o || o.type != ObstacleType.BuzDuvar) continue;
            float dd = path.Nearest(o.transform.position, ref h) * path.step;
            if (dd < wallD) { wallD = dd; wall = o; }
        }
        if (!wall) yield break;
        Obstacle.ResetAll();
        int wi = path.Nearest(wall.transform.position, ref h);
        float lat = Vector3.Dot(wall.transform.position - path.points[wi], path.rights[wi]);
        yield return Setup(() =>
        {
            ParkRivals();
            hero.Ball.growthMultiplier = 0f;
            Place(hero, wallD - 32f, lat, big ? 2.9f : 0.95f, big ? 16f : 11f);
            if (big)
            {
                Vector3 fwd = Quaternion.Euler(0f, path.yaws[wi], 0f) * Vector3.forward;
                cam.Fixed(hero.Ball, wall.transform.position + fwd * 14f + path.rights[wi] * 5f + Vector3.up * 3f);
            }
            else cam.Behind(hero.Ball, 7f, 4f);
        });
        yield return Record(big ? "13_Buz_Kalesi_Kirma" : "14_Buz_Kalesi_Kucuk_Top",
            "BUZ KALESİ", big ? "Dev top buz duvarını parçalayıp geçer" : "Küçük top duvardan seker, aradaki kapıdan geçer",
            big ? 4.5f : 6f, t => LaneDrive(hero, lat, 1f));
        hero.Ball.growthMultiplier = 1f;
    }

    IEnumerator Clip_SizeGate()
    {
        var path = TrackPath.Instance;
        SizeGate gate = null;
        foreach (var g in FindObjectsByType<SizeGate>(FindObjectsSortMode.None)) if (g.entrance) { gate = g; break; }
        if (!gate) yield break;
        int h = 0;
        int gi = path.Nearest(gate.transform.position, ref h);
        float gd = gi * path.step;
        float tunnelLane = Vector3.Dot(gate.transform.position - path.points[gi], path.rights[gi]);
        // Üst yol tünelin karşı tarafında (kapı büyük topu o yöne savurur)
        float deckSide = Mathf.Sign(Vector3.Dot(gate.redirect, path.rights[gi]));
        if (deckSide == 0f) deckSide = -Mathf.Sign(tunnelLane);
        float hw = (gi < path.widths.Length ? path.widths[gi] : 20f) * 0.5f;
        float deckLane = deckSide * hw * 0.5f;
        var small = rivals[2];
        bool bonked = false;
        yield return Setup(() =>
        {
            ParkRivals(small);
            hero.Ball.growthMultiplier = 0f;
            small.Ball.growthMultiplier = 0f;
            Place(small, gd - 22f, tunnelLane, Mathf.Min(0.9f, gate.maxSize - 0.5f), 12f);   // küçük top önde, tünele girer
            Place(hero, gd - 34f, tunnelLane, Mathf.Clamp(gate.maxSize + 0.35f, 2f, 3f), 13f);     // büyük top arkadan tünele dalmaya çalışır
            cam.Behind(hero.Ball, 11f, 6.5f);
        });
        yield return Record("15_Alcak_Tunel", "ALÇAK TÜNEL", "Küçük top tünelden geçer; büyük top sığmaz, tavana çarpıp üst yola savrulur", 7.5f, t =>
        {
            LaneDrive(small, tunnelLane, 1f);
            float along = path.Nearest(hero.transform.position, ref h) * path.step;
            // Kapıya çarpana kadar tünele yönel, çarpınca (ya da kapıyı geçince) üst yola
            if (!bonked && along > gd - 9f) bonked = true;
            if (!bonked) LaneDrive(hero, tunnelLane, 1f);
            else if (along < gd - 3f) Drive(hero, new Vector2(0f, 1f));   // savrulmayı bozma
            else LaneDrive(hero, deckLane, 1f);
        });
        hero.Ball.growthMultiplier = 1f;
        small.Ball.growthMultiplier = 1f;
    }

    IEnumerator Clip_Pendulum()
    {
        var path = TrackPath.Instance;
        var pend = FindFirstObjectByType<Pendulum>();
        if (!pend) yield break;
        int h = 0;
        int pi = path.Nearest(pend.transform.position, ref h);
        float lat = Vector3.Dot(pend.transform.position - path.points[pi], path.rights[pi]);
        yield return Setup(() =>
        {
            ParkRivals();
            hero.Ball.growthMultiplier = 0f;
            Place(hero, pi * path.step - 34f, lat, 1.3f, 11f);
            cam.Behind(hero.Ball, 9f, 5.5f);   // arkadan-yukarıdan: sarkaçların yolu kesişi net görünür
        });
        yield return Record("16_Sarkaclar", "SARKAÇLAR", "Zamanlamayı tuttur — çarparsan savrulursun", 7f, t => LaneDrive(hero, lat, 0.9f));
        hero.Ball.growthMultiplier = 1f;
    }

    IEnumerator Clip_Village()
    {
        var path = TrackPath.Instance;
        var line = FinishLine.Instance;
        var village = VillageField.Instance;
        if (!line || !village || village.items.Length == 0) yield break;
        int h = 0;
        int fi = path.Nearest(line.transform.position, ref h);
        float fd = fi * path.step;
        Vector3 fwd = line.direction; fwd.y = 0f; fwd.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, fwd);

        // Köye DÜMDÜZ girecek: bitişte hangi şeritten ve hangi açıyla girerse en çok binanın üstünden geçeceğini bul
        const float ballSize = 3f;
        float bestLane = 0f, bestYaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
        int bestCount = -1;
        float half = (fi < path.widths.Length ? path.widths[fi] : 20f) * 0.5f - 2f;
        float baseYaw = bestYaw;
        for (float off = -22f; off <= 22f; off += 2f)
        {
            Vector3 dir = Quaternion.Euler(0f, baseYaw + off, 0f) * Vector3.forward;
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            for (float lane = -half; lane <= half; lane += 1f)
            {
                Vector3 o = path.points[fi] + path.rights[fi] * lane;
                int c = 0;
                foreach (var it in village.items)
                {
                    if (!it.t) continue;
                    Vector3 v = it.t.position - o; v.y = 0f;
                    float along = Vector3.Dot(v, dir);
                    if (along < 0f || along > 140f) continue;
                    if (Mathf.Abs(Vector3.Dot(v, side)) < ballSize * 0.5f + it.radius * 0.8f) c++;
                }
                // eşitlikte düz gideni tercih et
                if (c > bestCount || (c == bestCount && Mathf.Abs(off) < Mathf.Abs(Mathf.DeltaAngle(baseYaw, bestYaw))))
                { bestCount = c; bestLane = lane; bestYaw = baseYaw + off; }
            }
        }
        Vector3 lineDir = Quaternion.Euler(0f, bestYaw, 0f) * Vector3.forward;
        Vector3 entry = path.points[fi] + path.rights[fi] * bestLane;
        Debug.Log("[Klipler] Köy çizgisi: şerit " + bestLane.ToString("0") + " m, açı " + Mathf.DeltaAngle(baseYaw, bestYaw).ToString("0") + "°, yolda " + bestCount + " bina");

        // Kombo zinciri kopmasın: klip boyunca köy biraz daha az yavaşlatsın, kombo aralığı biraz uzasın
        float keepWindow = village.comboWindow, keepLoss = village.speedLossPerMass, keepSlow = village.slowPerMass, keepErode = village.erodePerMass;
        village.comboWindow = Mathf.Max(keepWindow, 1.6f);
        village.speedLossPerMass = keepLoss * 0.35f;
        village.slowPerMass = keepSlow * 0.35f;
        village.erodePerMass = keepErode * 0.3f;

        int maxCombo = 0;
        float comboDropAt = -1f;
        Action<SnowballController, Vector3, int, int> onSmash = (b, p, pts, combo) =>
        {
            if (b == hero.Ball) maxCombo = Mathf.Max(maxCombo, combo);
        };
        VillageField.Smashed += onSmash;

        yield return Setup(() =>
        {
            ParkRivals();
            hero.ScriptFree = true;              // köyde otomatik pilot yok: evden eve senaryo sürer
            hero.Ball.growthMultiplier = 0f;
            Vector3 start = entry - lineDir * 16f;
            start.y = GroundY(start, entry.y) + ballSize * 0.5f + 0.05f;
            hero.ServerPlace(start, bestYaw, ballSize, 17f);
            drive[hero] = new Vector2(0f, 1f);
            cam.Behind(hero.Ball, 12f, 6.5f);
        });
        yield return Record("17_Koy_Yikimi_Kombo", "KÖYÜ YIK!", "Bitişten sonra köye dal: her ev puan, art arda yıkım = KOMBO", 20f, t =>
        {
            // Dümdüz: sadece seçilen açıyı koru (çarpınca sapmasın), direksiyon yok
            float steer = Mathf.Clamp(Mathf.DeltaAngle(hero.Ball.Heading, bestYaw) / 10f, -1f, 1f);
            Drive(hero, new Vector2(steer, 1f));
            if (maxCombo >= 10 && comboDropAt < 0f && village.ComboOf(hero.Ball) == 0) comboDropAt = t;
        }, () => (comboDropAt >= 0f && Time.time - clipStart - comboDropAt > 1.5f) || (Time.time - clipStart > 6f && hero.Ball.Speed < 1.5f));

        VillageField.Smashed -= onSmash;
        village.comboWindow = keepWindow;
        village.speedLossPerMass = keepLoss;
        village.slowPerMass = keepSlow;
        village.erodePerMass = keepErode;
        hero.ScriptFree = false;
        Debug.Log("[Klipler] Köy klibinde en yüksek kombo: x" + maxCombo);
    }

    IEnumerator Clip_Finale()
    {
        var race = RaceManager.Instance;
        if (!race) yield break;
        cam.Chase(hero.Ball, 1f);
        ClipStarted?.Invoke("18_Noel_Dayi_Finali");
        clipStart = Time.time;
        race.ServerEndNow();
        float t0 = Time.time;
        while (!DayiFinale.Playing && Time.time - t0 < 3f) yield return null;
        while (DayiFinale.Playing) yield return null;
        yield return new WaitForSeconds(4f); // liderlik tablosu biraz görünsün
        ClipEnded?.Invoke();
        Log.Add("18_Noel_Dayi_Finali  " + (Time.time - clipStart).ToString("0.0") + " sn");
    }

    // ================================================================ Klip iskeleti

    /// <summary>Siyah ekran altında sahneyi kur, fizik otursun.</summary>
    IEnumerator Setup(Action build)
    {
        yield return FadeTo(1f, 0.25f);
        HideCaption();
        drive.Clear();
        build();
        if (SnowballCamera.Main && cam && cam.Subject) SnowballCamera.Main.SetTarget(cam.Subject);
        yield return new WaitForSeconds(0.6f);
        if (cam) cam.Snap();
    }

    /// <summary>Klibi çek: kayıt başlar, sahne oynar, kayıt biter.</summary>
    IEnumerator Record(string file, string title, string line, float seconds, Action<float> step, Func<bool> doneEarly = null)
    {
        ClipStarted?.Invoke(file);
        clipStart = Time.time;
        StartCoroutine(FadeTo(0f, 0.3f));
        Caption(title, line, seconds - 0.6f);
        while (true)
        {
            float t = Time.time - clipStart;
            if (t >= seconds || (doneEarly != null && doneEarly())) break;
            step(t);
            yield return new WaitForFixedUpdate();
        }
        HideCaption();
        ClipEnded?.Invoke();
        Log.Add(file + "  " + (Time.time - clipStart).ToString("0.0") + " sn");
        yield return FadeTo(1f, 0.25f);
        yield return new WaitForSeconds(0.75f);   // OBS kaydı için kliplerin arası siyah
    }

    // ================================================================ Sahne yardımcıları

    void Drive(SnowballNetwork n, Vector2 v)
    {
        if (!n) return;
        drive[n] = v;
        if (n == hero) { heroSteerShown = v.x; heroThrottleShown = v.y; }
    }

    /// <summary>Pistin bu şeridinde (m, sağ +) ilerle.</summary>
    void LaneDrive(SnowballNetwork n, float lane, float throttle)
    {
        var path = TrackPath.Instance;
        if (!n || !path) return;
        var b = n.Ball;
        hints.TryGetValue(n, out int h);
        int i = path.Nearest(b.transform.position, ref h);
        hints[n] = h;
        int j = Mathf.Min(path.points.Length - 1, i + Mathf.CeilToInt((8f + b.Speed * 0.6f) / Mathf.Max(0.5f, path.step)));
        Vector3 target = path.points[j] + path.rights[j] * lane;
        Vector3 to = target - b.transform.position;
        to.y = 0f;
        float desired = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
        float steer = Mathf.Clamp(Mathf.DeltaAngle(b.Heading, desired) / 18f, -1f, 1f);
        Drive(n, new Vector2(steer, throttle));
    }

    void Fire(SnowballNetwork n)
    {
        if (!n) return;
        n.ServerFireNow();
        if (n == hero) phoneFireAt = Time.time;
    }

    void PressFire() => phoneFireAt = Time.time;

    /// <summary>Bu noktadaki zeminin yüksekliği (toplar hariç).</summary>
    static float GroundY(Vector3 p, float fallback)
    {
        float y = fallback, best = float.MaxValue;
        foreach (var hit in Physics.RaycastAll(p + Vector3.up * 12f, Vector3.down, 40f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.GetComponentInParent<SnowballController>()) continue;
            if (hit.normal.y < 0.5f) continue;
            float dy = Mathf.Abs(hit.point.y - fallback);
            if (dy < best) { best = dy; y = hit.point.y; }
        }
        return y;
    }

    /// <summary>Topu pistte (başlangıçtan metre, şerit m) verilen boy ve hızla yerleştir.</summary>
    void Place(SnowballNetwork n, float dist, float lane, float size, float speed)
    {
        var path = TrackPath.Instance;
        if (!n || !path) return;
        int i = Mathf.Clamp(Mathf.RoundToInt(dist / path.step), 0, path.points.Length - 1);
        Vector3 p = path.points[i] + path.rights[i] * lane;
        float groundY = p.y;
        var hits = Physics.RaycastAll(p + Vector3.up * 8f, Vector3.down, 30f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        foreach (var hit in hits)
        {
            if (hit.collider.GetComponentInParent<SnowballController>()) continue;
            if (hit.normal.y < 0.5f) continue;
            float dy = Mathf.Abs(hit.point.y - p.y);
            if (dy < best) { best = dy; groundY = hit.point.y; }
        }
        p.y = groundY + size * 0.5f + 0.05f;
        n.ServerPlace(p, path.yaws[i], size, speed);
        lanes[n] = lane;
        hints[n] = i;
        drive[n] = new Vector2(0f, 0.6f);
    }

    /// <summary>Kullanılmayan rakipleri başlangıçta frenle beklet (kadrajın dışında).</summary>
    void ParkRivals(params SnowballNetwork[] keep)
    {
        int k = 0;
        foreach (var r in rivals)
        {
            if (Array.IndexOf(keep, r) >= 0) continue;
            int slot = Mathf.Max(0, r.Slot);
            r.ServerPlace(PlayerSlots.SpawnPosition(slot), PlayerSlots.SpawnRotation.eulerAngles.y, 1f, 0f);
            drive[r] = new Vector2(0f, -1f);
            k++;
        }
    }

    /// <summary>Önünde 'length' metre boyunca engel/kutu olmayan bir pist noktası (n: kaçıncı uygun yer).</summary>
    float FreeSpot(int n, float length)
    {
        var path = TrackPath.Instance;
        var line = FinishLine.Instance;
        int h = 0;
        float end = line ? path.Nearest(line.transform.position, ref h) * path.step - 60f : path.Length - 60f;
        var marks = new List<float>();
        foreach (var o in Obstacle.All) if (o) marks.Add(path.Nearest(o.transform.position, ref h) * path.step);
        foreach (var b in FindObjectsByType<BuffBox>(FindObjectsSortMode.None)) marks.Add(path.Nearest(b.transform.position, ref h) * path.step);
        foreach (var g in FindObjectsByType<SizeGate>(FindObjectsSortMode.None)) marks.Add(path.Nearest(g.transform.position, ref h) * path.step);
        foreach (var p in FindObjectsByType<Pendulum>(FindObjectsSortMode.None)) marks.Add(path.Nearest(p.transform.position, ref h) * path.step);
        foreach (var s in FindObjectsByType<SlalomGate>(FindObjectsSortMode.None)) marks.Add(path.Nearest(s.transform.position, ref h) * path.step);

        var spots = new List<float>();
        for (float len = length; len >= 30f && spots.Count == 0; len -= 15f)
            for (float d = 50f; d + len < end; d += 10f)
            {
                bool free = true;
                foreach (float m in marks) if (m > d - 8f && m < d + len) { free = false; break; }
                if (free) { spots.Add(d); d += len; }
            }
        if (spots.Count == 0) return 60f + n * 40f;
        return spots[n % spots.Count];
    }

    void WriteLog()
    {
        try
        {
            System.IO.Directory.CreateDirectory("Kayitlar");
            System.IO.File.WriteAllLines(System.IO.Path.Combine("Kayitlar", "klipler.txt"), Log);
        }
        catch { /* yazılamazsa önemli değil */ }
    }

    // ================================================================ Görsel katman

    void BuildUi()
    {
        if (canvas) return;
        var go = new GameObject("KlipKatmani", typeof(RectTransform));
        go.transform.SetParent(transform, false);
        canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 6000;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        var root = (RectTransform)go.transform;

        // Alt yazı
        var box = KisUI.Panel(root, "AltYazi", new Color(0.10f, 0.14f, 0.26f, 0.86f), 26f);
        capBox = box.rectTransform;
        KisUI.Place(capBox, KisUI.BottomLeft, 60f, 70f, 1060f, 128f);
        box.gameObject.AddComponent<CanvasGroup>();
        var strip = KisUI.Panel(capBox, "Serit", KisUI.Gold, 6f);
        KisUI.Place(strip.rectTransform, KisUI.TopLeft, 18f, 18f, 12f, 92f);
        capTitle = KisUI.Label(capBox, "Baslik", "", 48, KisUI.Gold, TextAnchor.MiddleLeft);
        KisUI.Place(capTitle.rectTransform, KisUI.TopLeft, 48f, 10f, 1000f, 60f);
        capText = KisUI.Label(capBox, "Metin", "", 30, Color.white, TextAnchor.MiddleLeft);
        KisUI.Place(capText.rectTransform, KisUI.TopLeft, 48f, 70f, 1000f, 46f);
        capBox.gameObject.SetActive(false);

        BuildPhone(root);

        // Siyah perde (kliplerin arası)
        var f = new GameObject("Perde", typeof(RectTransform));
        f.transform.SetParent(root, false);
        KisUI.Stretch((RectTransform)f.transform);
        fade = f.AddComponent<Image>();
        fade.color = Color.black;
        fade.raycastTarget = false;
    }

    void BuildPhone(RectTransform root)
    {
        // Gerçek kumanda sayfasıyla aynı düzen (yan çevrilmiş telefon):
        // solda BUFF (yeşil hediye paketi), ortada kar küresi denge göstergesi, sağda KAR AT (kırmızı kartopu düğmesi)
        var body = KisUI.Panel(root, "Telefon", KisUI.Hex("1B2236"), 46f, false);
        phone = body.rectTransform;
        KisUI.Place(phone, KisUI.BottomRight, 70f, 70f, 620f, 310f);
        phone.pivot = new Vector2(0.5f, 0.5f);                       // ortasından eğilsin
        phone.anchoredPosition = new Vector2(-70f - 310f, 70f + 155f);
        var screen = KisUI.Panel(phone, "Ekran", KisUI.Hex("CFE0F5"), 30f, false);
        KisUI.Place(screen.rectTransform, KisUI.TopLeft, 22f, 20f, 576f, 270f);
        var st = screen.rectTransform;
        Color navy = KisUI.Hex("23345C"), pine = KisUI.Hex("2F6B4F"), gold = KisUI.Hex("F2B950"),
              berry = KisUI.Hex("D94A4A"), snow = KisUI.Hex("F7FAFF");

        // ---- Sol: BUFF ----
        phoneBuff = KisUI.Panel(st, "Buff", pine, 30f, false);
        KisUI.Place(phoneBuff.rectTransform, KisUI.TopLeft, 14f, 34f, 168f, 214f);
        var br = phoneBuff.rectTransform;
        var vBand = KisUI.Panel(br, "SeritDikey", gold, 2f, false);
        KisUI.Place(vBand.rectTransform, KisUI.TopCenter, 0f, 0f, 22f, 214f);
        var hBand = KisUI.Panel(br, "SeritYatay", gold, 2f, false);
        KisUI.Place(hBand.rectTransform, KisUI.Center, 0f, 0f, 168f, 22f);
        hBand.rectTransform.anchoredPosition = Vector2.zero;
        foreach (float sx in new[] { -1f, 1f })   // fiyonk
        {
            var bow = KisUI.Disc(br, "Fiyonk", gold);
            KisUI.Place(bow.rectTransform, KisUI.TopCenter, sx * 20f, -16f, 40f, 28f);
        }
        var knot = KisUI.Disc(br, "Dugum", gold);
        KisUI.Place(knot.rectTransform, KisUI.TopCenter, 0f, -10f, 18f, 18f);
        var pill = KisUI.Panel(br, "Etiket", snow, 16f, false);
        KisUI.Place(pill.rectTransform, KisUI.Center, 0f, 0f, 120f, 46f);
        pill.rectTransform.anchoredPosition = Vector2.zero;
        var bl = KisUI.Label(pill.rectTransform, "Yazi", "BUFF", 30, pine, TextAnchor.MiddleCenter);
        KisUI.Stretch(bl.rectTransform);

        // ---- Sağ: KAR AT ----
        phoneFire = KisUI.Panel(st, "KarAt", berry, 30f, false);
        KisUI.Place(phoneFire.rectTransform, KisUI.TopRight, 14f, 34f, 168f, 214f);
        var fr = phoneFire.rectTransform;
        var ball = KisUI.Disc(fr, "Kartopu", snow);
        KisUI.Place(ball.rectTransform, KisUI.TopCenter, 0f, 34f, 78f, 78f);
        var shine = KisUI.Disc(ball.rectTransform, "Parlama", Color.white);
        KisUI.Place(shine.rectTransform, KisUI.TopLeft, 16f, 14f, 22f, 22f);
        var fl = KisUI.Label(fr, "Yazi", "KAR AT", 30, Color.white, TextAnchor.MiddleCenter);
        KisUI.Place(fl.rectTransform, KisUI.BottomCenter, 0f, 34f, 168f, 44f);

        // ---- Orta: kar küresi (eğimi gösteren denge göstergesi) ----
        var dial = KisUI.Disc(st, "KarKuresi", KisUI.Hex("E6EFFA"));
        KisUI.Place(dial.rectTransform, KisUI.TopCenter, 0f, 22f, 140f, 140f);
        var dr = dial.rectTransform;
        var ring = dial.gameObject.AddComponent<Outline>();
        ring.effectColor = new Color(1f, 1f, 1f, 0.8f);
        ring.effectDistance = new Vector2(4f, -4f);
        var vLine = KisUI.Panel(dr, "Dikey", new Color(0.36f, 0.44f, 0.59f, 0.3f), 1f, false);
        KisUI.Place(vLine.rectTransform, KisUI.Center, 0f, 0f, 3f, 118f);
        vLine.rectTransform.anchoredPosition = Vector2.zero;
        var hLine = KisUI.Panel(dr, "Yatay", new Color(0.36f, 0.44f, 0.59f, 0.3f), 1f, false);
        KisUI.Place(hLine.rectTransform, KisUI.Center, 0f, 0f, 118f, 3f);
        hLine.rectTransform.anchoredPosition = Vector2.zero;
        phoneDot = KisUI.Disc(dr, "Nokta", snow);
        KisUI.Place(phoneDot.rectTransform, KisUI.Center, 0f, 0f, 30f, 30f);
        phoneDot.rectTransform.anchoredPosition = Vector2.zero;
        var dotShadow = phoneDot.gameObject.AddComponent<Shadow>();
        dotShadow.effectColor = new Color(0.14f, 0.2f, 0.36f, 0.3f);
        dotShadow.effectDistance = new Vector2(0f, -3f);
        var baseBar = KisUI.Panel(st, "Kaide", KisUI.Hex("A33A38"), 12f, false);
        KisUI.Place(baseBar.rectTransform, KisUI.TopCenter, 0f, 156f, 120f, 38f);
        var bt = KisUI.Label(baseBar.rectTransform, "Yazi", "EĞ · DÖN", 17, KisUI.Hex("FFE3B0"), TextAnchor.MiddleCenter);
        KisUI.Stretch(bt.rectTransform);
        var state = KisUI.Label(st, "Durum", "Bağlı", 20, navy, TextAnchor.MiddleCenter);
        KisUI.Place(state.rectTransform, KisUI.TopCenter, 0f, 204f, 180f, 30f);

        fireBase = phoneFire.rectTransform.anchoredPosition;
        buffBase = phoneBuff.rectTransform.anchoredPosition;
        phone.gameObject.SetActive(false);
    }

    bool phoneBig;

    void ShowPhone(bool on, bool big)
    {
        if (!phone) return;
        phone.gameObject.SetActive(on);
        phoneBig = big;
        phone.localScale = Vector3.one * (big ? 1.15f : 0.8f);
    }

    void UpdatePhone()
    {
        if (!phone || !phone.gameObject.activeSelf) return;
        // Telefon direksiyon gibi eğilir
        float target = -heroSteerShown * 28f;
        float z = Mathf.LerpAngle(phone.localEulerAngles.z, target, 1f - Mathf.Exp(-10f * Time.deltaTime));
        phone.localEulerAngles = new Vector3(0f, 0f, z);
        float s = phoneBig ? 1.15f : 0.8f;
        phone.localScale = Vector3.one * s;
        Press(phoneFire, phoneFireAt, fireBase);
        Press(phoneBuff, phoneBuffAt, buffBase);
        // Kar küresindeki nokta telefonun eğimini gösterir (sağa eğ → sağa, öne eğ → yukarı)
        if (phoneDot)
        {
            Vector2 goal = new Vector2(heroSteerShown * 46f, heroThrottleShown * 34f);
            var dr = phoneDot.rectTransform;
            dr.anchoredPosition = Vector2.Lerp(dr.anchoredPosition, goal, 1f - Mathf.Exp(-12f * Time.deltaTime));
        }
    }

    static void Press(Image img, float at, Vector2 basePos)
    {
        if (!img) return;
        float k = Mathf.Clamp01(1f - (Time.time - at) / 0.3f);
        img.rectTransform.anchoredPosition = basePos + Vector2.down * 9f * k;   // düğme aşağı basılır
        img.rectTransform.localScale = Vector3.one * (1f - 0.05f * k);
    }

    void Caption(string title, string text, float seconds)
    {
        if (!ShowCaptions || !capBox) return;
        capTitle.text = title;
        capText.text = text;
        capBox.gameObject.SetActive(true);
        StartCoroutine(CaptionLife(seconds));
    }

    IEnumerator CaptionLife(float seconds)
    {
        var g = capBox.GetComponent<CanvasGroup>();
        float t = 0f;
        while (t < seconds && capBox.gameObject.activeSelf)
        {
            t += Time.deltaTime;
            g.alpha = Mathf.Clamp01(Mathf.Min(t / 0.25f, (seconds - t) / 0.35f));
            capBox.anchoredPosition = new Vector2(60f - (1f - Mathf.Clamp01(t / 0.25f)) * 40f, 70f);
            yield return null;
        }
        capBox.gameObject.SetActive(false);
    }

    void HideCaption()
    {
        if (capBox) capBox.gameObject.SetActive(false);
    }

    void SetFade(float a) { if (fade) fade.color = new Color(0f, 0f, 0f, a); }

    IEnumerator FadeTo(float a, float seconds)
    {
        if (!fade) yield break;
        float from = fade.color.a, t = 0f;
        while (t < seconds)
        {
            t += Time.deltaTime;
            SetFade(Mathf.Lerp(from, a, t / seconds));
            yield return null;
        }
        SetFade(a);
    }
}

/// <summary>
/// Klip kamerası: oyunun kamerasından SONRA çalışır ve seçilen açıyı uygular.
/// Chase = oyunun kendi takip kamerası; Side / Behind / Rear / Orbit / Fixed = kurgulanmış açılar.
/// </summary>
[DefaultExecutionOrder(10001)]
public class ClipCam : MonoBehaviour
{
    enum Mode { Chase, Side, Behind, Rear, Orbit, Fixed }
    Mode mode = Mode.Chase;
    SnowballController subject;
    float side = 1f, dist = 7f, height = 2f, orbit, chaseScale = 1f;
    Vector3 fixedPos, smooth;
    bool snap = true;
    Camera cam;
    SnowballCamera game;
    float baseDistance, baseHeight;

    public SnowballController Subject => subject;

    void Awake()
    {
        cam = GetComponent<Camera>();
        game = GetComponent<SnowballCamera>();
        if (game) { baseDistance = game.distance; baseHeight = game.height; }
    }

    void OnDestroy()
    {
        if (game) { game.distance = baseDistance; game.height = baseHeight; }
    }

    public void Chase(SnowballController s, float scale) { Set(Mode.Chase, s); chaseScale = scale; }
    public void Side(SnowballController s, float sideSign, float distance, float h) { Set(Mode.Side, s); side = sideSign; dist = distance; height = h; }
    public void Behind(SnowballController s, float distance, float h) { Set(Mode.Behind, s); dist = distance; height = h; }
    public void Rear(SnowballController s, float distance, float h) { Set(Mode.Rear, s); dist = distance; height = h; }
    public void Orbit(SnowballController s, float distance, float h) { mode = Mode.Orbit; subject = s; dist = distance; height = h; }
    public void Fixed(SnowballController s, Vector3 position) { Set(Mode.Fixed, s); fixedPos = position; }
    public void Snap() => snap = true;

    void Set(Mode m, SnowballController s)
    {
        mode = m;
        subject = s;
        snap = true;
        chaseScale = 1f;
        orbit = 0f;
    }

    void LateUpdate()
    {
        if (!MechanicClips.Active || !subject || !cam || DayiFinale.Playing) return;
        if (game)
        {
            game.distance = baseDistance * (mode == Mode.Chase ? chaseScale : 1f);
            game.height = baseHeight * (mode == Mode.Chase ? chaseScale : 1f);
        }
        if (mode == Mode.Chase) return;

        Vector3 p = subject.transform.position;
        float R = subject.Radius;
        Vector3 v = subject.CurrentVelocity; v.y = 0f;
        Vector3 fwd = v.sqrMagnitude > 4f ? v.normalized : subject.Forward;
        Vector3 right = Vector3.Cross(Vector3.up, fwd);
        Vector3 look = p + Vector3.up * R * 0.3f;
        Vector3 goal;
        float fov = 50f;
        switch (mode)
        {
            case Mode.Side:
                goal = p + right * side * (dist + R * 2f) + Vector3.up * (height + R * 0.5f) + fwd * 1.5f;
                fov = 42f; break;
            case Mode.Behind:
                goal = p - fwd * (dist + R * 2f) + Vector3.up * (height + R);
                look = p + fwd * (6f + R * 2f) + Vector3.up * R * 0.4f;
                fov = 55f; break;
            case Mode.Rear:
                goal = p + fwd * (dist + R * 2f) + Vector3.up * (height + R);
                look = p - fwd * (dist * 0.6f) + Vector3.up * R * 0.3f;
                fov = 55f; break;
            case Mode.Orbit:
                orbit += 32f * Time.deltaTime;
                goal = p + Quaternion.Euler(0f, orbit, 0f) * (right * dist) + Vector3.up * (height + R * 0.6f);
                look = p + Vector3.up * R * 0.4f;
                fov = 45f; break;
            default: // Fixed
                goal = fixedPos;
                fov = Mathf.Lerp(30f, 55f, Mathf.Clamp01(1f - (fixedPos - p).magnitude / 45f));
                break;
        }
        if (snap || mode == Mode.Fixed) { smooth = goal; snap = false; }
        else smooth = Vector3.Lerp(smooth, goal, 1f - Mathf.Exp(-6f * Time.deltaTime));
        transform.position = smooth;
        var dir = look - smooth;
        if (dir.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
        cam.fieldOfView = fov;
    }
}
