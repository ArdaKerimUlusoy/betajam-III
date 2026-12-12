using System.Collections.Generic;
using UnityEngine;

public enum ObstacleType { Tas, Kaya, Agac, Kutuk, KardanAdam, Cit, Kulube }

/// <summary>
/// Engel (GDD): büyük top küçük engeli ezer, küçük top takılır.
/// Ezilemezse top küçülür ve yavaşlar (Buz Zırhı varsa emer); ezilirse engel kırılır, top az hız kaybeder.
/// Köy finali: kardan adam / çit / kulübe her boyutta yıkılabilir (kulübe için büyük ya da hızlı gelmek gerekir)
/// ve yıkana puan verir.
/// Online'da karar sunucuda verilir, kırılma ObstacleNetSync ile herkese gider.
/// </summary>
public class Obstacle : MonoBehaviour
{
    public static readonly List<Obstacle> All = new List<Obstacle>();

    public ObstacleType type = ObstacleType.Tas;

    [Header("Ezilme")]
    public bool crushable = true;
    [Tooltip("Bu kademe ve üstü ezer.")]
    public SnowballTier crushFrom = SnowballTier.Orta;
    [Tooltip("Bu hızın (m/s) üstünde gelen her top ezer. 0 = kapalı.")]
    public float crushSpeed = 0f;
    [Range(0f, 1f), Tooltip("Ezerken hızın ne kadarı kalır.")]
    public float crushSpeedKeep = 0.9f;

    [Header("Ezilemezse")]
    [Range(0f, 1f), Tooltip("Küçülme oranı (0.05 = %5).")]
    public float shrink = 0.05f;
    [Range(0f, 1f), Tooltip("Çarpınca hızın ne kadarı kalır.")]
    public float speedKeep = 0.7f;
    [Tooltip("Yavaşlamanın süresi (sn).")]
    public float slowDuration = 0.5f;

    [Header("Köy finali")]
    [Tooltip("Yıkana verilen puan (GDD: kardan adam 20, çit 10, kulübe 50).")]
    public int scorePoints = 0;
    [Tooltip("Kırılınca parçalara ayrılsın mı?")]
    public bool debrisOnBreak = false;

    public bool IsBroken { get; private set; }

    ObstacleNetSync sync;
    readonly Dictionary<SnowballController, float> lastHit = new Dictionary<SnowballController, float>();

    /// <summary>GDD'deki başlangıç değerleri.</summary>
    public void ApplyPreset(ObstacleType t)
    {
        type = t;
        crushSpeed = 0f; scorePoints = 0; debrisOnBreak = false; crushSpeedKeep = 0.9f;
        switch (t)
        {
            case ObstacleType.Tas:
                crushable = true; crushFrom = SnowballTier.Orta; shrink = 0.05f; speedKeep = 0.7f; slowDuration = 0.4f; break;
            case ObstacleType.Kaya:
                crushable = true; crushFrom = SnowballTier.Buyuk; shrink = 0.15f; speedKeep = 0.35f; slowDuration = 0.8f; break;
            case ObstacleType.Agac:
                crushable = false; shrink = 0.25f; speedKeep = 0.08f; slowDuration = 1.2f; break;
            case ObstacleType.Kutuk:
                crushable = true; crushFrom = SnowballTier.Dev; shrink = 0.1f; speedKeep = 0.3f; slowDuration = 0.8f;
                debrisOnBreak = true; break;
            case ObstacleType.KardanAdam:
                crushable = true; crushFrom = SnowballTier.Kucuk; shrink = 0f; speedKeep = 1f; crushSpeedKeep = 0.95f;
                scorePoints = 20; debrisOnBreak = true; break;
            case ObstacleType.Cit:
                crushable = true; crushFrom = SnowballTier.Kucuk; shrink = 0f; speedKeep = 1f; crushSpeedKeep = 0.92f;
                scorePoints = 10; debrisOnBreak = true; break;
            case ObstacleType.Kulube:
                // Büyük top ya da hızlı gelen yıkar; yoksa çarpıp durur (GDD: büyük ve hızlı gelen çok yıkar).
                crushable = true; crushFrom = SnowballTier.Buyuk; crushSpeed = 14f; crushSpeedKeep = 0.7f;
                shrink = 0f; speedKeep = 0.2f; slowDuration = 0.6f;
                scorePoints = 50; debrisOnBreak = true; break;
        }
    }

    void Awake() => sync = GetComponent<ObstacleNetSync>();
    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    /// <summary>Topun çarptığı an (sadece fiziğin çalıştığı yerde: sunucu ya da çevrimdışı).</summary>
    public void HandleHit(SnowballController ball)
    {
        if (IsBroken) return;

        bool fastEnough = crushSpeed > 0f && ball.PreImpactSpeed >= crushSpeed;
        if (crushable && (ball.Tier >= crushFrom || fastEnough))
        {
            Break();
            ball.RestoreVelocity(crushSpeedKeep);
            if (scorePoints > 0)
            {
                var net = ball.GetComponent<SnowballNetwork>();
                if (net) net.ServerAddVillagePoints(scorePoints);
            }
            return;
        }

        // Aynı engele sürtünürken her karede ceza yemesin.
        if (lastHit.TryGetValue(ball, out float t) && Time.time - t < 0.6f) return;
        lastHit[ball] = Time.time;

        if (shrink <= 0f && speedKeep >= 1f) return;
        var buffs = ball.Buffs;
        if (buffs && buffs.TryAbsorbHit()) return; // Buz Zırhı emdi

        ball.Shrink(shrink);
        ball.ApplySlow(speedKeep, slowDuration);
        SnowPuff.Spawn(ball.transform.position, ball.Radius * 1.6f);
    }

    public void Break()
    {
        if (sync != null && sync.IsSpawned) sync.ServerSetBroken(true);
        else SetBrokenLocal(true);
    }

    /// <summary>Görünürlüğü ve çarpışmayı aç/kapa (ağdan gelen durum da buradan uygulanır).</summary>
    public void SetBrokenLocal(bool broken)
    {
        if (IsBroken == broken) return;
        IsBroken = broken;
        if (broken && debrisOnBreak) SpawnDebris();
        foreach (var c in GetComponentsInChildren<Collider>(true)) c.enabled = !broken;
        foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = !broken;
        if (broken)
        {
            Vector3 p = transform.position + Vector3.up * 0.8f;
            SnowPuff.Spawn(p, 2f, new Color(0.85f, 0.88f, 0.92f));
            SnowFX.Burst(p, 1.2f, 35);
            SoundBank.Play(SoundBank.Sfx.Break, p, type == ObstacleType.Kulube ? 1f : 0.7f,
                           type == ObstacleType.Kulube ? 0.7f : 1.1f);
        }
    }

    /// <summary>Her görsel parçayı fizikli bir enkaza çevir (sadece görüntü; toplara çarpmaz).</summary>
    void SpawnDebris()
    {
        foreach (var mf in GetComponentsInChildren<MeshFilter>())
        {
            var mr = mf.GetComponent<MeshRenderer>();
            if (!mr || !mr.enabled) continue;
            var piece = new GameObject("Enkaz");
            piece.transform.SetPositionAndRotation(mf.transform.position, mf.transform.rotation);
            piece.transform.localScale = mf.transform.lossyScale;
            piece.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            piece.AddComponent<MeshRenderer>().sharedMaterials = mr.sharedMaterials;
            var col = piece.AddComponent<BoxCollider>();
            foreach (var b in SnowballController.All)
                if (b) foreach (var bc in b.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(col, bc);
            var rb = piece.AddComponent<Rigidbody>();
            rb.mass = 0.3f;
            Vector3 dir = (mf.transform.position - transform.position + Random.insideUnitSphere * 0.6f + Vector3.up).normalized;
            rb.AddForce(dir * Random.Range(4f, 9f), ForceMode.VelocityChange);
            rb.AddTorque(Random.insideUnitSphere * 8f, ForceMode.VelocityChange);
            Destroy(piece, 5f);
        }
    }

    /// <summary>Yarış başında kırılan engelleri geri getir.</summary>
    public static void ResetAll()
    {
        foreach (var o in All)
        {
            o.lastHit.Clear();
            if (o.sync != null && o.sync.IsSpawned) o.sync.ServerSetBroken(false);
            else o.SetBrokenLocal(false);
        }
    }
}
