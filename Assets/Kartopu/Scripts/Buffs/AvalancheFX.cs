using UnityEngine;

/// <summary>Çığ Dalgası görüntüsü: hedefin arkasından gelen kar kütlesi, çarpınca büyük patlama. Sadece görsel.</summary>
public class AvalancheFX : MonoBehaviour
{
    public const float TravelSeconds = 1.2f;

    Transform target;
    float age;
    Transform[] chunks;
    Vector3[] offsets;
    Vector3 startOffset;
    Material mat, tint;

    /// <summary>Bir çığ yola çıktı (her makinede): hedefi. Geri bildirim için ("ÇIĞ GELİYOR!").</summary>
    public static event System.Action<Transform> Spawned;

    public static void Spawn(Transform target)
    {
        if (!target) return;
        Spawned?.Invoke(target);
        var go = new GameObject("CigDalgasi");
        var fx = go.AddComponent<AvalancheFX>();
        fx.Init(target);
    }

    void Init(Transform t)
    {
        target = t;
        var ball = t.GetComponent<SnowballController>();
        Vector3 fwd = ball ? ball.Forward : t.forward;
        startOffset = -fwd * 28f + Vector3.up * 6f;

        mat = new Material(FxMaterials.Aura) { color = new Color(0.95f, 0.95f, 1f, 0.95f) };
        tint = new Material(FxMaterials.Aura) { color = new Color(0.75f, 0.6f, 1f, 0.6f) };
        const int n = 14;
        chunks = new Transform[n];
        offsets = new Vector3[n];
        Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
        for (int i = 0; i < n; i++)
        {
            var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(s.GetComponent<Collider>());
            s.transform.SetParent(transform, false);
            float size = Random.Range(2f, 4.5f);
            s.transform.localScale = Vector3.one * size;
            s.GetComponent<Renderer>().sharedMaterial = i % 4 == 0 ? tint : mat;
            chunks[i] = s.transform;
            offsets[i] = right * Random.Range(-7f, 7f) + Vector3.up * Random.Range(0f, 2.5f) - fwd * Random.Range(0f, 5f);
        }
        transform.position = t.position + startOffset;
        SoundBank.Play(SoundBank.Sfx.Avalanche, t.position, 1f);
    }

    void Update()
    {
        if (!target) { Destroy(gameObject); return; }
        age += Time.deltaTime;
        float k = Mathf.Clamp01(age / TravelSeconds);
        float e = k * k; // hızlanarak gelsin
        transform.position = target.position + Vector3.Lerp(startOffset, Vector3.zero, e);
        for (int i = 0; i < chunks.Length; i++)
        {
            chunks[i].localPosition = offsets[i] + Vector3.up * Mathf.Abs(Mathf.Sin(Time.time * 7f + i)) * 0.8f;
            chunks[i].Rotate(Vector3.right, 400f * Time.deltaTime, Space.Self);
        }
        if (Time.frameCount % 3 == 0) SnowFX.Burst(transform.position, 2f, 6);

        if (k >= 1f)
        {
            SnowFX.Burst(target.position, 2.5f, 120);
            SnowFX.Burst(target.position, 2f, 40, new Color(0.8f, 0.7f, 1f));
            SoundBank.Play(SoundBank.Sfx.Break, target.position, 1f, 0.6f);
            var ball = target.GetComponent<SnowballController>();
            if (ball && SnowballCamera.Main && SnowballCamera.Main.target == ball) SnowballCamera.Main.AddShake(1f);
            Destroy(gameObject);
        }
    }

    void OnDestroy()
    {
        if (mat) Destroy(mat);
        if (tint) Destroy(tint);
    }
}
