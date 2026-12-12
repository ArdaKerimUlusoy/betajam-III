using UnityEngine;

/// <summary>
/// Bitiş çizgisi. Topun merkezi çizgiyi yarış yönünde geçince "bitirdi" sayılır.
/// Trigger yerine düzlem kontrolü kullanılır: hızlı top çizgiyi atlayamaz,
/// online'da da kararı sadece sunucu (RaceManager) verir.
/// Sahnede "BitisCizgisi" objesi varsa bu bileşen çalışma anında otomatik eklenir,
/// sahneyi yeniden kurmak gerekmez.
/// </summary>
public class FinishLine : MonoBehaviour
{
    public static FinishLine Instance { get; private set; }

    [Tooltip("Yarış yönü (pist +Z boyunca aşağı iner).")]
    public Vector3 direction = Vector3.forward;

    [Tooltip("Çizginin yarı genişliği (m). 0 = görünümden hesaplanır.")]
    public float halfWidth = 0f;

    void Awake()
    {
        if (halfWidth > 0f) return;
        var renderers = GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) { halfWidth = 18f; return; }
        var b = renderers[0].bounds;
        foreach (var r in renderers) b.Encapsulate(r.bounds);
        halfWidth = Mathf.Max(b.extents.x, 5f);
    }

    void OnEnable() => Instance = this;
    void OnDisable() { if (Instance == this) Instance = null; }

    Vector3 Dir
    {
        get
        {
            var d = direction;
            d.y = 0f;
            return d.sqrMagnitude > 0.001f ? d.normalized : Vector3.forward;
        }
    }

    /// <summary>Çizgiye göre ilerleme (m). Negatif = henüz gelmedi. Yetişemeyenleri sıralamak için.</summary>
    public float Progress(Vector3 position) =>
        TrackPath.Instance ? TrackPath.Instance.Progress(position) - TrackPath.Instance.finishDistance // virajlı parkurda doğru sıra
                           : Vector3.Dot(position - transform.position, Dir);

    /// <summary>Bu nokta çizgiyi geçti mi?</summary>
    public bool HasCrossed(Vector3 position)
    {
        Vector3 d = position - transform.position;
        if (Vector3.Dot(d, Dir) < 0f) return false;
        Vector3 right = Vector3.Cross(Vector3.up, Dir);
        return Mathf.Abs(Vector3.Dot(d, right)) <= halfWidth + 3f;
    }

    /// <summary>Sahnede bitiş çizgisi bileşeni yoksa "BitisCizgisi" objesine ekle.</summary>
    public static void EnsureInScene()
    {
        if (Instance) return;
        var existing = FindFirstObjectByType<FinishLine>();
        if (existing) { Instance = existing; return; }

        var go = GameObject.Find("BitisCizgisi");
        if (go) go.AddComponent<FinishLine>();
        else Debug.LogWarning("Kartopu: sahnede 'BitisCizgisi' bulunamadı — yarışı host 'Lobiye Dön' ile bitirmeli.");
    }
}
