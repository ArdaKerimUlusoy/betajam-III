using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Dönen buff kutusu (GDD, Blur tarzı): üstünden geçen oyuncu rastgele bir buff alır (slotu boşsa).
/// Alınan kutu birkaç saniye sonra geri gelir. Collider'ı trigger olmalı.
/// Online'da karar sunucuda; görünürlük BuffBoxNetSync ile herkese gider.
/// </summary>
[RequireComponent(typeof(Collider))]
public class BuffBox : MonoBehaviour
{
    public float respawnSeconds = 8f;
    public float spinSpeed = 90f;
    public Transform visual;

    public bool Available { get; private set; } = true;

    BuffBoxNetSync sync;
    float respawnAt = -1f;
    Vector3 basePos;
    Renderer[] renderers;

    void Reset() => GetComponent<Collider>().isTrigger = true;

    void Awake()
    {
        sync = GetComponent<BuffBoxNetSync>();
        if (!visual && transform.childCount > 0) visual = transform.GetChild(0);
        // Prefab'daki eski eğik küpün yerine parlayan altın gizem kutusu
        if (visual)
        {
            var look = BuffBoxLook.Build(transform, visual.localPosition);
            visual.gameObject.SetActive(false);
            visual = look;
        }
        if (visual) basePos = visual.localPosition;
        renderers = GetComponentsInChildren<Renderer>(true);
    }

    void Update()
    {
        if (visual)
        {
            visual.Rotate(Vector3.up, spinSpeed * Time.deltaTime, Space.World);
            visual.localPosition = basePos + Vector3.up * Mathf.Sin(Time.time * 2.5f + transform.position.x) * 0.25f;
        }
        // Geri gelme yetkili tarafta
        if (!Available && respawnAt > 0f && Time.time >= respawnAt && IsAuthority) SetAvailable(true);
    }

    bool IsAuthority => sync == null || !sync.IsSpawned || sync.IsServer;

    void OnTriggerEnter(Collider other)
    {
        if (!Available || !IsAuthority) return;
        var ball = other.GetComponentInParent<SnowballController>();
        if (!ball || !ball.LogicAuthority) return;
        var race = RaceManager.Instance;
        if (race && !race.InputAllowed) return;
        var buffs = ball.Buffs;
        if (!buffs || !buffs.TryGiveRandom()) return;
        respawnAt = Time.time + respawnSeconds;
        SetAvailable(false);
    }

    void SetAvailable(bool value)
    {
        if (sync != null && sync.IsSpawned) sync.ServerSetAvailable(value);
        else ApplyAvailable(value);
    }

    /// <summary>Görünürlük (ağdan gelen durum da buradan).</summary>
    public void ApplyAvailable(bool value)
    {
        if (Available == value) return;
        Available = value;
        foreach (var r in renderers) r.enabled = value;
        if (!value)
        {
            SnowFX.Burst(transform.position + Vector3.up, 1f, 25, new Color(1f, 0.9f, 0.4f));
            SnowPuff.Spawn(transform.position + Vector3.up, 2f, new Color(1f, 0.9f, 0.5f));
        }
    }
}
