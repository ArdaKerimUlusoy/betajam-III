using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Kar atma (GDD): topundan bir parça koparıp ileri fırlatırsın.
/// - Her atış topu %8 küçültür, Küçük kademede atılamaz, atışlar arası 1,5 sn.
/// - İsabet: rakip 1 sn yavaşlar ve %5 küçülür.
/// - Hafif nişan yardımı: öndeki en yakın rakibe doğru kıvrılır.
/// Yetkili taraf (sunucu / çevrimdışı) isabeti hesaplar; istemciler sadece görüntüyü oynatır.
/// </summary>
[RequireComponent(typeof(SnowballController))]
public class SnowballThrower : MonoBehaviour
{
    [Header("Atış")]
    [Range(0f, 1f)] public float shrinkPerThrow = 0.08f;
    public float cooldown = 1.5f;
    public float speed = 32f;
    public float lifetime = 2.5f;
    public float projectileSize = 0.4f;

    [Header("İsabet")]
    [Range(0f, 1f)] public float hitShrink = 0.05f;
    [Range(0f, 1f), Tooltip("İsabet alanın hızının ne kadarı kalır.")]
    public float hitSpeedKeep = 0.5f;
    public float hitSlowDuration = 1f;
    [Tooltip("İsabet için ek tolerans (m) — biraz cömert olsun.")]
    public float hitTolerance = 0.5f;

    [Header("Nişan yardımı")]
    public float aimConeDegrees = 35f;
    public float aimRange = 60f;
    [Tooltip("Hedefe doğru dönme hızı (derece/sn).")]
    public float homingDegreesPerSecond = 90f;

    public float CooldownRemaining => Mathf.Max(0f, nextThrowTime - Time.time);
    public bool CanThrowNow => ball.CanThrow && CooldownRemaining <= 0f;

    /// <summary>Yetkili tarafta atış oluşunca: (id, konum, hız, hedef).</summary>
    public event Action<int, Vector3, Vector3, SnowballController, byte> Thrown;
    /// <summary>Her makinede (görüntü oluşunca): ses/efekt için.</summary>
    public event Action<Vector3> Launched;

    /// <summary>0 = normal kar, 1 = Güdümlü Kartopu (buff).</summary>
    public const byte KindNormal = 0, KindHoming = 1;

    [Header("Güdümlü Kartopu (buff)")]
    public float homingBuffDegreesPerSecond = 360f;
    public float homingBuffLifetime = 4f;
    /// <summary>Yetkili tarafta atış bitince: (id, konum, isabet etti mi).</summary>
    public event Action<int, Vector3, bool> Ended;
    /// <summary>Herhangi bir atılan kar bitti (her makinede): atan, yer, isabet mi. Geri bildirim için.</summary>
    public static event Action<SnowballThrower, Vector3, bool> AnyEnded;

    [Header("Zemin takibi")]
    [Tooltip("Kar zeminden bu yükseklikte uçar (yokuşta da yere paralel gider).")]
    public float minHoverHeight = 0.5f;

    class Projectile
    {
        public int id;
        public Vector3 position, velocity; // velocity yataydır; yükseklik zeminden hesaplanır
        public float hover, fallSpeed;
        public SnowballController target;
        public float age;
        public bool authoritative;
        public byte kind;
        public GameObject visual;
    }

    SnowballController ball;
    readonly List<Projectile> projectiles = new List<Projectile>();
    readonly RaycastHit[] hits = new RaycastHit[8];
    float nextThrowTime;
    int nextId;
    static Material projectileMat;

    /// <summary>
    /// Atılan kar: parlak beyaz, hafif kendi ışığı olan malzeme (gölgede de taş gibi gri görünmesin).
    /// </summary>
    static Material MakeSnowMaterial()
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (!shader) shader = Shader.Find("Standard");
        var snow = new Color(0.98f, 0.99f, 1f);
        var m = new Material(shader) { name = "AtilanKar", color = snow };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", snow);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.2f);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.2f);
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", new Color(0.42f, 0.46f, 0.54f));
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        return m;
    }

    void Awake() => ball = GetComponent<SnowballController>();

    // ---------------- Yetkili taraf ----------------

    /// <summary>Atışı dene (sunucu ya da çevrimdışı). Başarılıysa true.</summary>
    public bool TryThrow()
    {
        if (!CanThrowNow) return false;
        nextThrowTime = Time.time + cooldown;
        var buffs = ball.Buffs;
        if (!(buffs && buffs.FreeThrows)) ball.Shrink(shrinkPerThrow); // Sınırsız Kar: küçültmez

        Vector3 fwd = ball.Forward; // yatay
        Vector3 start = transform.position + ball.GroundForward * (ball.Radius + 0.5f);
        Vector3 planarVel = GetVelocity(); planarVel.y = 0f;
        float forwardSpeed = Mathf.Max(0f, Vector3.Dot(planarVel, fwd));
        Vector3 velocity = fwd * (speed + forwardSpeed);
        var target = FindTarget(fwd);

        var p = Spawn(nextId++, start, velocity, target, KindNormal, authoritative: true);
        Thrown?.Invoke(p.id, start, velocity, target, KindNormal);
        return true;
    }

    /// <summary>Güdümlü Kartopu buff'ı: bekleme/küçülme yok, hedefe sıkıca kilitlenir.</summary>
    public void FireHoming(SnowballController target)
    {
        Vector3 fwd = ball.Forward;
        Vector3 start = transform.position + ball.GroundForward * (ball.Radius + 0.5f) + Vector3.up * 0.3f;
        Vector3 planarVel = GetVelocity(); planarVel.y = 0f;
        Vector3 velocity = fwd * (speed + Mathf.Max(0f, Vector3.Dot(planarVel, fwd)));
        var p = Spawn(nextId++, start, velocity, target, KindHoming, authoritative: true);
        Thrown?.Invoke(p.id, start, velocity, target, KindHoming);
    }

    SnowballController FindTarget(Vector3 fwd)
    {
        SnowballController best = null;
        float bestDist = aimRange;
        foreach (var other in SnowballController.All)
        {
            if (other == ball) continue;
            Vector3 to = other.transform.position - transform.position;
            to.y = 0f;
            float d = to.magnitude;
            if (d < 0.1f || d > bestDist) continue;
            if (Vector3.Angle(fwd, to) > aimConeDegrees) continue;
            best = other;
            bestDist = d;
        }
        return best;
    }

    // ---------------- İstemci (sadece görüntü) ----------------

    public void SpawnVisual(int id, Vector3 position, Vector3 velocity, SnowballController target, byte kind) =>
        Spawn(id, position, velocity, target, kind, authoritative: false);

    public void EndVisual(int id, Vector3 position, bool hit)
    {
        int i = projectiles.FindIndex(p => p.id == id);
        if (i >= 0) Remove(i, position, hit, raiseEvent: false);
        else SnowPuff.Spawn(position, hit ? 1.6f : 0.8f);
    }

    // ---------------- Simülasyon ----------------

    Projectile Spawn(int id, Vector3 position, Vector3 velocity, SnowballController target, byte kind, bool authoritative)
    {
        velocity.y = 0f;
        float hover = Mathf.Max(minHoverHeight, GroundY(position, out float gy) ? position.y - gy : ball.Radius);
        var p = new Projectile { id = id, position = position, velocity = velocity, target = target,
                                 authoritative = authoritative, hover = hover, kind = kind };
        p.visual = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        p.visual.name = "AtilanKar";
        Destroy(p.visual.GetComponent<Collider>());
        p.visual.transform.localScale = Vector3.one * projectileSize;
        p.visual.transform.position = position;
        var r = p.visual.GetComponent<Renderer>();
        if (!projectileMat) projectileMat = MakeSnowMaterial();
        if (projectileMat) r.sharedMaterial = projectileMat;
        if (kind == KindHoming)
        {
            // Kırmızı aura (GDD: Güdümlü = kırmızı)
            r.material.color = SnowballBuffs.Colors[(int)BuffType.GudumluKartopu];
            p.visual.transform.localScale = Vector3.one * projectileSize * 1.6f;
        }
        projectiles.Add(p);
        Launched?.Invoke(position);
        return p;
    }

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        for (int i = projectiles.Count - 1; i >= 0; i--)
        {
            var p = projectiles[i];
            p.age += dt;

            // Nişan yardımı: hedefe doğru yavaşça kıvrıl.
            if (p.target && p.target.isActiveAndEnabled)
            {
                Vector3 to = p.target.transform.position - p.position;
                to.y = 0f; // sadece yatayda kıvrıl; yüksekliği zemin belirler
                if (to.sqrMagnitude > 0.01f)
                {
                    float spd = p.velocity.magnitude;
                    Vector3 dir = Vector3.RotateTowards(p.velocity / spd, to.normalized,
                        (p.kind == KindHoming ? homingBuffDegreesPerSecond : homingDegreesPerSecond) * Mathf.Deg2Rad * dt, 0f);
                    p.velocity = dir * spd;
                }
            }

            // Bir sonraki konum: yatayda ilerle, yüksekliği zeminden al (yoksa düş).
            Vector3 next = p.position + p.velocity * dt;
            if (GroundY(next, out float groundY) && next.y - groundY < p.hover + 3f)
            {
                next.y = groundY + p.hover;
                p.fallSpeed = 0f;
            }
            else
            {
                p.fallSpeed += 20f * dt;
                next.y -= p.fallSpeed * dt;
            }
            Vector3 step = next - p.position;
            if (p.authoritative && CheckHit(p, step, out Vector3 hitPos, out SnowballController victim))
            {
                if (victim)
                {
                    var vb = victim.Buffs;
                    if (!(vb && vb.TryAbsorbHit())) // Buz Zırhı emer
                    {
                        if (p.kind != KindHoming) victim.Shrink(hitShrink);
                        victim.ApplySlow(hitSpeedKeep, hitSlowDuration);
                    }
                }
                Remove(i, hitPos, victim != null, raiseEvent: true);
                continue;
            }

            p.position += step;
            if (p.visual) p.visual.transform.position = p.position;

            if (p.age >= (p.kind == KindHoming ? homingBuffLifetime : lifetime))
            {
                if (p.authoritative) Remove(i, p.position, false, raiseEvent: true);
                else if (p.age >= Mathf.Max(lifetime, homingBuffLifetime) + 1f) Remove(i, p.position, false, raiseEvent: false); // sunucudan haber gelmezse
            }
        }
    }

    bool CheckHit(Projectile p, Vector3 step, out Vector3 hitPos, out SnowballController victim)
    {
        victim = null;
        hitPos = p.position;

        // 1) Yakınlık: toplara karşı cömert kontrol.
        foreach (var other in SnowballController.All)
        {
            if (other == ball) continue;
            float reach = other.Radius + projectileSize * 0.5f + hitTolerance;
            if (DistanceToSegment(other.transform.position, p.position, p.position + step) <= reach)
            {
                victim = other;
                hitPos = other.transform.position;
                return true;
            }
        }

        // 2) Zemin / engel.
        float len = step.magnitude;
        if (len < 0.0001f) return false;
        int n = Physics.SphereCastNonAlloc(p.position, projectileSize * 0.5f, step / len, hits, len,
            ~0, QueryTriggerInteraction.Ignore);
        for (int k = 0; k < n; k++)
        {
            var hc = hits[k].collider;
            if (hc.GetComponentInParent<SnowballController>() == ball) continue; // kendime çarpma
            hitPos = hits[k].distance > 0f ? hits[k].point : p.position;
            return true;
        }
        return false;
    }

    readonly RaycastHit[] groundHits = new RaycastHit[6];

    /// <summary>Noktanın altındaki zemin yüksekliği (toplar yok sayılır).</summary>
    bool GroundY(Vector3 point, out float y)
    {
        y = 0f;
        int n = Physics.RaycastNonAlloc(point + Vector3.up * 3f, Vector3.down, groundHits, 12f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        bool found = false;
        for (int k = 0; k < n; k++)
        {
            if (groundHits[k].collider.GetComponentInParent<SnowballController>()) continue;
            if (groundHits[k].distance < best) { best = groundHits[k].distance; y = groundHits[k].point.y; found = true; }
        }
        return found;
    }

    static float DistanceToSegment(Vector3 point, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        float t = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector3.Dot(point - a, ab) / ab.sqrMagnitude) : 0f;
        return Vector3.Distance(point, a + ab * t);
    }

    void Remove(int index, Vector3 position, bool hit, bool raiseEvent)
    {
        var p = projectiles[index];
        projectiles.RemoveAt(index);
        if (p.visual)
        {
            if (p.kind == KindHoming) Destroy(p.visual.GetComponent<Renderer>().material);
            Destroy(p.visual);
        }
        SnowPuff.Spawn(position, hit ? 1.6f : 0.8f);
        SnowFX.Burst(position, hit ? 1f : 0.5f, hit ? 30 : 12);
        SoundBank.Play(SoundBank.Sfx.Splat, position, hit ? 1f : 0.5f);
        if (raiseEvent) Ended?.Invoke(p.id, position, hit);
        AnyEnded?.Invoke(this, position, hit);
    }

    Vector3 GetVelocity()
    {
        var rb = GetComponent<Rigidbody>();
#if UNITY_6000_0_OR_NEWER
        return rb ? rb.linearVelocity : Vector3.zero;
#else
        return rb ? rb.velocity : Vector3.zero;
#endif
    }

    void OnDestroy()
    {
        foreach (var p in projectiles) if (p.visual) Destroy(p.visual);
        projectiles.Clear();
    }
}
