using UnityEngine;

/// <summary>
/// Kar yığını (GDD: pozitif engel, risk-ödül): içinden geçerken top hızlı büyür ama biraz yavaşlar.
/// Collider'ı "Is Trigger" olmalı. Görüntü: içinden geçince kar fışkırır, yığın esneyip sallanır.
/// </summary>
[RequireComponent(typeof(Collider))]
public class SnowPile : MonoBehaviour
{
    [Tooltip("İçindeyken büyüme kaç katına çıkar.")]
    public float growthMultiplier = 6f;
    [Range(0.3f, 1f), Tooltip("İçindeyken azami hız çarpanı (risk).")]
    public float speedFactor = 0.85f;
    [Tooltip("Sallanan görsel (boşsa ilk child).")]
    public Transform visual;

    Vector3 baseScale;
    float wobble;

    void Reset() => GetComponent<Collider>().isTrigger = true;

    void Awake()
    {
        if (!visual && transform.childCount > 0) visual = transform.GetChild(0);
        if (visual) baseScale = visual.localScale;
    }

    void OnTriggerEnter(Collider other)
    {
        var ball = other.GetComponentInParent<SnowballController>();
        if (!ball) return;
        ball.EnterSnowPile(this);

        // Görsel: her makinede (istemcide de tetiklenir).
        wobble = 1f;
        Vector3 p = ball.transform.position;
        SnowPuff.Spawn(p + Vector3.up * ball.Radius * 0.5f, ball.Radius * 3f);
        SnowFX.Burst(p, ball.Radius, 40);
        SoundBank.Play(SoundBank.Sfx.SnowPile, p, 0.8f);
    }

    void OnTriggerExit(Collider other)
    {
        var ball = other.GetComponentInParent<SnowballController>();
        if (ball) ball.ExitSnowPile(this);
    }

    void Update()
    {
        if (!visual || wobble <= 0f) return;
        wobble = Mathf.Max(0f, wobble - Time.deltaTime * 1.5f);
        float s = Mathf.Sin(Time.time * 18f) * 0.12f * wobble;
        visual.localScale = new Vector3(baseScale.x * (1f + s), baseScale.y * (1f - s * 1.5f), baseScale.z * (1f + s));
    }
}
