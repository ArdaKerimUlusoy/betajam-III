using UnityEngine;

/// <summary>
/// Görsel yuvarlanma: topun her karede kat ettiği yola göre görseli döndürür.
/// Konum farkından hesaplandığı için hem sunucuda hem online istemcide aynı çalışır.
/// </summary>
public class SnowballVisualRoll : MonoBehaviour
{
    public Transform visual;
    [Tooltip("Bundan uzun tek kare sıçramalar (ışınlanma/sıfırlama) yok sayılır.")]
    public float teleportDistance = 5f;

    Vector3 lastPosition;
    bool hasLast;

    void OnEnable() => hasLast = false;

    void LateUpdate()
    {
        if (!visual) return;
        Vector3 p = transform.position;
        if (!hasLast) { lastPosition = p; hasLast = true; return; }

        Vector3 delta = p - lastPosition;
        lastPosition = p;
        delta.y = 0f;
        float dist = delta.magnitude;
        float radius = transform.lossyScale.x * 0.5f;
        if (dist < 0.0001f || dist > teleportDistance || radius <= 0f) return;

        Vector3 axis = Vector3.Cross(Vector3.up, delta / dist);
        visual.rotation = Quaternion.AngleAxis(dist / radius * Mathf.Rad2Deg, axis) * visual.rotation;
    }
}
