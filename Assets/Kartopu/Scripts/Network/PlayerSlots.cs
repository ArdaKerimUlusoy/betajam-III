using UnityEngine;

/// <summary>
/// Sunucu tarafı: 4 oyuncu yeri (P1–P4). Her bağlanan oyuncuya boş bir sıra verilir;
/// sıra hem başlangıç konumunu hem de rengi belirler.
/// </summary>
public static class PlayerSlots
{
    public const int Max = 4;
    const float Spacing = 3f;

    static readonly ulong?[] owners = new ulong?[Max];

    public static void Clear()
    {
        for (int i = 0; i < Max; i++) owners[i] = null;
    }

    /// <summary>AI VS botları için sahte bağlantı numarası (gerçek oyuncularla çakışmaz).</summary>
    public static ulong BotClientId(int index) => 900000UL + (ulong)index;

    /// <summary>Boş bir sıra ver. Oda doluysa -1.</summary>
    public static int Assign(ulong clientId)
    {
        int existing = GetSlot(clientId);
        if (existing >= 0) return existing;
        for (int i = 0; i < Max; i++)
        {
            if (owners[i].HasValue) continue;
            owners[i] = clientId;
            return i;
        }
        return -1;
    }

    public static int GetSlot(ulong clientId)
    {
        for (int i = 0; i < Max; i++)
            if (owners[i] == clientId) return i;
        return -1;
    }

    public static void Release(ulong clientId)
    {
        int s = GetSlot(clientId);
        if (s >= 0) owners[s] = null;
    }

    /// <summary>Başlangıç çizgisinde yan yana dizilim.</summary>
    public static Vector3 SpawnPosition(int slot) =>
        SpawnArea.Instance ? SpawnArea.Instance.SlotPosition(slot, Max)
                           : new Vector3((slot - (Max - 1) * 0.5f) * Spacing, 0.55f, 0f);

    public static Quaternion SpawnRotation =>
        SpawnArea.Instance ? SpawnArea.Instance.SlotRotation : Quaternion.identity;

    public static readonly Color[] Colors =
    {
        new Color(1f, 0.35f, 0.35f),  // P1 kırmızı
        new Color(0.3f, 0.6f, 1f),    // P2 mavi
        new Color(0.35f, 0.85f, 0.4f),// P3 yeşil
        new Color(1f, 0.8f, 0.25f),   // P4 sarı
    };
}
