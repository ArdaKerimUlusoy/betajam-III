using System.Collections;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

public enum RaceState : byte { Lobi, GeriSayim, Yaris }

/// <summary>
/// Yarış akışı (sahnede tek, NetworkObject üzerinde):
/// Lobi (serbest dolaşma) → host başlatır → herkes başlangıç çizgisine ışınlanır → 3-2-1 → Yarış.
/// Bitiş çizgisi ve puanlama sonraki adımda buraya eklenecek.
/// </summary>
public class RaceManager : NetworkBehaviour
{
    public static RaceManager Instance { get; private set; }

    public int countdownSeconds = 3;

    readonly NetworkVariable<RaceState> state = new NetworkVariable<RaceState>(RaceState.Lobi);
    readonly NetworkVariable<int> countdown = new NetworkVariable<int>(0);

    // Host'un telefon relay adresi (https://...trycloudflare.com). İstemciler kendi telefonlarını
    // bağlamak için bunu otomatik kullanır; kimse adres yapıştırmak zorunda kalmaz.
    readonly NetworkVariable<FixedString128Bytes> phoneRelay = new NetworkVariable<FixedString128Bytes>();

    public RaceState State => state.Value;
    /// <summary>Geri sayım sırasında kimse kıpırdayamaz.</summary>
    public bool InputAllowed => !IsSpawned || state.Value != RaceState.GeriSayim;

    float goTextUntil;
    GUIStyle bigStyle, smallStyle;

    void Awake() => Instance = this;

    public override void OnDestroy()
    {
        if (Instance == this) Instance = null;
        base.OnDestroy();
    }

    public override void OnNetworkSpawn() => state.OnValueChanged += OnStateChanged;
    public override void OnNetworkDespawn() => state.OnValueChanged -= OnStateChanged;

    void OnStateChanged(RaceState previous, RaceState current)
    {
        if (current == RaceState.Yaris) goTextUntil = Time.time + 1.2f;
    }

    void Update()
    {
        if (!IsSpawned) return;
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
        state.Value = RaceState.Lobi;
    }

    IEnumerator CountdownRoutine()
    {
        foreach (var p in SnowballNetwork.All) p.ServerReset();
        Obstacle.ResetAll(); // kırılan engeller geri gelsin
        state.Value = RaceState.GeriSayim;
        for (int i = countdownSeconds; i > 0; i--)
        {
            countdown.Value = i;
            yield return new WaitForSeconds(1f);
        }
        state.Value = RaceState.Yaris;
    }

    // ---------------- Ekran ----------------

    void OnGUI()
    {
        if (!IsSpawned) return;
        if (bigStyle == null)
        {
            bigStyle = new GUIStyle(GUI.skin.label) { fontSize = 120, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            bigStyle.normal.textColor = Color.white;
            smallStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, alignment = TextAnchor.MiddleCenter };
        }

        var center = new Rect(0, Screen.height * 0.5f - 100, Screen.width, 200);
        if (state.Value == RaceState.GeriSayim)
            GUI.Label(center, countdown.Value.ToString(), bigStyle);
        else if (Time.time < goTextUntil)
            GUI.Label(center, "BAŞLA!", bigStyle);
        else if (state.Value == RaceState.Lobi)
            GUI.Label(new Rect(0, Screen.height * 0.16f, Screen.width, 30), "LOBİ — serbestçe dolaşabilirsin, host yarışı başlatınca 3-2-1", smallStyle);
    }
}
