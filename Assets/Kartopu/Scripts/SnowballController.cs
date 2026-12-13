using System;
using System.Collections.Generic;
using UnityEngine;

public enum SnowballTier { Kucuk, Orta, Buyuk, Dev }

/// <summary>
/// Kartopu: hareket + büyüme + boyut kademeleri.
/// Kök obje fizik içindir ve DÖNMEZ (freezeRotation). Yuvarlanma görüntüsü "visual" child'ında yapılır.
/// Böylece yön (heading) kontrolü fizikten bağımsız ve netcode'a uygun kalır.
/// SphereCollider yarıçapı 0.5 sabit; boyut = çap = transform ölçeği.
/// </summary>
[RequireComponent(typeof(Rigidbody), typeof(SphereCollider))]
public class SnowballController : MonoBehaviour
{
    [Header("Referanslar")]
    [Tooltip("Görsel (child). Kök obje dönmez; yuvarlanmayı SnowballVisualRoll yapar.")]
    public Transform visual;

    [Header("Boyut (çap, metre)")]
    public float startSize = 1f;
    [Tooltip("Mutlak taban: bundan küçük olamaz.")]
    public float minSize = 0.4f;
    [Tooltip("Dev tavanı: büyüme burada durur.")]
    public float maxSize = 3f;
    [Tooltip("Bunun altı = Küçük kademe (debuff).")]
    public float smallBelow = 0.8f;
    [Tooltip("Bundan itibaren = Büyük.")]
    public float largeFrom = 1.6f;
    [Tooltip("Bundan itibaren = Dev.")]
    public float giantFrom = 2.6f;
    [Tooltip("Görsel boyutun hedef boyuta yaklaşma hızı.")]
    public float sizeLerpSpeed = 6f;
    [Tooltip("Çap 1 iken kütle. Kütle ~ çap² ile artar (çarpışmalarda büyük top ağır basar).")]
    public float baseMass = 1f;

    [Header("Büyüme")]
    [Tooltip("Yerde yuvarlanılan her metre için çap artışı.")]
    public float growthPerMeter = 0.0025f;
    [Tooltip("Genel çarpan (ileride Kar Fırtınası buff'ı bunu 2 yapacak).")]
    public float growthMultiplier = 1f;

    [Header("Hareket")]
    [Tooltip("W ile ileri ivme (m/s²).")]
    public float acceleration = 14f;
    [Tooltip("S ile fren (m/s²).")]
    public float brakeDeceleration = 20f;
    [Tooltip("Gaz yokken yavaşlama (m/s²).")]
    public float coastDeceleration = 1.5f;
    [Tooltip("Gaz olmadan da ileri iter — düz zeminde yokuşu taklit etmek için. 0 = kapalı.")]
    public float autoForwardAccel = 0f;
    public float baseMaxSpeed = 20f;
    [Tooltip("Azami hızın üstündeyken (ör. büyüyünce) ne kadar hızlı düşsün.")]
    public float overspeedDeceleration = 6f;
    [Tooltip("Dönüş hızı (derece/sn).")]
    public float turnSpeed = 170f;
    [Range(0f, 1f), Tooltip("Arcade dönüş: yön değişince hızın ne kadarı anında yeni yöne çevrilir. 1 = hiç kaymaz, 0 = tamamen fiziksel.")]
    public float arcadeTurn = 0.85f;
    [Tooltip("Yana kaymayı ne kadar hızlı siler. Düşük = daha kaygan.")]
    public float lateralGrip = 9f;
    [Tooltip("Girdinin yumuşatılması (jiroskopta da işe yarayacak).")]
    public float inputResponse = 14f;
    [Tooltip("Ek yerçekimi; top yerde sağlam dursun.")]
    public float extraGravity = 15f;
    [Tooltip("Havadayken ek yerçekimi (rampadan uçuşlar daha uzun ve keyifli olsun).")]
    public float airExtraGravity = 4f;
    public LayerMask groundMask = ~0;
    [Tooltip("Bu yüksekliğin altına düşerse başlangıca döner ve küçülür (GDD: uçurum %20).")]
    public float fallResetY = -40f;
    [Range(0f, 1f)] public float fallShrink = 0.2f;

    [Header("Çarpma (duvar, engel, başka top...)")]
    [Tooltip("Bu hızın (m/s) üstündeki çarpmalar topu küçültür; çevresinden kar parçaları kopar.")]
    public float impactMinSpeed = 3.5f;
    [Tooltip("Çarpma başına küçülme: hafif çarpmada en az, çok sert çarpmada en çok.")]
    [Range(0f, 0.3f)] public float impactShrinkMin = 0.035f;
    [Range(0f, 0.3f)] public float impactShrinkMax = 0.12f;
    float lastImpactTime = -10f;

    [Header("Boyuta göre çarpanlar (yatay eksen = çap)")]
    // Büyük top yavaş hissettirmesin: azami hızı korur (hatta momentumla biraz artar),
    // ağırlığı ivme ve dönüşte hissedilir.
    public AnimationCurve maxSpeedBySize = new AnimationCurve(
        new Keyframe(0.4f, 0.95f), new Keyframe(1f, 1f), new Keyframe(1.6f, 1.05f),
        new Keyframe(2.6f, 1.1f), new Keyframe(3f, 1.1f));
    public AnimationCurve accelBySize = new AnimationCurve(
        new Keyframe(0.4f, 1.1f), new Keyframe(1f, 1f), new Keyframe(1.6f, 0.95f), new Keyframe(3f, 0.85f));
    public AnimationCurve steerBySize = new AnimationCurve(
        new Keyframe(0.4f, 0.8f), new Keyframe(0.8f, 1f), new Keyframe(1.6f, 0.92f), new Keyframe(3f, 0.7f));

    [Header("Bitiş sonrası otomatik pilot (köy yıkımı)")]
    [Tooltip("Otomatik pilotta hafif itiş (m/s²): top köyün içine doğru dümdüz yuvarlanmaya devam etsin.")]
    public float autopilotPush = 2f;

    [Header("Küçük kademe debuff")]
    [Tooltip("Küçükken direksiyona eklenen rastgele sapma (derece/sn).")]
    public float smallWobble = 35f;
    [Tooltip("Küçükken yol tutuş çarpanı.")]
    public float smallGripMultiplier = 0.5f;

    // ---- Dışarıya açık durum ----
    public float CurrentSize { get; private set; }
    public float TargetSize { get; private set; }
    public float Radius => CurrentSize * 0.5f;
    public SnowballTier Tier { get; private set; }
    public bool IsGrounded { get; private set; }
    public bool InSnowPile => piles.Count > 0;
    public float Speed { get; private set; }
    public float Heading => heading;
    public Vector3 Forward => Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
    /// <summary>Zemine paralel ileri yön (yokuşta aşağı eğik).</summary>
    public Vector3 GroundForward => IsGrounded ? Vector3.ProjectOnPlane(Forward, groundNormal).normalized : Forward;
    public float DistanceRolled { get; private set; }
    public bool CanThrow => Tier != SnowballTier.Kucuk;
    /// <summary>Çarpışmadan hemen önceki yatay hız (m/s).</summary>
    public float PreImpactSpeed => new Vector2(lastVelocity.x, lastVelocity.z).magnitude;
    public SnowballBuffs Buffs => buffs ? buffs : (buffs = GetComponent<SnowballBuffs>());
    /// <summary>Altındaki zemin türü (parkur pistinde buz/çamur).</summary>
    public TrackSurface Surface { get; private set; }
    /// <summary>true ise fizik bu makinede çalışmaz; durum ağdan gelir (online istemci).</summary>
    public bool IsRemote { get; private set; }

    // ---- Sahip yetkisi (online) ----
    // Her oyuncu kendi topunu KENDİ bilgisayarında sürer (IsRemote=false): tuşa basınca anında tepki, sunucudan
    // geri çekme yok. Sunucudaki kopya sahibin bildirdiği konumu takip eder (ServerFollower, IsRemote=true).
    // Oyun kararları (buff, yutma, puan) sunucuda kalır: LogicAuthority.
    /// <summary>Oyun kararları (buff verme, yutma, köy puanı) bu kopyada mı veriliyor? (online: sunucu)</summary>
    [NonSerialized] public bool LogicAuthority = true;
    /// <summary>
    /// Online, sahip yetkisi açık: bu top sahibinin bilgisayarında sürülüyor ve sunucu sadece takip ediyor.
    /// Düşünce geri dönüşü de burada yapılmalı (sunucudaki takipçi kopya düşüşe karar vermez).
    /// </summary>
    [NonSerialized] public bool OwnerDriven;
    /// <summary>Sunucuda, başka oyuncunun topunu takip eden kopya mı?</summary>
    [NonSerialized] public bool ServerFollower;
    /// <summary>Takipçi kopyada çağrılan etki (itiş, yavaşlama, boy) topun sahibine iletilir: tür, vektör, sayı.</summary>
    public Action<byte, Vector3, float> ForwardEffect;
    public const byte FxKick = 1, FxSlow = 2, FxSize = 3, FxNudge = 4, FxDeflect = 5;

    /// <summary>Uzak kopyada etki: takipçiyse sahibine ilet. true = burada uygulanmamalı.</summary>
    bool ForwardIfRemote(byte kind, Vector3 v, float a)
    {
        if (!IsRemote) return false;
        if (ServerFollower) ForwardEffect?.Invoke(kind, v, a);
        return true;
    }

    /// <summary>Sahnedeki tüm toplar (kar atma hedefi bulmak için).</summary>
    public static readonly List<SnowballController> All = new List<SnowballController>();

    /// <summary>Başka bir top tarafından yutuldu mu? (fizik durur, yutan top taşır)</summary>
    public bool Held { get; private set; }
    /// <summary>Yutan top içindekini taşırken azami hızı bununla çarpılır.</summary>
    [NonSerialized] public float carryMultiplier = 1f;
    /// <summary>AI VS: yapay zekânın oyuncuya göre ayarlanan hız çarpanı (oyuncular için hep 1).</summary>
    [NonSerialized] public float speedMultiplier = 1f;
    /// <summary>Başka bir topa değdi (yalnızca fiziğin çalıştığı yerde).</summary>
    public event Action<SnowballController> BallTouched;
    /// <summary>Anlık hız (yutulan topu fırlatırken yutanın hızı lazım).</summary>
    public Vector3 CurrentVelocity => Velocity;

    float growthCap = float.MaxValue, growthCapUntil = -1f;

    /// <summary>Kısa süre boyunca bu boyutun üstüne büyüme (alçak tavanlı tünelin içi her karede çağırır).</summary>
    public void CapGrowth(float cap)
    {
        growthCap = cap;
        growthCapUntil = Time.time + 0.25f;
    }

    float GrowthLimit => Time.time < growthCapUntil ? Mathf.Min(maxSize, Mathf.Max(minSize, growthCap)) : maxSize;

    /// <summary>Yutuldu/çıktı: çarpışma kapanır, sunucuda fizik durur (konumu yutan top verir).</summary>
    public void SetHeld(bool on)
    {
        if (Held == on) return;
        Held = on;
        col.enabled = !on;
        if (IsRemote && !ServerFollower) return;
        if (on)
        {
            Velocity = Vector3.zero;
            rb.isKinematic = true;
            steer = throttle = 0f;
        }
        else if (!Consumed) rb.isKinematic = false;
    }

    /// <summary>Yutulmuşken konumu yutan top belirler.</summary>
    public void MoveHeld(Vector3 position)
    {
        if ((IsRemote && !ServerFollower) || !Held) return;
        rb.position = position;
        transform.position = position;
    }

    /// <summary>Yavaşlama etkisi (engel/isabet) sürüyor mu?</summary>
    public bool IsSlowed => slowTimer > 0f;

    /// <summary>Düşüp başlangıca dönünce (online katman ışınlamayı senkronlamak için dinler).</summary>
    public event Action Respawned;

    /// <summary>(eski, yeni) kademe.</summary>
    public event Action<SnowballTier, SnowballTier> TierChanged;

    Rigidbody rb;
    SphereCollider col;
    float heading;
    float steerInput, throttleInput;   // ham girdi
    float steer, throttle;             // yumuşatılmış
    Vector3 groundNormal = Vector3.up;
    Vector3 spawnPosition;
    float airTime, stuckTime;
    float spawnHeading;
    float wobbleSeed;
    readonly HashSet<SnowPile> piles = new HashSet<SnowPile>();
    float slowTimer, slowMultiplier = 1f;
    bool autopilot;
    float autopilotYaw;
    SnowballBuffs buffs;
    int pathHint;
    float lastGroundedProgress;
    Vector3 lastVelocity; // çarpışmadan önceki hız (ezme sonrası geri vermek için)

    Vector3 Velocity
    {
#if UNITY_6000_0_OR_NEWER
        get => rb.linearVelocity;
        set { if (!rb.isKinematic) rb.linearVelocity = value; }
#else
        get => rb.velocity;
        set { if (!rb.isKinematic) rb.velocity = value; }
#endif
    }

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        col = GetComponent<SphereCollider>();
        col.radius = 0.5f;
        col.center = Vector3.zero;

        rb.useGravity = true;
        rb.freezeRotation = true;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
#if UNITY_6000_0_OR_NEWER
        rb.linearDamping = 0f;
        rb.angularDamping = 0f;
#else
        rb.drag = 0f;
        rb.angularDrag = 0f;
#endif

        heading = transform.eulerAngles.y;
        spawnPosition = transform.position;
        spawnHeading = heading;
        wobbleSeed = UnityEngine.Random.value * 100f;

        CurrentSize = TargetSize = Mathf.Clamp(startSize, minSize, maxSize);
        ApplyScale();
        Tier = ComputeTier(CurrentSize);
    }

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    /// <summary>steer: -1 sol .. +1 sağ, throttle: -1 fren .. +1 gaz.</summary>
    public void SetInput(float steerValue, float throttleValue)
    {
        steerInput = Mathf.Clamp(steerValue, -1f, 1f);
        throttleInput = Mathf.Clamp(throttleValue, -1f, 1f);
    }

    void FixedUpdate()
    {
        if ((IsRemote && !Predicted) || Consumed) return;
        float dt = Time.fixedDeltaTime;
        if (Held)
        {
            // Yutulmuş: hareket yok, sadece boyut (kar yutana geçtikçe küçülür)
            CurrentSize = Mathf.Lerp(CurrentSize, TargetSize, 1f - Mathf.Exp(-sizeLerpSpeed * dt));
            ApplyScale();
            UpdateTier();
            Speed = 0f;
            return;
        }
        float k = 1f - Mathf.Exp(-inputResponse * dt);
        steer = Mathf.Lerp(steer, autopilot ? 0f : steerInput, k);
        throttle = Mathf.Lerp(throttle, autopilot ? 0f : throttleInput, k);

        var path = TrackPath.Instance;
        bool fell = path ? path.IsFallen(rb.position, ref pathHint) : rb.position.y < fallResetY;
        // Güvenlik ağı: uzun süre havada ve hızla düşüyorsa (pistin dışına uçtu) ya da pistin en alt
        // noktasının çok altına indiyse yine düşmüş say. Eskiden bazı yerlerde top sonsuza kadar düşüyordu.
        airTime = IsGrounded ? 0f : airTime + dt;
        if (!fell && airTime > 3f && Velocity.y < -12f) fell = true;
        if (!fell && path && rb.position.y < path.LowestY - 25f) fell = true;
        if (!fell && rb.position.y < -500f) fell = true;
        // Takıldı: pistin dışına düşüp bir yere oturdu (zemin sayılmayan arazi, uçurum dibi, duvar arkası)
        // ve kontrol tutmuyor → biraz bekleyip son checkpoint'e dön. Telefonla sağ-sol yapınca sadece kamera
        // dönüyordu çünkü top "yerde" sayılmadığı için hiç sürülemiyordu.
        bool stuckOff = !IsGrounded && Velocity.magnitude < 2.5f;
        bool outside = path && path.IsOutside(rb.position, ref pathHint, 2.5f);
        stuckTime = stuckOff || outside ? stuckTime + dt : 0f;
        if (!fell && !autopilot && stuckTime > (outside ? 1.2f : 1.8f)) fell = true;
        if (fell) { airTime = 0f; stuckTime = 0f; }
        if (fell)
        {
            // Tahminde (eski sunucu yetkili mod) düşüşe sunucu karar verir, ışınlamayı uzlaştırma yakalar.
            // Sahip yetkisinde ise sunucu sadece takip eder: geri dönüşü sahip kendisi yapar (yoksa top sonsuza düşer).
            if (!Predicted || OwnerDriven) RespawnAfterFall();
            return;
        }

        IsGrounded = CheckGround(out groundNormal);
        Surface = path && IsGrounded ? path.SurfaceAt(rb.position, ref pathHint) : TrackSurface.Kar;
        if (path && IsGrounded) lastGroundedProgress = path.Progress(rb.position, ref pathHint);
        var bf = Buffs;
        bool slippery = Surface == TrackSurface.Buz || (bf && bf.Slippery);

        // --- Yön ---
        float steerMul = steerBySize.Evaluate(CurrentSize);
        float wobble = 0f;
        if (Tier == SnowballTier.Kucuk)
            wobble = (Mathf.PerlinNoise(Time.time * 1.3f, wobbleSeed) - 0.5f) * 2f * smallWobble;
        float headingDelta = (steer * turnSpeed * steerMul + wobble) * dt;
        if (autopilot) headingDelta = Mathf.DeltaAngle(heading, autopilotYaw) * Mathf.Min(1f, 3f * dt); // dümdüz
        else if (!IsGrounded) headingDelta *= 0.2f;   // havada dümen neredeyse yok (top dönmeden yön dönmesin)
        heading += headingDelta;
        if (!autopilot) KeepHeadingOnBall(path);

        // --- Hız ---
        Vector3 v = Velocity;
        Vector3 n = IsGrounded ? groundNormal : Vector3.up;

        // Arcade dönüş: hızı da yönle birlikte çevir (dönerken hız kaybetmeden, kaymadan).
        float turnCarry = slippery ? arcadeTurn * 0.25f : arcadeTurn; // buzda kayar
        if (IsGrounded && turnCarry > 0f && Mathf.Abs(headingDelta) > 0f)
            v = Quaternion.AngleAxis(headingDelta * turnCarry, n) * v;
        Vector3 fwd = Vector3.ProjectOnPlane(Forward, n).normalized;
        Vector3 right = Vector3.Cross(n, fwd);

        float fwdSpeed = Vector3.Dot(v, fwd);
        float sideSpeed = Vector3.Dot(v, right);
        float normalSpeed = Vector3.Dot(v, n);

        if (IsGrounded)
        {
            float maxSpeed = baseMaxSpeed * maxSpeedBySize.Evaluate(CurrentSize);
            if (slowTimer > 0f) maxSpeed *= slowMultiplier;
            maxSpeed *= carryMultiplier * speedMultiplier;
            if (piles.Count > 0) maxSpeed *= PileSpeedFactor();
            if (bf) maxSpeed *= bf.SpeedMultiplier;
            if (Surface == TrackSurface.Buz) maxSpeed *= 1.2f;      // GDD: buzda hız artar
            if (Surface == TrackSurface.Camur) maxSpeed *= 0.75f;   // çamur yavaşlatır
            float accel = acceleration * accelBySize.Evaluate(CurrentSize) * (bf ? bf.AccelMultiplier : 1f);
            float push = autoForwardAccel + Mathf.Max(0f, throttle) * accel + (autopilot ? autopilotPush : 0f);

            if (fwdSpeed > maxSpeed)
                fwdSpeed = Mathf.MoveTowards(fwdSpeed, maxSpeed, overspeedDeceleration * dt);
            else
                fwdSpeed = Mathf.Min(fwdSpeed + push * dt, maxSpeed);

            if (throttle < -0.05f)
                fwdSpeed = Mathf.MoveTowards(fwdSpeed, 0f, brakeDeceleration * -throttle * dt);
            else if (push < 0.01f)
                fwdSpeed = Mathf.MoveTowards(fwdSpeed, 0f, coastDeceleration * dt);

            fwdSpeed = Mathf.Max(fwdSpeed, 0f); // geri vites yok

            float grip = lateralGrip * (Tier == SnowballTier.Kucuk ? smallGripMultiplier : 1f);
            if (slippery) grip *= 0.15f; // GDD: buzda kontrol azalır
            sideSpeed = Mathf.Lerp(sideSpeed, 0f, 1f - Mathf.Exp(-grip * dt));

            Velocity = fwd * fwdSpeed + right * sideSpeed + n * normalSpeed;
        }

        rb.AddForce(Vector3.down * (IsGrounded ? extraGravity : airExtraGravity), ForceMode.Acceleration);
        if (slowTimer > 0f) slowTimer -= dt;
        lastVelocity = Velocity;

        Vector3 planar = Vector3.ProjectOnPlane(Velocity, n);
        Speed = planar.magnitude;

        // Tahmin modunda boyut sunucudan gelir; büyüme/küçülme burada hesaplanmaz.
        // Sahip yetkisinde (online) boyu topu süren oyuncu hesaplar; sunucu bildirdiği boyu kopyalar.
        if (Predicted && !OwnerDriven) { UpdateTier(); return; }

        // --- Büyüme ---
        if (IsGrounded)
        {
            float dist = Speed * dt;
            DistanceRolled += dist;
            float mult = growthMultiplier * PileMultiplier() * (bf ? bf.GrowthMultiplier : 1f);
            if (Surface == TrackSurface.Camur)
                TargetSize = Mathf.Max(minSize, TargetSize - 0.12f * dt); // GDD: çamurda sürekli erime
            else if (TargetSize < GrowthLimit && !autopilot) // köyde (otomatik pilot) büyümez, yıktıkça erir
                TargetSize = Mathf.Min(GrowthLimit, TargetSize + growthPerMeter * mult * dist);
        }

        float prevSize = CurrentSize;
        CurrentSize = Mathf.Lerp(CurrentSize, TargetSize, 1f - Mathf.Exp(-sizeLerpSpeed * dt));
        // Ölçek boyla hep aynı olsun: ağdan gelen eski bir ölçek kalırsa top zemini "göremiyor",
        // büyümüyor ve sürülemiyordu (host dışındaki oyuncuda boy 1.20'de takılı kalıyordu).
        if (Mathf.Abs(transform.localScale.x - CurrentSize) > 0.001f) ApplyScale();
        if (!Mathf.Approximately(prevSize, CurrentSize))
        {
            ApplyScale();
            // Büyürken top zemine gömülmesin: yarıçap farkı kadar yukarı it.
            float grow = (CurrentSize - prevSize) * 0.5f;
            if (grow > 0f && IsGrounded)
                rb.position += n * grow;
        }

        UpdateTier();
    }

    // ---------------- Boyut API'si (engeller, kar atma, buff'lar kullanacak) ----------------

    /// <summary>Hedef boyutu yüzde olarak büyüt (0.1 = %10). Tavanı aşmaz.</summary>
    public void Grow(float fraction) => SetSize(TargetSize * (1f + fraction));

    /// <summary>Hedef boyutu yüzde olarak küçült (0.08 = %8, kar atma).</summary>
    public void Shrink(float fraction) => SetSize(TargetSize * (1f - fraction));

    public void SetSize(float size)
    {
        // Takipçi kopya: boyu sahip belirler, değişimi ona ilet (yutulmuşken boyu sunucu yönetir)
        if (IsRemote && ServerFollower && !Held) { ForwardEffect?.Invoke(FxSize, Vector3.zero, size - TargetSize); return; }
        // Alçak tavanlı tünelde dışarıdan büyütme (yığın, buff, yutma) de tavanı geçmesin; küçülme serbest.
        if (size > TargetSize) size = Mathf.Min(size, Mathf.Max(TargetSize, GrowthLimit));
        TargetSize = Mathf.Clamp(size, minSize, maxSize);
    }

    /// <summary>
    /// Yavaşlat: hız anında speedKeep ile çarpılır, duration boyunca azami hız da düşük kalır.
    /// (0.7 = hızın %70'i kalır.)
    /// </summary>
    public void ApplySlow(float speedKeep, float duration)
    {
        if (ForwardIfRemote(FxSlow, new Vector3(speedKeep, duration, 0f), 0f)) return;
        Vector3 v = Velocity;
        Velocity = new Vector3(v.x * speedKeep, v.y, v.z * speedKeep);
        if (slowTimer <= 0f || speedKeep < slowMultiplier) slowMultiplier = speedKeep;
        slowTimer = Mathf.Max(slowTimer, duration);
    }

    /// <summary>Engel ezilince çarpışmanın yediği hızı geri ver.</summary>
    public void RestoreVelocity(float keep)
    {
        if (IsRemote) return;
        Velocity = new Vector3(lastVelocity.x * keep, Velocity.y, lastVelocity.z * keep);
    }

    void OnCollisionEnter(Collision collision)
    {
        if (Held) return;
        var otherBall = collision.collider.GetComponentInParent<SnowballController>();
        // Toplar arası temas (yutma kararı) oyun kararını veren kopyada: online'da sunucu
        if (LogicAuthority && otherBall && otherBall != this) BallTouched?.Invoke(otherBall);
        if (IsRemote || Held) return; // değdiği top bizi yuttuysa çarpma sayılmasın
        float before = TargetSize;
        var obstacle = collision.collider.GetComponentInParent<Obstacle>();
        if (obstacle) obstacle.HandleHit(this);
        if (TargetSize < before - 0.0001f) { lastImpactTime = Time.time; return; } // engel zaten küçülttü
        ImpactShrink(collision);
    }

    // Buz duvarına yaslanıp takıldıysa en yakın boşluğa doğru kaydır (yokuş aşağı hep duvara yuvarlanıyordu).
    void OnCollisionStay(Collision collision)
    {
        if (Held || Consumed || autopilot) return;
        if (IsRemote) return; // karar sunucuda (tahmindeki istemci düzeltmeyle yakalar)
        if (Speed > 4f) return; // hâlâ hareket ediyor: takılmamış
        var obstacle = collision.collider.GetComponentInParent<Obstacle>();
        if (obstacle && obstacle.type == ObstacleType.BuzDuvar) obstacle.GuideToGap(this, false);
    }

    /// <summary>
    /// Her sert çarpmada top biraz küçülür (duvar, ezilen engel, başka top, rampa kenarı...).
    /// Küçülme ağdan herkese gider; SnowballFX küçülmeyi görünce çevresinden kar parçaları fırlatır.
    /// </summary>
    void ImpactShrink(Collision collision)
    {
        if (Time.time - lastImpactTime < 0.35f || collision.contactCount == 0) return;
        Vector3 n = collision.GetContact(0).normal;
        if (n.y > 0.65f) return;                         // yere iniş: çarpma sayılmaz
        float impact = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, n));
        if (impact < impactMinSpeed) return;
        lastImpactTime = Time.time;
        Shrink(Mathf.Lerp(impactShrinkMin, impactShrinkMax, Mathf.InverseLerp(impactMinSpeed, 22f, impact)));
    }

    [Tooltip("Topun baktığı yön gerçek gidişinden en fazla bu kadar (derece) kopabilir. Kamera bu yöne bakar.")]
    public float maxHeadingSlip = 35f;
    [Tooltip("Parkurda topun yönü pistin yönünden en fazla bu kadar (derece) sapabilir (ters dönüp kamerayı çevirmesin).")]
    public float maxTrackAngle = 80f;

    /// <summary>
    /// Direksiyon topu yönetir, kamerayı değil: topun yönü (kamera bunu takip eder) topun gerçek gidişinden
    /// fazla kopmaz ve pistte geriye dönmez. Telefon eğimi sürekli küçük bir direksiyon yollar; eskiden top
    /// havadayken / buzda kayarken yön dönmeye devam ediyor, top düz giderken kamera kendi kendine dönüyordu.
    /// </summary>
    void KeepHeadingOnBall(TrackPath path)
    {
        Vector3 v = Velocity;
        v.y = 0f;
        if (v.sqrMagnitude > 9f)
        {
            float velYaw = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
            float d = Mathf.DeltaAngle(velYaw, heading);
            if (Mathf.Abs(d) > maxHeadingSlip) heading = velYaw + Mathf.Sign(d) * maxHeadingSlip;
        }
        if (path && path.yaws.Length > 0 && !path.IsFallen(rb.position, ref pathHint))
        {
            float trackYaw = path.YawAt(rb.position, ref pathHint);
            float d = Mathf.DeltaAngle(trackYaw, heading);
            if (Mathf.Abs(d) > maxTrackAngle) heading = trackYaw + Mathf.Sign(d) * maxTrackAngle;
        }
    }

    /// <summary>Düşünce: başlangıca dön, boyutun bir kısmını kaybet.</summary>
    public void RespawnAfterFall()
    {
        Velocity = Vector3.zero;
        Vector3 pos = spawnPosition;
        float yaw = spawnHeading;
        // Parkurda: son geçilen checkpoint'e dön (GDD).
        if (TrackPath.Instance && TrackPath.Instance.RespawnPoint(lastGroundedProgress, out Vector3 cp, out float cpYaw))
        {
            pos = cp + Vector3.up * (Radius + 0.3f);
            yaw = cpYaw;
        }
        rb.position = pos;
        transform.position = pos;
        heading = yaw;
        slowTimer = 0f;
        Shrink(fallShrink);
        Respawned?.Invoke();
    }

    /// <summary>Otomatik pilot: oyuncu kontrolü yok, top verilen yöne dümdüz gider (bitişten sonra köy).</summary>
    public void SetAutopilot(bool on, float yaw)
    {
        autopilot = on;
        autopilotYaw = yaw;
    }

    public bool Autopilot => autopilot;

    /// <summary>Hızı bir oranla düşür (köyde bir şey yıkınca). Yavaşlama süresi bırakmaz.</summary>
    public void Nudge(float keep)
    {
        if (ForwardIfRemote(FxNudge, Vector3.zero, keep)) return;
        Vector3 v = Velocity;
        Velocity = new Vector3(v.x * keep, v.y, v.z * keep);
    }

    /// <summary>Topu verilen yöne çevir ve bu hızla o yöne savur (tünel ağzından sekmek gibi).</summary>
    public void Deflect(Vector3 direction, float speed)
    {
        if (Held || ForwardIfRemote(FxDeflect, direction, speed)) return;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f) return;
        direction.Normalize();
        heading = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
        Vector3 v = Velocity;
        Velocity = direction * speed + Vector3.up * Mathf.Max(0f, v.y);
    }

    /// <summary>Anlık itiş (Turbo).</summary>
    public void Kick(Vector3 velocityChange)
    {
        if (ForwardIfRemote(FxKick, velocityChange, 0f)) return;
        Velocity += velocityChange;
    }

    // ---------------- Köyde erime ----------------

    /// <summary>Köyde yıka yıka tamamen eridi: görünmez, hareket etmez (yeni yarışta geri gelir).</summary>
    public bool Consumed { get; private set; }
    /// <summary>Eriyip yok olduğu an (yerel olay: efekt/ses için).</summary>
    public event Action ConsumedNow;
    readonly List<Renderer> hiddenRenderers = new List<Renderer>();

    /// <summary>Köyde bir şey yıkınca boyut kaybı (yetkili tarafta). Minimuma inince top yok olur.</summary>
    public void Erode(float meters)
    {
        if (IsRemote || Consumed) return;
        TargetSize = TargetSize - meters;
        if (TargetSize <= minSize + 0.001f) SetConsumed(true);
        else TargetSize = Mathf.Max(minSize, TargetSize);
    }

    /// <summary>Erimiş/normal durumu uygula (ağda istemciler de bunu çağırır).</summary>
    public void SetConsumed(bool on)
    {
        if (Consumed == on) return;
        Consumed = on;
        if (on)
        {
            hiddenRenderers.Clear();
            foreach (var r in GetComponentsInChildren<Renderer>())
                if (r.enabled) { r.enabled = false; hiddenRenderers.Add(r); }
        }
        else
        {
            foreach (var r in hiddenRenderers) if (r) r.enabled = true;
            hiddenRenderers.Clear();
        }
        if (on)
        {
            Speed = 0f;
            if (!IsRemote)
            {
                Velocity = Vector3.zero;
                CurrentSize = TargetSize = minSize;
                rb.isKinematic = true;
            }
            // Son "puf": kar patlaması + ses + sarsıntı
            SnowFX.Burst(transform.position, Mathf.Max(0.6f, Radius) * 2.5f, 40);
            SoundBank.Play(SoundBank.Sfx.Break, transform.position, 0.9f, 0.7f);
            if (SnowballCamera.Main && SnowballCamera.Main.target == this) SnowballCamera.Main.AddShake(0.25f);
            ConsumedNow?.Invoke();
        }
        else if (!IsRemote) rb.isKinematic = false;
    }

    public void ResetBall()
    {
        SetHeld(false);
        carryMultiplier = 1f;
        growthCapUntil = -1f;
        SetConsumed(false);
        autopilot = false;
        lastGroundedProgress = 0f;
        if (Buffs) Buffs.ResetAll();
        Velocity = Vector3.zero;
        rb.position = spawnPosition;
        transform.position = spawnPosition;
        heading = spawnHeading;
        steer = throttle = 0f;
        slowTimer = 0f;
        CurrentSize = TargetSize = Mathf.Clamp(startSize, minSize, maxSize);
        DistanceRolled = 0f;
        ApplyScale();
        UpdateTier();
    }

    /// <summary>Tanıtım klibi: topu boyu ve hızıyla birlikte bir yere ışınla (sahne kurmak için).</summary>
    public void Place(Vector3 position, float yaw, float speedMps, float sizeMeters)
    {
        autopilot = false;
        slowTimer = 0f;
        steer = throttle = 0f;
        growthCapUntil = -1f;
        heading = yaw;
        CurrentSize = TargetSize = Mathf.Clamp(sizeMeters, minSize, maxSize);
        ApplyScale();
        UpdateTier();
        rb.position = position;
        transform.position = position;
        Velocity = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * speedMps;
        if (!rb.isKinematic) rb.angularVelocity = Vector3.zero;
        lastVelocity = Velocity;
    }

    /// <summary>Başlangıç noktası (online'da her oyuncunun kendi sırası).</summary>
    public void SetSpawnPoint(Vector3 position, float spawnYaw)
    {
        spawnPosition = position;
        spawnHeading = spawnYaw;
        heading = spawnYaw;
    }

    // ---------------- Online ----------------

    public void SetRemote(bool remote)
    {
        IsRemote = remote;
        if (!remote || !rb) return;
        // İstemcide topu NetworkTransform taşır. Rigidbody kinematik olmazsa yerel fizik (yerçekimi, çarpışma)
        // her karede ağdan gelen konumla kavga eder: top titrer, takılır, "donuyor" gibi görünür.
        Velocity = Vector3.zero;
        if (!rb.isKinematic) rb.angularVelocity = Vector3.zero;
        rb.isKinematic = true;
        rb.interpolation = RigidbodyInterpolation.None;
    }

    // ---------------- İstemci tahmini (kendi topun) ----------------
    // Host dışındaki oyuncuda kendi topu yerelde de simüle edilir: tuşa basınca top ANINDA tepki verir,
    // ağ gecikmesini beklemez. Oyun kararları (engel, büyüme, buff, yutma, puan) yine sunucuda kalır;
    // SnowballNetwork sunucunun konumuyla farkı yumuşakça kapatır, büyük farkta ışınlar.

    /// <summary>Bu makine (istemci) kendi topunu tahminle mi hareket ettiriyor?</summary>
    public bool Predicted { get; private set; }

    public void SetPredicted(bool on)
    {
        Predicted = on;
        if (!rb) return;
        if (on)
        {
            rb.isKinematic = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        }
        else
        {
            if (!rb.isKinematic) Velocity = Vector3.zero;
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.None;
        }
    }

    /// <summary>Tahminde: boyutu sunucudan al (ölçek + kademe).</summary>
    public void ApplyServerSize(float size)
    {
        if (Mathf.Approximately(size, CurrentSize) && Mathf.Approximately(size, TargetSize)) return;
        CurrentSize = TargetSize = size;
        ApplyScale();
        UpdateTier();
    }

    /// <summary>Tahminde: sunucuyla farkı kapatmak için küçük düzeltme.</summary>
    public void CorrectPredicted(Vector3 positionDelta, Vector3 targetVelocity, float velocityBlend, float targetHeading, float headingBlend)
    {
        if (!Predicted) return;
        rb.position += positionDelta;
        if (velocityBlend > 0f) Velocity = Vector3.Lerp(Velocity, targetVelocity, velocityBlend);
        if (headingBlend > 0f) heading = Mathf.LerpAngle(heading, targetHeading, headingBlend);
    }

    /// <summary>Tahminde: fark çok büyükse (ışınlanma, düşüş, sıfırlama) doğrudan sunucunun durumuna geç.</summary>
    public void SnapPredicted(Vector3 position, Vector3 velocity, float targetHeading)
    {
        if (!Predicted) return;
        rb.position = position;
        transform.position = position;
        Velocity = velocity;
        heading = targetHeading;
    }

    /// <summary>İstemcide: sunucudan gelen durumu uygula (ölçeği NetworkTransform taşır).</summary>
    public void ApplyRemoteState(float size, float remoteHeading, float speed)
    {
        CurrentSize = TargetSize = size;
        heading = remoteHeading;
        Speed = speed;
        UpdateTier();
    }

    // ---------------- Kar yığını ----------------

    public void EnterSnowPile(SnowPile pile) { if (pile) piles.Add(pile); }
    public void ExitSnowPile(SnowPile pile) { piles.Remove(pile); }

    float PileSpeedFactor()
    {
        float f = 1f;
        foreach (var p in piles) if (p) f = Mathf.Min(f, p.speedFactor);
        return f;
    }

    float PileMultiplier()
    {
        if (piles.Count == 0) return 1f;
        piles.RemoveWhere(p => p == null || !p.isActiveAndEnabled);
        float m = 1f;
        foreach (var p in piles) m = Mathf.Max(m, p.growthMultiplier);
        return m;
    }

    // ---------------- Yardımcılar ----------------

    void ApplyScale()
    {
        transform.localScale = Vector3.one * CurrentSize;
        rb.mass = baseMass * CurrentSize * CurrentSize;
    }

    bool CheckGround(out Vector3 normal)
    {
        float r = Radius;
        // Kendi collider'ı başlangıçta örtüştüğü için SphereCast onu yok sayar.
        if (Physics.SphereCast(rb.position, r * 0.9f, Vector3.down, out RaycastHit hit,
                r * 0.1f + 0.15f, groundMask, QueryTriggerInteraction.Ignore))
        {
            normal = hit.normal;
            return true;
        }
        // Yedek: top zemine biraz gömülmüşse küre taraması zemini başta örtüştüğü için görmez.
        // Merkezden aşağı ışın gönder (kendi collider'ının içinden başladığı için onu saymaz).
        if (Physics.Raycast(rb.position, Vector3.down, out hit, r + 0.3f, groundMask, QueryTriggerInteraction.Ignore)
            && !hit.collider.GetComponentInParent<SnowballController>())
        {
            normal = hit.normal;
            return true;
        }
        normal = Vector3.up;
        return false;
    }

    SnowballTier ComputeTier(float size)
    {
        if (size < smallBelow) return SnowballTier.Kucuk;
        if (size >= giantFrom) return SnowballTier.Dev;
        if (size >= largeFrom) return SnowballTier.Buyuk;
        return SnowballTier.Orta;
    }

    void UpdateTier()
    {
        var newTier = ComputeTier(CurrentSize);
        if (newTier == Tier) return;
        var old = Tier;
        Tier = newTier;
        TierChanged?.Invoke(old, newTier);
    }
}
