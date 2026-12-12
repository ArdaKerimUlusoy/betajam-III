using UnityEngine;

/// <summary>
/// Kayak slalom kapısı: iki bayrak direğinin arasından geçen top hızlanır (yetkili tarafta),
/// herkes "çın" sesi ve renkli parıltı görür; kendi topunsa kamera öne atılır.
/// Aynı top aynı kapıdan kısa sürede iki kez ödül almaz.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class SlalomGate : MonoBehaviour
{
    public float boost = 7f;
    public Color color = new Color(1f, 0.35f, 0.3f);

    readonly System.Collections.Generic.Dictionary<SnowballController, float> lastPass =
        new System.Collections.Generic.Dictionary<SnowballController, float>();

    void Awake() => GetComponent<BoxCollider>().isTrigger = true;

    void OnTriggerEnter(Collider other)
    {
        var ball = other.GetComponentInParent<SnowballController>();
        if (!ball || ball.Consumed) return;
        float last;
        if (lastPass.TryGetValue(ball, out last) && Time.time - last < 2f) return;
        lastPass[ball] = Time.time;

        Vector3 p = ball.transform.position;
        SnowFX.Burst(p, ball.Radius * 1.4f, 26, color);
        SoundBank.Play(SoundBank.Sfx.Pickup, p, 0.7f, 1.35f);
        if (SnowballCamera.Main && SnowballCamera.Main.target == ball) SnowballCamera.Main.FovKick(6f);
        PhoneHaptics.Buzz(ball, PhoneHaptics.Tap);

        if (!ball.IsRemote) ball.Kick(ball.Forward * boost);
    }
}
