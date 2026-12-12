using System.Collections.Generic;
using UnityEngine;

public enum ObstacleType { Tas, Kaya, Agac, Kutuk, KardanAdam, Cit, Kulube, BuzDuvar }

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
            case ObstacleType.BuzDuvar:
                // Büyük/Dev top parçalayıp geçer (az yavaşlar); küçük top sekip durur → aradaki boşluklardan dolanmalı.
                crushable = true; crushFrom = SnowballTier.Buyuk; crushSpeedKeep = 0.82f;
                shrink = 0.03f; speedKeep = 0.2f; slowDuration = 0.5f; break;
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
        if (type == ObstacleType.BuzDuvar)
        {
            // Küçük top buzdan geri seker
            Vector3 away = ball.transform.position - transform.position;
            away.y = 0f;
            Vector3 n = Vector3.Project(away, transform.forward);
            if (n.sqrMagnitude < 0.01f) n = -ball.Forward;
            ball.Kick(n.normalized * 5f + Vector3.up * 1.5f);
        }
    }

    public void Break()
    {
        if (sync != null && sync.IsSpawned)
        {
            if (sync.IsServer) sync.ServerSetBroken(true);
            else { SetBrokenLocal(true); sync.RequestBreakRpc(); } // kendi topunu süren oyuncu: hemen kır, sunucuya bildir
        }
        else SetBrokenLocal(true);
    }

    /// <summary>Görünürlüğü ve çarpışmayı aç/kapa (ağdan gelen durum da buradan uygulanır).</summary>
    public void SetBrokenLocal(bool broken)
    {
        if (IsBroken == broken) return;
        IsBroken = broken;
        if (broken && debrisOnBreak) SpawnDebris();
        if (broken && type == ObstacleType.BuzDuvar) { IceShatter(); return; }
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

    static Material iceShardMat;

    /// <summary>Buz duvarı tuzla buz: parlayan buz parçaları + çınlama. (Çarpışma/görüntü zaten kapatıldı.)</summary>
    void IceShatter()
    {
        Bounds b = new Bounds(transform.position, Vector3.one);
        bool first = true;
        foreach (var r in GetComponentsInChildren<Renderer>(true))
        {
            if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
            if (!iceShardMat && r.sharedMaterial) iceShardMat = r.sharedMaterial;
        }
        Vector3 c = b.center;
        int n = Mathf.Clamp(Mathf.RoundToInt(b.size.x * b.size.z + b.size.x * b.size.y), 12, 30);
        for (int i = 0; i < n; i++)
        {
            var piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
            piece.name = "BuzParcasi";
            Destroy(piece.GetComponent<Collider>());
            piece.transform.position = new Vector3(Random.Range(b.min.x, b.max.x), Random.Range(b.min.y, b.max.y), Random.Range(b.min.z, b.max.z));
            piece.transform.rotation = Random.rotation;
            piece.transform.localScale = new Vector3(Random.Range(0.25f, 0.7f), Random.Range(0.2f, 0.9f), Random.Range(0.12f, 0.35f));
            if (iceShardMat) piece.GetComponent<Renderer>().sharedMaterial = iceShardMat;
            piece.AddComponent<IceShard>().Launch((piece.transform.position - c + Vector3.up * 0.8f + Random.insideUnitSphere * 0.6f).normalized * Random.Range(5f, 12f));
        }
        Color ice = new Color(0.75f, 0.92f, 1f);
        SnowFX.Burst(c, Mathf.Max(1.5f, b.extents.y), 45, ice);
        SnowPuff.Spawn(c, 2.5f, ice);
        SoundBank.Play(SoundBank.Sfx.Break, c, 1f, 1.45f);
        SoundBank.Play(SoundBank.Sfx.BeepHigh, c, 0.35f, 1.6f);
        PhoneHaptics.Near(c, b.extents.magnitude + 3f, PhoneHaptics.Smash);
        var cam = SnowballCamera.Main;
        if (cam && cam.target && (cam.target.transform.position - c).sqrMagnitude < 64f) { cam.AddShake(0.5f); cam.FovKick(5f); }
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

/// <summary>Uçan buz parçası: yerçekimiyle düşer, döner, küçülerek kaybolur (fizik motoru kullanmaz).</summary>
public class IceShard : MonoBehaviour
{
    Vector3 vel, spin, baseScale;
    float age;
    const float Life = 1.6f;

    public void Launch(Vector3 velocity)
    {
        vel = velocity;
        spin = Random.insideUnitSphere * 720f;
        baseScale = transform.localScale;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        age += dt;
        vel += Vector3.down * 22f * dt;
        transform.position += vel * dt;
        transform.Rotate(spin * dt, Space.World);
        float k = Mathf.Clamp01((Life - age) / 0.5f);
        transform.localScale = baseScale * k;
        if (age >= Life) Destroy(gameObject);
    }
}
