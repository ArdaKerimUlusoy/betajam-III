using UnityEngine;

/// <summary>
/// Başlangıç noktası: oyuncular bu objenin konumunda, baktığı yöne dönük olarak
/// yan yana dizilir. Sahnede yoksa düz zemindeki varsayılan dizilim kullanılır.
/// </summary>
public class SpawnArea : MonoBehaviour
{
    public static SpawnArea Instance { get; private set; }

    [Tooltip("Oyuncular arası yan mesafe (m).")]
    public float spacing = 3f;
    [Tooltip("Zeminden yükseklik (top merkezi).")]
    public float height = 0.6f;

    void OnEnable() => Instance = this;
    void OnDisable() { if (Instance == this) Instance = null; }

    public Vector3 SlotPosition(int slot, int max)
    {
        float offset = (slot - (max - 1) * 0.5f) * spacing;
        return transform.position + transform.right * offset + Vector3.up * height;
    }

    public Quaternion SlotRotation => Quaternion.Euler(0f, transform.eulerAngles.y, 0f);

    void OnDrawGizmos()
    {
        Gizmos.color = Color.cyan;
        for (int i = 0; i < PlayerSlots.Max; i++)
            Gizmos.DrawWireSphere(SlotPosition(i, PlayerSlots.Max), 0.5f);
        Gizmos.DrawRay(transform.position + Vector3.up, transform.forward * 4f);
    }
}
