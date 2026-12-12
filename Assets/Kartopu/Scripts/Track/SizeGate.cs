using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Alçak tavanlı tünel:
/// - Giriş (entrance): çapı sınırı geçen top tünel ağzında "BONK" diye seker ve üst yola doğru savrulur.
/// - İç (entrance = false): içerideki top tavanı aşacak kadar büyüyemez.
/// Tetikleyici her makinede çalışır: görüntü/ses/titreşim herkeste, itme yalnızca yetkili tarafta.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class SizeGate : MonoBehaviour
{
    [Tooltip("Bu çaptan (m) büyük top giremez. 1.6 = Büyük kademe, 2.6 = Dev.")]
    public float maxSize = 1.6f;
    public bool entrance = true;
    [Tooltip("Geri çevrilen topun yana itileceği yön (üst yola doğru), dünya ekseninde.")]
    public Vector3 redirect = Vector3.right;

    readonly Dictionary<SnowballController, float> lastBonk = new Dictionary<SnowballController, float>();

    void Awake() => GetComponent<BoxCollider>().isTrigger = true;

    void OnTriggerStay(Collider other)
    {
        var ball = other.GetComponentInParent<SnowballController>();
        if (!ball || ball.Consumed || ball.Held) return;

        if (!entrance)
        {
            ball.CapGrowth(maxSize - 0.03f);
            return;
        }
        if (ball.TargetSize < maxSize) return;
        float last;
        if (lastBonk.TryGetValue(ball, out last) && Time.time - last < 0.8f) return;
        lastBonk[ball] = Time.time;

        // Görüntü: tavanın ağzına çarpma
        Vector3 fwd = transform.forward;
        Vector3 p = ball.transform.position + fwd * ball.Radius * 0.8f + Vector3.up * ball.Radius * 0.6f;
        SnowFX.Burst(p, ball.Radius * 1.3f, 35);
        SnowFX.Chunks(p, ball.Radius, 12);
        SoundBank.Play(SoundBank.Sfx.Hit, p, 1f, 0.6f);
        SoundBank.Play(SoundBank.Sfx.Beep, p, 0.5f, 0.5f);
        var cam = SnowballCamera.Main;
        if (cam && cam.target == ball) cam.AddShake(0.6f);
        PhoneHaptics.Buzz(ball, PhoneHaptics.Crash);
        if (ball.TryGetComponent(out SnowballFace face)) face.Express(-1, 1f);
        if (ball.TryGetComponent(out GrowthFX g)) g.Pop(false);

        if (ball.IsRemote) return;
        // Tavana sekip üst yola doğru savrulur (geri vites olmadığı için geri itmek yerine yana çeviriyoruz)
        Vector3 dir = (redirect.normalized + fwd * 0.35f);
        dir.y = 0f;
        float speed = Mathf.Clamp(ball.Speed * 0.65f, 8f, 14f);
        ball.Deflect(dir.normalized, speed);
        ball.ApplySlow(1f, 0.6f);
    }
}
