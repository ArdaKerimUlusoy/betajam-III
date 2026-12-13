using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

public enum RaceState : byte { Lobi, GeriSayim, Yaris, Bitti }

/// <summary>
/// Bir oyuncunun yarış sonucu. time &lt; 0 = süre dolana kadar yetişemedi.
/// Puan (GDD): varış puanı (500/350/250/150) + boyut puanı (desimetre × 10 = cm) + köy yıkım puanı.
/// </summary>
public struct FinishEntry : INetworkSerializable, IEquatable<FinishEntry>
{
    public int slot;
    public float time;
    public int arrival;   // varış sırası (1'den), 0 = yetişemedi
    public float size;    // bitişteki çap (m)
    public int village;   // köy yıkım puanı
    public int score;     // toplam (yarış bitince hesaplanır)

    public bool Finished => time >= 0f;
    public int ArrivalPoints => RaceManager.ArrivalPoints(arrival);
    public int SizePoints => Mathf.RoundToInt(size * 100f);

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref slot);
        serializer.SerializeValue(ref time);
        serializer.SerializeValue(ref arrival);
        serializer.SerializeValue(ref size);
        serializer.SerializeValue(ref village);
        serializer.SerializeValue(ref score);
    }

    public bool Equals(FinishEntry o) =>
        slot == o.slot && time.Equals(o.time) && arrival == o.arrival && size.Equals(o.size) &&
        village == o.village && score == o.score;
}

/// <summary>
/// Yarış akışı (sahnede tek, NetworkObject üzerinde):
/// Lobi → host başlatır → herkes başlangıca ışınlanır → 3-2-1 → Yarış
/// → ilk oyuncu bitiş çizgisini geçince 30 sn geri sayım → herkes bitirince ya da süre dolunca → Bitti (sonuç ekranı).
/// Bitiş kontrolü sadece sunucuda yapılır; sıra ve süreler NetworkList ile herkese gider.
/// </summary>
public class RaceManager : NetworkBehaviour
{
    public static RaceManager Instance { get; private set; }

    public int countdownSeconds = 3;
    [Tooltip("Geri sayımdan önce kameranın pist üstünden süzüldüğü tanıtım süresi (sn).")]
    public float introSeconds = 4f;
    [Tooltip("İlk oyuncu bitirdikten sonra diğerlerine kalan süre (GDD: 30 sn).")]
    public float finishWindowSeconds = 30f;
    [Tooltip("Bitişten sonra köyde yuvarlanmak için en fazla süre (sn). Top durunca daha erken biter.")]
    public float villageRunSeconds = 15f;
    [Tooltip("Köy koşusu en fazla bu kadar sürer (top erimeye devam ederken). villageRunSeconds bundan küçükse bu kullanılır.")]
    public float villageRunMaxSeconds = 25f;

    readonly NetworkVariable<RaceState> state = new NetworkVariable<RaceState>(RaceState.Lobi);
    readonly NetworkVariable<int> countdown = new NetworkVariable<int>(0);
    readonly NetworkVariable<double> raceStartTime = new NetworkVariable<double>(0);
    readonly NetworkVariable<double> finishDeadline = new NetworkVariable<double>(-1);
    readonly NetworkVariable<float> raceEndElapsed = new NetworkVariable<float>(0f);

    /// <summary>Varış sırası: önce bitirenler (sırayla), sonda yetişemeyenler (ilerlemeye göre).</summary>
    NetworkList<FinishEntry> results;

    // Host'un telefon relay adresi (https://...trycloudflare.com). İstemciler kendi telefonlarını
    // bağlamak için bunu otomatik kullanır; kimse adres yapıştırmak zorunda kalmaz.
    readonly NetworkVariable<FixedString128Bytes> phoneRelay = new NetworkVariable<FixedString128Bytes>();

    public RaceState State => state.Value;
    /// <summary>Geri sayım sırasında kimse kıpırdayamaz.</summary>
    public bool InputAllowed => !IsSpawned || state.Value != RaceState.GeriSayim;

    /// <summary>Yarış başından beri geçen süre (sn).</summary>
    public float Elapsed => state.Value == RaceState.Yaris ? Mathf.Max(0f, (float)(Now - raceStartTime.Value))
                         : state.Value == RaceState.Bitti ? raceEndElapsed.Value : 0f;

    /// <summary>Bitirme sürelerine ve sıraya başka scriptlerden (puanlama, podyum) erişim.</summary>
    public int ResultCount => results.Count;
    public FinishEntry GetResult(int index) => results[index];

    /// <summary>Oyuncu bitiş çizgisini geçti mi? (Yetişemeyenler false.)</summary>
    public bool HasFinished(int slot)
    {
        if (!IsSpawned || slot < 0) return false;
        for (int i = 0; i < results.Count; i++)
            if (results[i].slot == slot) return results[i].Finished;
        return false;
    }

    /// <summary>Oyuncunun sırası (1'den başlar). Henüz sonucu yoksa 0.</summary>
    public int GetRank(int slot)
    {
        for (int i = 0; i < results.Count; i++)
            if (results[i].slot == slot) return i + 1;
        return 0;
    }

    double Now => NetworkManager ? NetworkManager.ServerTime.Time : 0;

    readonly HashSet<int> finishedSlots = new HashSet<int>();
    readonly Dictionary<int, double> finishedAt = new Dictionary<int, double>();

    /// <summary>GDD varış puanı: 1. 500, 2. 350, 3. 250, 4+ ve yetişemeyen 150.</summary>
    /// <summary>Geri sayımda ekrandaki sayı.</summary>
    public int Countdown => countdown.Value;
    /// <summary>İlk oyuncu bitirdiyse diğerlerine kalan süre (sn); yoksa -1.</summary>
    public float FinishTimeLeft => finishDeadline.Value < 0 ? -1f : Mathf.Max(0f, (float)(finishDeadline.Value - Now));
    /// <summary>"BAŞLA!" yazısı gösterilsin mi?</summary>
    public bool ShowGo => state.Value == RaceState.Yaris && Time.time < goTextUntil;

    public static int ArrivalPoints(int arrival) =>
        arrival == 1 ? 500 : arrival == 2 ? 350 : arrival == 3 ? 250 : 150;
    float goTextUntil;
    int shownLocalRank;
    float localFinishTextUntil;
    GUIStyle bigStyle, midStyle, smallStyle, rowStyle, boxTitleStyle, smallLeftStyle;

    void Awake()
    {
        Instance = this;
        results = new NetworkList<FinishEntry>();
    }

    public override void OnDestroy()
    {
        if (Instance == this) Instance = null;
        base.OnDestroy();
    }

    public override void OnNetworkSpawn()
    {
        state.OnValueChanged += OnStateChanged;
        countdown.OnValueChanged += OnCountdownChanged;
        FinishLine.EnsureInScene();
        if (!GetComponent<RaceSpectator>()) gameObject.AddComponent<RaceSpectator>(); // bitirince diğerlerini izle
    }

    public override void OnNetworkDespawn()
    {
        state.OnValueChanged -= OnStateChanged;
        countdown.OnValueChanged -= OnCountdownChanged;
    }

    void OnCountdownChanged(int previous, int current)
    {
        if (current > 0 && state.Value == RaceState.GeriSayim) SoundBank.Play(SoundBank.Sfx.Beep, null, 0.8f);
    }

    void OnStateChanged(RaceState previous, RaceState current)
    {
        if (current == RaceState.Yaris) SoundBank.Play(SoundBank.Sfx.BeepHigh, null, 0.9f);
        if (current == RaceState.Bitti) SoundBank.Play(SoundBank.Sfx.Fanfare, null, 0.8f);
        if (current == RaceState.Yaris) goTextUntil = Time.time + 1.2f;
        if (current == RaceState.GeriSayim)
        {
            SnowGroove.ClearAll();                         // eski oluklar silinsin
            if (VillageField.Instance) VillageField.Instance.ResetAll(); // köy yeniden kurulsun (her makinede)
        }
        if (current == RaceState.GeriSayim || current == RaceState.Lobi)
        {
            shownLocalRank = 0;
            localFinishTextUntil = 0f;
        }
    }

    void Update()
    {
        if (!IsSpawned) return;
        UpdatePhoneRelay();
        if (IsServer && state.Value == RaceState.Yaris) ServerTrackFinish();
    }

    void UpdatePhoneRelay()
    {
        var phone = PhoneLink.Instance;
        if (!phone) return;

        if (IsServer)
        {
            string url = phone.PublicUrl ?? "";
            if (url.Length > 0 && url.Length < 120 && phoneRelay.Value.ToString() != url)
                phoneRelay.Value = new FixedString128Bytes(url);
        }
        else if (!phone.PhoneConnected)
        {
            // İstemciler her zaman host'un kumanda sunucusunu kullanır: kimsenin Node kurmasına gerek yok.
            string url = phoneRelay.Value.ToString();
            if (url.StartsWith("http"))
                phone.UseServer(url.Replace("https://", "wss://").Replace("http://", "ws://").TrimEnd('/') + "/ws");
        }
    }

    // ---------------- Sunucu ----------------

    public void ServerStartRace()
    {
        if (!IsServer) return;
        StopAllCoroutines();
        StartCoroutine(CountdownRoutine());
    }

    /// <summary>Tanıtım: yarışı hemen bitir (sonuçlar + Noel Dayı finali).</summary>
    public void ServerEndNow()
    {
        if (!IsServer || state.Value != RaceState.Yaris) return;
        ServerEndRace((float)(Now - raceStartTime.Value));
    }

    public void ServerBackToLobby()
    {
        if (!IsServer) return;
        StopAllCoroutines();
        ServerClearResults();
        state.Value = RaceState.Lobi;
    }

    void ServerClearResults()
    {
        results.Clear();
        finishedSlots.Clear();
        finishedAt.Clear();
        finishDeadline.Value = -1;
        raceEndElapsed.Value = 0f;
    }

    IEnumerator CountdownRoutine()
    {
        ServerClearResults();
        foreach (var p in SnowballNetwork.All) p.ServerReset();
        Obstacle.ResetAll(); // kırılan engeller geri gelsin
        state.Value = RaceState.GeriSayim;
        countdown.Value = 0;
        if (introSeconds > 0f) yield return new WaitForSeconds(introSeconds); // kamera turu
        for (int i = countdownSeconds; i > 0; i--)
        {
            countdown.Value = i;
            yield return new WaitForSeconds(1f);
        }
        raceStartTime.Value = Now;
        state.Value = RaceState.Yaris;
    }

    void ServerTrackFinish()
    {
        var line = FinishLine.Instance;
        float t = (float)(Now - raceStartTime.Value);
        int racers = 0, settled = 0, finishers = 0;

        foreach (var p in SnowballNetwork.All)
        {
            if (p.Slot < 0) continue;
            racers++;

            if (!finishedSlots.Contains(p.Slot))
            {
                if (!line || !line.HasCrossed(p.transform.position)) continue;
                finishedSlots.Add(p.Slot);
                finishedAt[p.Slot] = Now;
                results.Add(new FinishEntry
                {
                    slot = p.Slot, time = t, arrival = finishedSlots.Count, size = p.Ball.CurrentSize
                });
                if (finishDeadline.Value < 0) finishDeadline.Value = Now + finishWindowSeconds;
            }

            // Bitirdi: köyde yuvarlanıyor. Durunca ya da süre dolunca "tamam".
            finishers++;
            double since = Now - finishedAt[p.Slot];
            // Köyün sonuna vardıysa da tamam: her şeyi yıkıp en sona gelince sinematik beklemeden başlar.
            if (p.Ball.Consumed || (since > 2.0 && p.Ball.Speed < 1f) || since > Mathf.Max(villageRunSeconds, villageRunMaxSeconds)
                || DayiFinale.PastVillageEnd(p.transform.position)) settled++;
        }

        bool everyoneDone = racers > 0 && settled >= racers;
        bool timeUp = finishDeadline.Value >= 0 && Now >= finishDeadline.Value &&
                      (settled >= finishers || Now >= finishDeadline.Value + Mathf.Max(villageRunSeconds, villageRunMaxSeconds));
        if (MechanicClips.HoldRaceEnd) return; // tanıtım klipleri çekilirken yarış kendiliğinden bitmesin
        if (everyoneDone || timeUp) ServerEndRace(t);
    }

    void ServerEndRace(float elapsed)
    {
        // Bitirenler + yetişemeyenler (bitişe en yakın olan önde).
        var entries = new List<FinishEntry>();
        for (int i = 0; i < results.Count; i++) entries.Add(results[i]);

        var line = FinishLine.Instance;
        var rest = new List<SnowballNetwork>();
        foreach (var p in SnowballNetwork.All)
            if (p.Slot >= 0 && !finishedSlots.Contains(p.Slot)) rest.Add(p);
        if (line)
            rest.Sort((a, b) => line.Progress(b.transform.position).CompareTo(line.Progress(a.transform.position)));
        foreach (var p in rest)
            entries.Add(new FinishEntry { slot = p.Slot, time = -1f, arrival = 0, size = p.Ball.CurrentSize });

        // Puanla ve toplam puana göre sırala.
        for (int i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            var player = FindPlayer(e.slot);
            e.village = player ? player.VillagePoints : 0;
            e.score = e.ArrivalPoints + e.SizePoints + e.village;
            entries[i] = e;
        }
        entries.Sort((a, b) => b.score != a.score ? b.score.CompareTo(a.score)
                                                  : (a.arrival == 0 ? 99 : a.arrival).CompareTo(b.arrival == 0 ? 99 : b.arrival));

        results.Clear();
        foreach (var e in entries) results.Add(e);

        raceEndElapsed.Value = elapsed;
        finishDeadline.Value = -1;
        state.Value = RaceState.Bitti;
    }

    static SnowballNetwork FindPlayer(int slot)
    {
        foreach (var p in SnowballNetwork.All)
            if (p.Slot == slot) return p;
        return null;
    }

    // ---------------- Ekran ----------------

    static int LocalSlot()
    {
        foreach (var p in SnowballNetwork.All)
            if (p.IsMine) return p.Slot;
        return -1;
    }

    public static string FormatTime(float seconds)
    {
        int m = (int)(seconds / 60f);
        float s = seconds - m * 60;
        return $"{m:00}:{s:00.0}";
    }

    void EnsureStyles()
    {
        if (bigStyle != null) return;
        bigStyle = new GUIStyle(GUI.skin.label) { fontSize = 120, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        bigStyle.normal.textColor = Color.white;
        midStyle = new GUIStyle(GUI.skin.label) { fontSize = 34, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        midStyle.normal.textColor = Color.white;
        smallStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, alignment = TextAnchor.MiddleCenter };
        rowStyle = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold };
        smallLeftStyle = new GUIStyle(GUI.skin.label) { fontSize = 17, fontStyle = FontStyle.Bold };
        smallLeftStyle.normal.textColor = new Color(0.8f, 0.85f, 0.95f);
        boxTitleStyle = new GUIStyle(GUI.skin.label) { fontSize = 36, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        boxTitleStyle.normal.textColor = Color.white;
    }

    void OnGUI()
    {
        if (!IsSpawned || GameUI.Active) return;
        EnsureStyles();

        var center = new Rect(0, Screen.height * 0.5f - 100, Screen.width, 200);
        switch (state.Value)
        {
            case RaceState.Lobi:
                GUI.Label(new Rect(0, Screen.height * 0.16f, Screen.width, 30),
                    "LOBİ — serbestçe dolaşabilirsin, host yarışı başlatınca 3-2-1", smallStyle);
                break;

            case RaceState.GeriSayim:
                GUI.Label(center, countdown.Value.ToString(), bigStyle);
                break;

            case RaceState.Yaris:
                DrawRaceHud(center);
                break;

            case RaceState.Bitti:
                DrawResults();
                break;
        }
    }

    void DrawRaceHud(Rect center)
    {
        if (Time.time < goTextUntil) GUI.Label(center, "BAŞLA!", bigStyle);

        // Süre (üst orta)
        GUI.Label(new Rect(0, 18, Screen.width, 44), FormatTime(Elapsed), midStyle);

        // İlk oyuncu bitirdiyse geri sayım
        if (finishDeadline.Value >= 0)
        {
            int left = Mathf.Max(0, Mathf.CeilToInt((float)(finishDeadline.Value - Now)));
            var old = midStyle.normal.textColor;
            midStyle.normal.textColor = left <= 10 ? new Color(1f, 0.4f, 0.35f) : new Color(1f, 0.85f, 0.3f);
            GUI.Label(new Rect(0, 62, Screen.width, 44), $"Bitişe kalan: {left}", midStyle);
            midStyle.normal.textColor = old;
        }

        // Ben bitirdim mi?
        int rank = GetRank(LocalSlot());
        if (rank > 0)
        {
            if (shownLocalRank != rank)
            {
                shownLocalRank = rank;
                SoundBank.Play(SoundBank.Sfx.Fanfare, null, 0.7f, rank == 1 ? 1.1f : 0.9f);
                localFinishTextUntil = Time.time + 3f;
            }
            if (Time.time < localFinishTextUntil)
            {
                GUI.Label(center, rank + ".", bigStyle);
                GUI.Label(new Rect(0, center.yMax, Screen.width, 44), "SIRADA BİTİRDİN!", midStyle);
            }
            else
            {
                GUI.Label(new Rect(0, 106, Screen.width, 30), $"{rank}. sırada bitirdin — diğerleri bekleniyor", smallStyle);
            }
        }
    }

    void DrawResults()
    {
        int rows = Mathf.Max(1, results.Count);
        float w = 820f, h = 170f + rows * 44f;
        var r = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
        GUI.Box(r, GUIContent.none);
        GUI.Box(r, GUIContent.none); // iki kat: daha koyu arka plan

        GUI.Label(new Rect(r.x, r.y + 10, w, 44), "SONUÇLAR", boxTitleStyle);

        // Sütunlar: sıra, oyuncu, varış, boyut, köy, toplam
        float[] cx = { 24, 110, 200, 420, 560, 680 };
        var head = new Color(0.8f, 0.85f, 0.95f);
        rowStyle.normal.textColor = head;
        string[] titles = { "Sıra", "Oyuncu", "Varış", "Boyut", "Köy", "TOPLAM" };
        for (int c = 0; c < titles.Length; c++)
            GUI.Label(new Rect(r.x + cx[c], r.y + 62, 220, 30), titles[c], smallLeftStyle);

        int me = LocalSlot();
        float y = r.y + 96;
        for (int i = 0; i < results.Count; i++)
        {
            var e = results[i];
            Color pc = e.slot >= 0 && e.slot < PlayerSlots.Colors.Length ? PlayerSlots.Colors[e.slot] : Color.white;
            string marker = e.slot == me ? "► " : "   ";

            rowStyle.normal.textColor = i == 0 ? new Color(1f, 0.85f, 0.3f) : Color.white;
            GUI.Label(new Rect(r.x + cx[0], y, 90, 36), marker + (i + 1) + ".", rowStyle);
            rowStyle.normal.textColor = pc;
            GUI.Label(new Rect(r.x + cx[1], y, 90, 36), "P" + (e.slot + 1), rowStyle);

            rowStyle.normal.textColor = e.Finished ? Color.white : new Color(0.7f, 0.7f, 0.7f);
            string arrival = e.Finished ? $"{e.arrival}. {FormatTime(e.time)} +{e.ArrivalPoints}" : $"Yetişemedi +{e.ArrivalPoints}";
            GUI.Label(new Rect(r.x + cx[2], y, 220, 36), arrival, rowStyle);
            rowStyle.normal.textColor = Color.white;
            GUI.Label(new Rect(r.x + cx[3], y, 140, 36), $"{e.size:0.00}m +{e.SizePoints}", rowStyle);
            GUI.Label(new Rect(r.x + cx[4], y, 120, 36), "+" + e.village, rowStyle);
            rowStyle.normal.textColor = new Color(1f, 0.85f, 0.3f);
            GUI.Label(new Rect(r.x + cx[5], y, 140, 36), e.score.ToString(), rowStyle);
            y += 44f;
        }

        GUI.Label(new Rect(r.x, r.yMax - 66, w, 26),
            "Varış: 500/350/250/150  •  Boyut: desimetre × 10  •  Köy: kardan adam 20, çit 10, kulübe 50", smallStyle);
        string footer = IsServer ? "Sol üstten 'Yeniden Başlat' ile yeni yarış" : "Host'un yeni yarışı başlatması bekleniyor";
        GUI.Label(new Rect(r.x, r.yMax - 38, w, 30), footer, smallStyle);
    }
}
