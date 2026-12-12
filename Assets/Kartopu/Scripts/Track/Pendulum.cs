using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Pistin üstünde sallanan dev kartopu sarkacı. Sallanma ağ saatine bağlı: her makinede aynı anda aynı yerde
/// (ayrı ağ objesi gerekmez). Çarpan top yana savrulur ve kısa süre yavaşlar (yetkili tarafta).
/// Kök obje dönme noktasıdır; kollar ve top çocuktur. Kinematik Rigidbody fizikle iter.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class Pendulum : MonoBehaviour
{
    [Tooltip("Sallanma ekseni (dünya): genelde pistin ileri yönü → top pistin enine sallanır.")]
    public Vector3 axis = Vector3.forward;
    public float amplitude = 55f;
    public float period = 3.2f;
    [Range(0f, 1f)] public float phase;
    public float knockback = 12f;
    [Range(0f, 1f)] public float speedKeep = 0.55f;

    Rigidbody rb;
    Quaternion baseRot;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        baseRot = transform.rotation;
    }

    static double Clock
    {
        get
        {
            var nm = NetworkManager.Singleton;
            return nm && nm.IsListening ? nm.ServerTime.Time : Time.timeAsDouble;
        }
    }

    Quaternion RotationAt(double t)
    {
        double cycles = t / period + phase;
        float angle = amplitude * Mathf.Sin((float)(cycles % 1.0) * Mathf.PI * 2f);
        return Quaternion.AngleAxis(angle, axis.normalized) * baseRot;
    }

    void FixedUpdate() => rb.MoveRotation(RotationAt(Clock));

    void OnCollisionEnter(Collision c)
    {
        var ball = c.collider.GetComponentInParent<SnowballController>();
        if (!ball) return;
        Vector3 hitPoint = c.contactCount > 0 ? c.GetContact(0).point : ball.transform.position;

        // Görüntü/ses: her makinede
        SnowFX.Burst(hitPoint, 1.5f, 30);
        SoundBank.Play(SoundBank.Sfx.Hit, hitPoint, 1f, 0.8f);
        if (SnowballCamera.Main && SnowballCamera.Main.target == ball) SnowballCamera.Main.AddShake(0.45f);
        PhoneHaptics.Buzz(ball, PhoneHaptics.Crash);

        // Etki: yetkili tarafta (sunucu / çevrimdışı)
        if (ball.IsRemote) return;
        var buffs = ball.Buffs;
        if (buffs && buffs.TryAbsorbHit()) return;
        Vector3 push = ball.transform.position - transform.position;
        push = Vector3.ProjectOnPlane(push, Vector3.up);
        push = push.sqrMagnitude > 0.01f ? push.normalized : transform.right;
        ball.ApplySlow(speedKeep, 0.6f);
        ball.Kick(push * knockback + Vector3.up * 3f);
    }
}
