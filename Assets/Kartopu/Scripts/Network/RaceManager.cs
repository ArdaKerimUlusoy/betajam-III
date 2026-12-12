using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

public enum RaceState : byte { Lobi, GeriSayim, Yaris, Bitti }

/// <summary>Bir oyuncunun yarış sonucu. time &lt; 0 = süre dolana kadar yetişemedi.</summary>
public struct FinishEntry : INetworkSerializable, IEquatable<FinishEntry>
{
    public int slot;
    public float time;

    public bool Finished => time >= 0f;

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref slot);
        serializer.SerializeValue(ref time);
    }

    public bool Equals(FinishEntry other) => slot == other.slot && time.Equals(other.time);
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
    [Tooltip("İlk oyuncu bitirdikten sonra diğerlerine kalan süre (GDD: 30 sn).")]
    public float finishWindowSeconds = 30f;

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
    float goTextUntil;
    int shownLocalRank;
    float localFinishTextUntil;
    GUIStyle bigStyle, midStyle, smallStyle, rowStyle, boxTitleStyle;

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
        FinishLine.EnsureInScene();
        if (!GetComponent<RaceSpectator>()) gameObject.AddComponent<RaceSpectator>(); // bitirince diğerlerini izle
    }

    public override void OnNetworkDespawn() => state.OnValueChanged -= OnStateChanged;

    void OnStateChanged(RaceState previous, RaceState current)
    {
        if (current == RaceState.Yaris) goTextUntil = Time.time + 1.2f;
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
        finishDeadline.Value = -1;
        raceEndElapsed.Value = 0f;
    }

    IEnumerator CountdownRoutine()
    {
        ServerClearResults();
        foreach (var p in SnowballNetwork.All) p.ServerReset();
        Obstacle.ResetAll(); // kırılan engeller geri gelsin
        state.Value = RaceState.GeriSayim;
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
        int racers = 0, done = 0;

        if (line)
        {
            foreach (var p in SnowballNetwork.All)
            {
                if (p.Slot < 0) continue;
                racers++;
                if (finishedSlots.Contains(p.Slot)) { done++; continue; }
                if (!line.HasCrossed(p.transform.position)) continue;

                finishedSlots.Add(p.Slot);
                results.Add(new FinishEntry { slot = p.Slot, time = t });
                done++;
                if (finishDeadline.Value < 0) finishDeadline.Value = Now + finishWindowSeconds;
            }
        }

        bool everyoneDone = racers > 0 && done >= racers;
        bool timeUp = finishDeadline.Value >= 0 && Now >= finishDeadline.Value;
        if (everyoneDone || timeUp) ServerEndRace(t);
    }

    void ServerEndRace(float elapsed)
    {
        // Yetişemeyenler: bitişe en yakın olan önde.
        var line = FinishLine.Instance;
        var rest = new List<SnowballNetwork>();
        foreach (var p in SnowballNetwork.All)
            if (p.Slot >= 0 && !finishedSlots.Contains(p.Slot)) rest.Add(p);
        if (line)
            rest.Sort((a, b) => line.Progress(b.transform.position).CompareTo(line.Progress(a.transform.position)));
        foreach (var p in rest) results.Add(new FinishEntry { slot = p.Slot, time = -1f });

        raceEndElapsed.Value = elapsed;
        finishDeadline.Value = -1;
        state.Value = RaceState.Bitti;
    }

    // ---------------- Ekran ----------------

    static int LocalSlot()
    {
        foreach (var p in SnowballNetwork.All)
            if (p.IsOwner) return p.Slot;
        return -1;
    }

    static string FormatTime(float seconds)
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
        rowStyle = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold };
        boxTitleStyle = new GUIStyle(GUI.skin.label) { fontSize = 36, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        boxTitleStyle.normal.textColor = Color.white;
    }

    void OnGUI()
    {
        if (!IsSpawned) return;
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
        float w = 440f, h = 120f + rows * 42f;
        var r = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
        GUI.Box(r, GUIContent.none);
        GUI.Box(r, GUIContent.none); // iki kat: daha koyu arka plan

        GUI.Label(new Rect(r.x, r.y + 10, w, 44), "SONUÇLAR", boxTitleStyle);

        int me = LocalSlot();
        float y = r.y + 64;
        for (int i = 0; i < results.Count; i++)
        {
            var e = results[i];
            Color c = e.slot >= 0 && e.slot < PlayerSlots.Colors.Length ? PlayerSlots.Colors[e.slot] : Color.white;
            rowStyle.normal.textColor = c;

            string marker = e.slot == me ? "► " : "   ";
            string rankText = e.Finished ? (i + 1) + "." : "—";
            string timeText = e.Finished ? FormatTime(e.time) : "Yetişemedi";
            GUI.Label(new Rect(r.x + 24, y, 120, 36), marker + rankText, rowStyle);
            GUI.Label(new Rect(r.x + 130, y, 120, 36), "P" + (e.slot + 1), rowStyle);
            rowStyle.normal.textColor = e.Finished ? Color.white : new Color(0.75f, 0.75f, 0.75f);
            GUI.Label(new Rect(r.x + 250, y, 180, 36), timeText, rowStyle);
            y += 42f;
        }

        string footer = IsServer ? "Sol üstten 'Yeniden Başlat' ile yeni yarış" : "Host'un yeni yarışı başlatması bekleniyor";
        GUI.Label(new Rect(r.x, r.yMax - 40, w, 30), footer, smallStyle);
    }
}
