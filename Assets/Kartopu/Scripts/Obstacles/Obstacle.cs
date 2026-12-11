using System.Collections.Generic;
using UnityEngine;

public enum ObstacleType { Tas, Kaya, Agac }

/// <summary>
/// Engel (GDD): büyük top küçük engeli ezer, küçük top takılır.
/// Ezilemezse top küçülür ve yavaşlar; ezilirse engel kırılır, top az hız kaybeder.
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
    [Range(0f, 1f), Tooltip("Ezerken hızın ne kadarı kalır.")]
    public float crushSpeedKeep = 0.9f;

    [Header("Ezilemezse")]
    [Range(0f, 1f), Tooltip("Küçülme oranı (0.05 = %5).")]
    public float shrink = 0.05f;
    [Range(0f, 1f), Tooltip("Çarpınca hızın ne kadarı kalır.")]
    public float speedKeep = 0.7f;
    [Tooltip("Yavaşlamanın süresi (sn).")]
    public float slowDuration = 0.5f;

    public bool IsBroken { get; private set; }

    ObstacleNetSync sync;
    readonly Dictionary<SnowballController, float> lastHit = new Dictionary<SnowballController, float>();

    /// <summary>GDD'deki başlangıç değerleri.</summary>
    public void ApplyPreset(ObstacleType t)
    {
        type = t;
        switch (t)
        {
            case ObstacleType.Tas:
                crushable = true; crushFrom = SnowballTier.Orta; shrink = 0.05f; speedKeep = 0.7f; slowDuration = 0.4f; break;
            case ObstacleType.Kaya:
                crushable = true; crushFrom = SnowballTier.Buyuk; shrink = 0.15f; speedKeep = 0.35f; slowDuration = 0.8f; break;
            case ObstacleType.Agac:
                crushable = false; shrink = 0.25f; speedKeep = 0.08f; slowDuration = 1.2f; break;
        }
    }

    void Awake() => sync = GetComponent<ObstacleNetSync>();
    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    /// <summary>Topun çarptığı an (sadece fiziğin çalıştığı yerde: sunucu ya da çevrimdışı).</summary>
    public void HandleHit(SnowballController ball)
    {
        if (IsBroken) return;

        if (crushable && ball.Tier >= crushFrom)
        {
            Break();
            ball.RestoreVelocity(crushSpeedKeep);
            return;
        }

        // Aynı engele sürtünürken her karede ceza yemesin.
        if (lastHit.TryGetValue(ball, out float t) && Time.time - t < 0.6f) return;
        lastHit[ball] = Time.time;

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
        foreach (var c in GetComponentsInChildren<Collider>(true)) c.enabled = !broken;
        foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = !broken;
        if (broken) SnowPuff.Spawn(transform.position + Vector3.up * 0.5f, 2f, new Color(0.6f, 0.6f, 0.62f));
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
