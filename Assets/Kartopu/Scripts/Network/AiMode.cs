using Unity.Netcode;
using UnityEngine;

/// <summary>
/// AI VS modu: menüden "AI VS" seçilince bu bilgisayar kendi başına host olur ve 3 yapay zekâ rakip ekler.
/// Lobide telefon QR'ı okutulur, yarışı oyuncu "Başlat" ile başlatır. Odadan çıkınca mod kapanır.
/// </summary>
public class AiMode : MonoBehaviour
{
    public const int BotCount = 3;
    public static bool Active { get; private set; }

    static AiMode instance;
    bool spawned;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (instance) return;
        var go = new GameObject("AiMode");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<AiMode>();
    }

    /// <summary>Menüdeki "AI VS" düğmesi.</summary>
    public static void Begin(NetworkLauncher launcher)
    {
        if (!launcher) return;
        Active = true;
        if (instance) instance.spawned = false;
        launcher.StartHost();
    }

    void Update()
    {
        if (!Active) return;
        var nm = NetworkManager.Singleton;
        if (!nm || !nm.IsListening)
        {
            Stop(); // odadan çıkıldı ya da host açılamadı: mod biter
            return;
        }
        if (!nm.IsServer) { Stop(); return; }

        var race = RaceManager.Instance;
        if (!spawned)
        {
            if (!race || !race.IsSpawned || !LocalPlayerReady()) return;
            for (int k = 0; k < BotCount; k++) SpawnBot(nm, k);
            spawned = true;
        }
    }

    void Stop()
    {
        Active = false;
        spawned = false;
    }

    static bool LocalPlayerReady()
    {
        foreach (var p in SnowballNetwork.All)
            if (p && p.IsMine && p.Slot >= 0) return true;
        return false;
    }

    static void SpawnBot(NetworkManager nm, int k)
    {
        int slot = PlayerSlots.Assign(PlayerSlots.BotClientId(k));
        if (slot < 0) return;
        var prefab = nm.NetworkConfig.PlayerPrefab;
        if (!prefab) { Debug.LogWarning("[AI VS] Oyuncu prefab'ı bulunamadı."); return; }
        var go = Instantiate(prefab, PlayerSlots.SpawnPosition(slot), PlayerSlots.SpawnRotation);
        var net = go.GetComponent<SnowballNetwork>();
        if (net) net.BotIndex = k;
        go.GetComponent<NetworkObject>().Spawn(true);
    }
}
