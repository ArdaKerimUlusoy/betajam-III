using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

/// <summary>
/// Kartopunun ağ katmanı (sunucu otoriteli, GDD'deki gibi):
/// - Sahip (owner) sadece girdisini yollar.
/// - Fizik ve büyüme yalnızca sunucuda çalışır.
/// - Konum/ölçek NetworkTransform ile, boyut/yön/hız NetworkVariable ile istemcilere gider.
/// </summary>
[RequireComponent(typeof(SnowballController))]
public class SnowballNetwork : NetworkBehaviour
{
    /// <summary>Sahnedeki tüm oyuncu topları.</summary>
    public static readonly List<SnowballNetwork> All = new List<SnowballNetwork>();

    [Tooltip("Top rengine oyuncu renginin ne kadar karışacağı (0 = bembeyaz).")]
    [Range(0f, 1f)] public float tint = 0.35f;

    [Tooltip("Bitiş çizgisini geçince uygulanan fren (0-1). Top biraz ilerleyip yumuşakça durur.")]
    [Range(0f, 1f)] public float finishBrake = 0.35f;

    readonly NetworkVariable<Vector2> input = new NetworkVariable<Vector2>(
        default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    readonly NetworkVariable<float> size = new NetworkVariable<float>(1f);
    readonly NetworkVariable<float> heading = new NetworkVariable<float>();
    readonly NetworkVariable<float> speed = new NetworkVariable<float>();
    readonly NetworkVariable<int> slot = new NetworkVariable<int>(-1);

    public int Slot => slot.Value;
    public SnowballController Ball => ball;

    SnowballController ball;
    SnowballThrower thrower;
    NetworkTransform netTransform;
    Rigidbody rb;
    Renderer visualRenderer;
    GUIStyle labelStyle;

    void Awake()
    {
        ball = GetComponent<SnowballController>();
        netTransform = GetComponent<NetworkTransform>();
        rb = GetComponent<Rigidbody>();
        thrower = GetComponent<SnowballThrower>();
        if (!thrower) thrower = gameObject.AddComponent<SnowballThrower>();
        if (ball.visual) visualRenderer = ball.visual.GetComponent<Renderer>();
    }

    public override void OnNetworkSpawn()
    {
        All.Add(this);

        if (IsServer)
        {
            thrower.Thrown += OnServerThrown;
            ball.Respawned += OnServerRespawned;
            thrower.Ended += OnServerThrowEnded;
            slot.Value = PlayerSlots.GetSlot(OwnerClientId);
            ball.SetSpawnPoint(transform.position, transform.eulerAngles.y);
        }
        else
        {
            ball.SetRemote(true);
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        }

        slot.OnValueChanged += OnSlotChanged;
        ApplyColor(slot.Value);

        if (IsOwner)
        {
            var cam = FindFirstObjectByType<SnowballCamera>();
            if (cam) cam.SetTarget(ball);
        }
    }

    public override void OnNetworkDespawn()
    {
        All.Remove(this);
        slot.OnValueChanged -= OnSlotChanged;
        thrower.Thrown -= OnServerThrown;
        ball.Respawned -= OnServerRespawned;
        thrower.Ended -= OnServerThrowEnded;
    }

    /// <summary>Sahip tarafında: girdiyi sunucuya gönder.</summary>
    public void SubmitInput(float steer, float throttle)
    {
        if (!IsOwner) return;
        var v = new Vector2(steer, throttle);
        if (input.Value != v) input.Value = v;
    }

    void FixedUpdate()
    {
        if (!IsSpawned) return;

        if (IsServer)
        {
            var race = RaceManager.Instance;
            bool canMove = race == null || race.InputAllowed;
            Vector2 i = canMove ? input.Value : Vector2.zero;
            // Bitirdiysem kontrol bende değil: düz git, yavaşça fren yap ve dur.
            if (race && race.State >= RaceState.Yaris && race.HasFinished(slot.Value))
                i = new Vector2(0f, -finishBrake);
            ball.SetInput(i.x, i.y);

            size.Value = ball.CurrentSize;
            heading.Value = ball.Heading;
            speed.Value = ball.Speed;
        }
        else
        {
            ball.ApplyRemoteState(size.Value, heading.Value, speed.Value);
        }
    }

    // ---------------- Sunucu komutları ----------------

    /// <summary>Sunucuda: topu başlangıç noktasına ışınla ve boyutunu sıfırla.</summary>
    public void ServerReset()
    {
        if (!IsServer) return;
        ball.ResetBall();
        if (netTransform) netTransform.Teleport(transform.position, transform.rotation, transform.localScale);
    }

    void OnServerRespawned()
    {
        if (netTransform) netTransform.Teleport(transform.position, transform.rotation, transform.localScale);
    }

    [Rpc(SendTo.Server)]
    public void RequestResetRpc()
    {
        // Yarış sırasında tek başına sıfırlanmak hile olur; sadece lobide.
        if (RaceManager.Instance && RaceManager.Instance.State != RaceState.Lobi) return;
        ServerReset();
    }

    /// <summary>Test: pozitif büyütür, negatif küçültür.</summary>
    [Rpc(SendTo.Server)]
    public void RequestGrowRpc(float fraction)
    {
        if (fraction >= 0f) ball.Grow(fraction);
        else ball.Shrink(-fraction);
    }

    // ---------------- Kar atma ----------------

    [Rpc(SendTo.Server)]
    public void RequestThrowRpc()
    {
        if (RaceManager.Instance && !RaceManager.Instance.InputAllowed) return; // geri sayımda atış yok
        if (RaceManager.Instance && RaceManager.Instance.HasFinished(slot.Value)) return; // bitirdiysem atış yok
        thrower.TryThrow();
    }

    void OnServerThrown(int id, Vector3 position, Vector3 velocity, SnowballController target)
    {
        ulong targetId = ulong.MaxValue;
        if (target && target.TryGetComponent(out NetworkObject no)) targetId = no.NetworkObjectId;
        SpawnThrowRpc(id, position, velocity, targetId);
    }

    void OnServerThrowEnded(int id, Vector3 position, bool hit) => EndThrowRpc(id, position, hit);

    [Rpc(SendTo.NotServer)]
    void SpawnThrowRpc(int id, Vector3 position, Vector3 velocity, ulong targetId)
    {
        SnowballController target = null;
        if (targetId != ulong.MaxValue &&
            NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(targetId, out var no))
            target = no.GetComponent<SnowballController>();
        thrower.SpawnVisual(id, position, velocity, target);
    }

    [Rpc(SendTo.NotServer)]
    void EndThrowRpc(int id, Vector3 position, bool hit) => thrower.EndVisual(id, position, hit);

    // ---------------- Görünüm ----------------

    void OnSlotChanged(int previous, int current) => ApplyColor(current);

    void ApplyColor(int s)
    {
        if (!visualRenderer) return;
        Color c = s >= 0 && s < PlayerSlots.Colors.Length
            ? Color.Lerp(Color.white, PlayerSlots.Colors[s], tint)
            : Color.white;
        visualRenderer.material.color = c;
    }

    void OnGUI()
    {
        // Diğer oyuncuların üstünde P1..P4 etiketi.
        if (!IsSpawned || IsOwner || slot.Value < 0) return;
        var cam = Camera.main;
        if (!cam) return;
        Vector3 world = transform.position + Vector3.up * (ball.Radius + 0.6f);
        Vector3 sp = cam.WorldToScreenPoint(world);
        if (sp.z <= 0f) return;

        if (labelStyle == null)
            labelStyle = new GUIStyle(GUI.skin.label)
            { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };

        labelStyle.normal.textColor = PlayerSlots.Colors[slot.Value];
        GUI.Label(new Rect(sp.x - 40f, Screen.height - sp.y - 15f, 80f, 30f), "P" + (slot.Value + 1), labelStyle);
    }
}
