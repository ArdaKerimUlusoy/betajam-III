using System;
using UnityEngine;

/// <summary>
/// Yutma: çok daha büyük bir top küçük topa çarparsa onu içine alır.
/// - Yutulan top yutanın sırtından yarısı dışarıda görünür, karı yavaş yavaş yutana geçer.
/// - Kurtulmak için telefonu salla (ya da KAR AT / BUFF tuşlarına art arda bas, klavyede Space).
/// - Yeterince sallayınca ya da süre dolunca yana fırlar; birkaç saniye tekrar yutulamaz.
/// - Yutan, taşırken biraz yavaşlar.
/// Karar sunucuda (ya da çevrimdışı) verilir; istemciler durumu SnowballNetwork'ten alır.
/// </summary>
[RequireComponent(typeof(SnowballController))]
public class SnowballSwallow : MonoBehaviour
{
    [Header("Ne zaman yutar?")]
    [Tooltip("Yutan en az bu çapta olmalı (Büyük kademe).")]
    public float minCaptorSize = 1.6f;
    [Tooltip("Yutanın çapı yutulanın en az bu katı olmalı.")]
    public float sizeRatio = 1.6f;
    [Tooltip("Kurtulduktan sonra bu kadar saniye tekrar yutulamaz.")]
    public float immunity = 3.5f;

    [Header("İçerideyken")]
    [Tooltip("Kurtulmak için gereken sallama/basma sayısı.")]
    public int strugglesNeeded = 9;
    [Tooltip("En fazla bu kadar saniye içeride kalır, sonra kendiliğinden fırlar.")]
    public float maxHold = 4.5f;
    [Tooltip("Saniyede yutulandan yutana geçen kar (çap, m).")]
    public float drainPerSecond = 0.12f;
    [Range(0f, 1f), Tooltip("Geçen karın ne kadarı yutanı büyütür.")]
    public float gainShare = 0.7f;
    [Range(0.3f, 1f), Tooltip("Yutan taşırken azami hızı bununla çarpılır.")]
    public float carrySlow = 0.85f;

    [Header("Fırlama")]
    public float ejectSide = 7f;
    public float ejectUp = 4f;

    /// <summary>(yutan, yutulan) — her makinede.</summary>
    public static event Action<SnowballController, SnowballController> AnySwallowed;
    /// <summary>(yutan, kurtulan) — her makinede.</summary>
    public static event Action<SnowballController, SnowballController> AnyEscaped;

    public SnowballController Ball { get; private set; }
    /// <summary>Beni yutan top (yutulmadıysam null).</summary>
    public SnowballController Captor { get; private set; }
    /// <summary>İçimdeki top (kimseyi yutmadıysam null).</summary>
    public SnowballController Victim { get; private set; }
    public bool IsCaptive => Captor != null;
    /// <summary>Kurtulma ilerlemesi 0..1.</summary>
    public float Struggle01 { get; private set; }
    /// <summary>İçeride kalma süresinin ne kadarı geçti 0..1.</summary>
    public float Hold01 => IsCaptive ? Mathf.Clamp01((Time.time - heldSince) / maxHold) : 0f;

    float heldSince, immuneUntil, lastStruggle = -10f;
    int struggles;
    Vector3 pokeDir = Vector3.up;

    void Awake() => Ball = GetComponent<SnowballController>();

    void OnEnable()
    {
        Ball.BallTouched += OnBallTouched;
        Ball.Respawned += OnRespawned;
    }

    void OnDisable()
    {
        Ball.BallTouched -= OnBallTouched;
        Ball.Respawned -= OnRespawned;
        if (Ball.LogicAuthority) { if (Victim) Release(false); if (Captor) { var cs = Captor.GetComponent<SnowballSwallow>(); if (cs) cs.Release(false); } }
    }

    /// <summary>Yeni yarış: kimse kimsenin içinde değil.</summary>
    public void ResetState()
    {
        if (Victim) Victim.SetHeld(false);
        Victim = Captor = null;
        Struggle01 = 0f;
        struggles = 0;
        immuneUntil = 0f;
        Ball.carryMultiplier = 1f;
        Ball.SetHeld(false);
    }

    static T Get<T>(SnowballController b) where T : Component
    {
        T c;
        return b && b.TryGetComponent(out c) ? c : null;
    }

    // ---------------- Yetkili taraf (sunucu / çevrimdışı) ----------------

    void OnBallTouched(SnowballController other)
    {
        var o = Get<SnowballSwallow>(other);
        if (!o || !CanSwallow(o)) return;
        Capture(o);
    }

    bool CanSwallow(SnowballSwallow o)
    {
        var race = RaceManager.Instance;
        if (race && (race.State != RaceState.Yaris || !race.InputAllowed)) return false;
        var me = Ball; var him = o.Ball;
        if (!me.LogicAuthority || me.Held || me.Consumed || me.Autopilot) return false;
        if (him.Held || him.Consumed || him.Autopilot) return false;
        if (Victim || IsCaptive || o.Victim || o.IsCaptive) return false;
        if (Time.time < o.immuneUntil) return false;
        return me.TargetSize >= minCaptorSize && me.TargetSize >= him.TargetSize * sizeRatio;
    }

    void Capture(SnowballSwallow o)
    {
        Victim = o.Ball;
        o.Captor = Ball;
        o.heldSince = Time.time;
        o.struggles = 0;
        o.Struggle01 = 0f;
        // Yutulan, yutanın sırtında (geriye-yukarı) yarısı dışarıda dursun; hangi yandan geldiyse o yana biraz kayık.
        Vector3 side = Vector3.Cross(Vector3.up, Ball.Forward) * Mathf.Sign(Vector3.Dot(o.Ball.transform.position - Ball.transform.position,
                                                                                        Vector3.Cross(Vector3.up, Ball.Forward)) + 0.001f);
        o.pokeDir = (Vector3.up * 0.75f - Ball.Forward * 0.5f + side * 0.35f).normalized;
        o.Ball.SetHeld(true);
        Ball.carryMultiplier = carrySlow;
        OnSwallowFx(Ball, o.Ball);
    }

    /// <summary>Yutulan oyuncu salladı / tuşa bastı (yetkili tarafta).</summary>
    public void ServerStruggle(int count = 1)
    {
        if (!IsCaptive || !Ball.LogicAuthority) return;
        struggles += count;
        lastStruggle = Time.time;
        Struggle01 = Mathf.Clamp01(struggles / (float)Mathf.Max(1, strugglesNeeded));
    }

    void FixedUpdate()
    {
        if (!Ball.LogicAuthority || !Victim) return;
        var o = Get<SnowballSwallow>(Victim);
        float dt = Time.fixedDeltaTime;
        var race = RaceManager.Instance;
        bool raceOver = race && race.State != RaceState.Yaris;

        // Kar yutana geçer
        float before = Victim.TargetSize;
        Victim.SetSize(before - drainPerSecond * dt);
        float taken = before - Victim.TargetSize;
        if (taken > 0f) Ball.SetSize(Ball.TargetSize + taken * gainShare);

        // İçindekini taşı (debelendikçe titrer)
        float R = Ball.Radius, r = Victim.Radius;
        Vector3 pos = Ball.transform.position + pokeDir * Mathf.Max(0.05f, R - r * 0.35f);
        if (Time.time - lastStruggleOf(o) < 0.2f) pos += UnityEngine.Random.insideUnitSphere * r * 0.12f;
        Victim.MoveHeld(pos);

        bool escaped = o.struggles >= o.strugglesNeeded;
        if (escaped || Time.time - o.heldSince >= o.maxHold || raceOver || Ball.Autopilot || Ball.Consumed || Ball.Held
            || Victim.TargetSize <= Victim.minSize + 0.01f)
            Release(escaped);
    }

    static float lastStruggleOf(SnowballSwallow o) => o ? o.lastStruggle : -10f;

    void OnRespawned()
    {
        if (!Ball.LogicAuthority) return;
        if (Victim) Release(false); // yutan uçurumdan düştü: içindeki de kurtulur
    }

    /// <summary>İçimdekini bırak (yetkili tarafta).</summary>
    public void Release(bool byStruggle)
    {
        var v = Victim;
        if (!v) return;
        var o = Get<SnowballSwallow>(v);
        Victim = null;
        Ball.carryMultiplier = 1f;
        if (o) { o.Captor = null; o.Struggle01 = 0f; o.immuneUntil = Time.time + o.immunity; }

        // Yana fırlat: duvar olmayan tarafa
        float R = Ball.Radius, r = v.Radius;
        Vector3 right = Vector3.Cross(Vector3.up, Ball.Forward).normalized;
        float sign = Vector3.Dot(v.transform.position - Ball.transform.position, right) >= 0f ? 1f : -1f;
        float need = R + r + 0.4f;
        Vector3 c = Ball.transform.position;
        int mask = Physics.DefaultRaycastLayers;
        if (Physics.Raycast(c, right * sign, need, mask, QueryTriggerInteraction.Ignore)) sign = -sign;
        Vector3 dir = right * sign;
        if (Physics.Raycast(c, dir, need, mask, QueryTriggerInteraction.Ignore)) dir = -Ball.Forward; // iki yan da dolu: arkaya
        Vector3 pos = c + dir * need + Vector3.up * 0.3f;
        v.MoveHeld(pos);
        v.SetHeld(false);
        Vector3 carry = Ball.CurrentVelocity;
        carry.y = 0f;
        v.Kick(carry * 0.8f + dir * ejectSide * (byStruggle ? 1.2f : 0.8f) + Vector3.up * ejectUp);
        OnEscapeFx(Ball, v);
    }

    // ---------------- İstemci: ağdan gelen durum ----------------

    /// <summary>SnowballNetwork çağırır: beni yutan topun yuvası (-1 = yok) ve kurtulma ilerlemesi.</summary>
    public void ApplyRemote(int captorSlot, float struggle01)
    {
        Struggle01 = struggle01;
        SnowballController c = null;
        if (captorSlot >= 0)
            foreach (var n in SnowballNetwork.All)
                if (n && n.Slot == captorSlot) { c = n.Ball; break; }
        if (c == Captor) return;

        var old = Captor;
        if (old) { var os = Get<SnowballSwallow>(old); if (os && os.Victim == Ball) os.Victim = null; }
        Captor = c;
        if (c)
        {
            heldSince = Time.time;
            var cs = Get<SnowballSwallow>(c);
            if (cs) cs.Victim = Ball;
            Ball.SetHeld(true);
            OnSwallowFx(c, Ball);
        }
        else
        {
            Ball.SetHeld(false);
            if (old) OnEscapeFx(old, Ball);
        }
    }

    // ---------------- Görüntü / ses / titreşim (her makinede) ----------------

    static void OnSwallowFx(SnowballController captor, SnowballController victim)
    {
        Vector3 p = victim.transform.position;
        SnowFX.Burst(p, captor.Radius * 1.3f, 50);
        SnowFX.Chunks(p, victim.Radius, 18);
        SoundBank.Play(SoundBank.Sfx.Splat, p, 1f, 0.55f);
        SoundBank.Play(SoundBank.Sfx.Land, p, 0.9f, 0.6f);
        var cam = SnowballCamera.Main;
        if (cam && (cam.target == captor || cam.target == victim)) cam.AddShake(cam.target == victim ? 0.8f : 0.4f);
        if (cam && cam.target == captor) cam.FovKick(5f);
        var g = Get<GrowthFX>(captor); if (g) g.Pop(true);
        var f1 = Get<SnowballFace>(captor); if (f1) f1.Express(1, 1.6f);
        var f2 = Get<SnowballFace>(victim); if (f2) f2.Express(-1, 6f);
        PhoneHaptics.Buzz(captor, PhoneHaptics.Gulp);
        PhoneHaptics.Buzz(victim, PhoneHaptics.Swallowed);
        if (PhoneHaptics.IsLocal(victim) && PhoneLink.Instance) PhoneLink.Instance.Hint("SALLA!", new Color(1f, 0.85f, 0.3f));
        AnySwallowed?.Invoke(captor, victim);
    }

    static void OnEscapeFx(SnowballController captor, SnowballController victim)
    {
        Vector3 p = victim.transform.position;
        SnowFX.Burst(p, Mathf.Max(1f, victim.Radius * 2f), 40);
        SnowFX.Chunks(p, captor.Radius, 14);
        SoundBank.Play(SoundBank.Sfx.Pickup, p, 0.9f, 0.8f);
        SoundBank.Play(SoundBank.Sfx.Break, p, 0.6f, 1.3f);
        var cam = SnowballCamera.Main;
        if (cam && cam.target == victim) { cam.AddShake(0.4f); cam.FovKick(7f); }
        var g = Get<GrowthFX>(captor); if (g) g.Pop(false);
        var f1 = Get<SnowballFace>(captor); if (f1) f1.Express(-1, 1.2f);
        var f2 = Get<SnowballFace>(victim); if (f2) f2.Express(1, 1.5f);
        PhoneHaptics.Buzz(victim, PhoneHaptics.Escape);
        if (PhoneHaptics.IsLocal(victim) && PhoneLink.Instance) PhoneLink.Instance.Hint("", Color.white);
        AnyEscaped?.Invoke(captor, victim);
    }
}
