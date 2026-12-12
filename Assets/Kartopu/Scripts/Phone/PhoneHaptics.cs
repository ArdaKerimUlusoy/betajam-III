using UnityEngine;

/// <summary>
/// Telefon titreşimi: her bilgisayar yalnızca kendi oyuncusunun telefonunu titretir
/// (kamera hangi topu izliyorsa o). Olaylar her makinede ağdan gelen durumdan algılanır.
/// Kademe atlama/düşme ve buff burada; çarpma, yutulma, buz duvarı vb. ilgili koddan Buzz ile çağrılır.
/// </summary>
[RequireComponent(typeof(SnowballController))]
public class PhoneHaptics : MonoBehaviour
{
    // Hazır desenler (ms: titreşim, bekleme, titreşim...)
    public static readonly int[] Tap = { 25 };
    public static readonly int[] Bump = { 70 };
    public static readonly int[] Crash = { 160 };
    public static readonly int[] TierUp = { 30, 40, 30, 40, 70 };
    public static readonly int[] TierDown = { 220 };
    public static readonly int[] Buff = { 40, 30, 40 };
    public static readonly int[] Swallowed = { 350, 80, 350 };
    public static readonly int[] Gulp = { 60, 40, 140 };
    public static readonly int[] Escape = { 40, 30, 40, 30, 40 };
    public static readonly int[] Smash = { 120, 30, 60 };
    public static readonly int[] Go = { 300 };

    SnowballController ball;
    SnowballBuffs buffs;

    /// <summary>Bu top bu bilgisayardaki oyuncunun kendi topu mu?</summary>
    public static bool IsLocal(SnowballController b) =>
        b && SnowballCamera.Main && SnowballCamera.Main.target == b;

    /// <summary>Top bu bilgisayarın oyuncusununsa telefonunu titret.</summary>
    public static void Buzz(SnowballController b, int[] pattern)
    {
        if (IsLocal(b) && PhoneLink.Instance) PhoneLink.Instance.Buzz(pattern);
    }

    /// <summary>Kendi topum bu noktaya yakınsa titret (buz duvarı kırılması gibi yerel olaylar için).</summary>
    public static void Near(Vector3 point, float radius, int[] pattern)
    {
        var cam = SnowballCamera.Main;
        if (!cam || !cam.target) return;
        float r = radius + cam.target.Radius;
        if ((cam.target.transform.position - point).sqrMagnitude <= r * r) Buzz(cam.target, pattern);
    }

    void Awake()
    {
        ball = GetComponent<SnowballController>();
        buffs = GetComponent<SnowballBuffs>();
    }

    void Start()
    {
        ball.TierChanged += OnTierChanged;
        if (buffs) { buffs.Used += OnBuff; buffs.PickedUp += OnBuff; }
    }

    void OnDestroy()
    {
        if (ball) ball.TierChanged -= OnTierChanged;
        if (buffs) { buffs.Used -= OnBuff; buffs.PickedUp -= OnBuff; }
    }

    void OnTierChanged(SnowballTier from, SnowballTier to)
    {
        if (Mathf.Abs((int)to - (int)from) > 1) return; // sıfırlama gibi büyük sıçramalar
        Buzz(ball, to > from ? TierUp : TierDown);
    }

    void OnBuff(BuffType t) => Buzz(ball, Buff);
}
