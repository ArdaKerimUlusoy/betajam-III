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
    [Range(0f, 1f)] public float tint = 0.2f;

    [Tooltip("Bitiş çizgisini geçince uygulanan fren (0-1). 0 = köye dalıp kendiliğinden durur (GDD köy finali).")]
    [Range(0f, 1f)] public float finishBrake = 0f;

    readonly NetworkVariable<Vector2> input = new NetworkVariable<Vector2>(
        default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    readonly NetworkVariable<float> size = new NetworkVariable<float>(1f);
    readonly NetworkVariable<float> heading = new NetworkVariable<float>();
    readonly NetworkVariable<float> speed = new NetworkVariable<float>();
    // İstemci tahmini için sunucunun gerçek konumu/hızı (sahibi kendi tahminini buna göre düzeltir)
    readonly NetworkVariable<Vector3> srvPos = new NetworkVariable<Vector3>();
    readonly NetworkVariable<Vector3> srvVel = new NetworkVariable<Vector3>();
    // Girdi sıra numarası: sahip her fizik adımında artırır; sunucu hangi girdiyi işlediğini geri yollar.
    // Böylece sahip, sunucunun konumunu KENDİ geçmişindeki aynı ana ait konumla karşılaştırır
    // (eskiden şimdiki konumla karşılaştırıyordu: sunucu hep ~3 adım geride olduğu için top sürekli
    //  geriye çekiliyor, klavyede bile "ping varmış gibi" hissediliyordu).
    readonly NetworkVariable<int> inputSeq = new NetworkVariable<int>(
        0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    readonly NetworkVariable<int> srvSeq = new NetworkVariable<int>();

    const int HistorySize = 256;
    readonly Vector3[] histPos = new Vector3[HistorySize];
    readonly Vector3[] histVel = new Vector3[HistorySize];
    readonly float[] histHeading = new float[HistorySize];
    int localSeq;

    [Header("İstemci tahmini (host dışındaki oyuncular)")]
    [Tooltip("Kendi topunu yerelde anında hareket ettir; kapalıysa eski usul (her şey sunucudan, gecikmeli).")]
    public bool clientPrediction = true;
    [Tooltip("Sunucuyla fark bundan büyükse (m) doğrudan ışınla.")]
    public float snapDistance = 5f;
    [Tooltip("Küçük konum farkını kapatma hızı (1/sn).")]
    public float positionCorrection = 3f;

    PredictedNetworkTransform predictedTransform;
    float bigErrorTime;
    bool predicting;
    readonly NetworkVariable<int> slot = new NetworkVariable<int>(-1);
    readonly NetworkVariable<int> villagePoints = new NetworkVariable<int>(0);
    readonly NetworkVariable<byte> heldBuff = new NetworkVariable<byte>(0);
    readonly NetworkVariable<byte> buffEffects = new NetworkVariable<byte>(0);
    // Lobi kartı için: oyuncu "Hazırım" dedi mi, telefonu bağlı mı? (sahibi yazar)
    readonly NetworkVariable<bool> ready = new NetworkVariable<bool>(
        false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    readonly NetworkVariable<bool> phoneOn = new NetworkVariable<bool>(
        false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    // Yutma: beni yutan topun yuvası (-1 = yok) ve kurtulma ilerlemesi (sunucu yazar)
    readonly NetworkVariable<sbyte> captorSlot = new NetworkVariable<sbyte>(-1);
    readonly NetworkVariable<byte> struggle = new NetworkVariable<byte>(0);

    // Köyde eriyip yok oldu mu? (sunucu yazar)
    readonly NetworkVariable<bool> consumed = new NetworkVariable<bool>(false);

    // Host bu oyuncunun telefonunu doğrudan alıyor mu? (sunucu yazar; sahibi telefon butonlarını göndermez)
    readonly NetworkVariable<bool> phoneDirect = new NetworkVariable<bool>(false);
    public bool PhoneDirect => phoneDirect.Value;
    string serverPhoneCode = "";   // sunucuda: bu oyuncunun telefon kodu
    string reportedPhoneCode;      // sahibinde: sunucuya en son bildirilen kod

    public bool Ready => ready.Value;
    public bool PhoneOn => phoneOn.Value;

    /// <summary>Sahip tarafında: lobide hazır işareti.</summary>
    public void SetReady(bool value)
    {
        if (IsOwner && IsSpawned && ready.Value != value) ready.Value = value;
    }

    void Update()
    {
        if (!IsSpawned) return;
        if (IsServer) ServerDirectPhoneButtons();
        if (!IsOwner) return;
        var link = PhoneLink.Instance;
        bool phone = link && link.PhoneConnected;
        if (phoneOn.Value != phone) phoneOn.Value = phone;

        // İstemci: telefon kodumu host'a bildir; host aynı relay'den telefonumu doğrudan dinlesin.
        if (!IsServer)
        {
            string code = link && link.ServerConnected ? link.Code : "";
            if (code != reportedPhoneCode)
            {
                reportedPhoneCode = code;
                ReportPhoneCodeRpc(code);
            }
        }
    }

    // ---------------- Telefon: host'a doğrudan (düşük gecikme) ----------------

    [Rpc(SendTo.Server)]
    void ReportPhoneCodeRpc(string code)
    {
        var link = PhoneLink.Instance;
        if (!link || code == serverPhoneCode) return;
        if (serverPhoneCode.Length > 0) link.Unwatch(serverPhoneCode);
        serverPhoneCode = code ?? "";
        if (serverPhoneCode.Length > 0) link.Watch(serverPhoneCode);
    }

    PhoneLink.RemotePhone DirectPhone()
    {
        var link = PhoneLink.Instance;
        return serverPhoneCode.Length > 0 && link ? link.Remote(serverPhoneCode) : null;
    }

    void ServerDirectPhoneButtons()
    {
        var rp = DirectPhone();
        if (rp == null) return;
        bool active = rp.IsActive(0.6f);
        if (phoneDirect.Value != active) phoneDirect.Value = active;
        while (rp.pendingFire > 0) { rp.pendingFire--; if (active) ServerThrow(); }
        if (rp.pendingShake > 0) { if (active) swallow.ServerStruggle(rp.pendingShake); rp.pendingShake = 0; }
        while (rp.pendingBuff > 0) { rp.pendingBuff--; if (active) ServerUseBuff(); }
    }

    /// <summary>Bu yarışta köyde yıkılanlardan kazanılan puan.</summary>
    public int VillagePoints => villagePoints.Value;

    public int Slot => slot.Value;
    public SnowballController Ball => ball;

    SnowballController ball;
    SnowballThrower thrower;
    SnowballBuffs buffs;
    SnowballCosmetics cosmetics;
    SnowballSwallow swallow;
    NetworkTransform netTransform;
    Rigidbody rb;
    Renderer visualRenderer;
    GUIStyle labelStyle, villageStyle;
    int pathHint;

    void Awake()
    {
        ball = GetComponent<SnowballController>();
        netTransform = GetComponent<NetworkTransform>();
        predictedTransform = netTransform as PredictedNetworkTransform;
        if (netTransform)
        {
            // Konum güncellemeleri güvenilmez kanaldan gitsin: kaybolan bir paket sonrakileri bekletmez
            // (güvenilir kanalda tek kayıp paket bütün akışı durdurup "donma" yapar). Her tick yeni konum
            // geldiği için kayıp paket önemsiz.
            netTransform.UseUnreliableDeltas = true;
        // NetworkRigidbody ağa bağlanınca sunucu olmayan her makinede topu "kinematic" yapıyor (donduruyor).
        // Kendi topumuzu yerelde sürebilmek için bunu kapatıyoruz; kinematic ayarını SnowballController yönetir
        // (sunucu: fizik açık, diğer oyuncuların topları: SetRemote ile kinematic, kendi topun: tahmin, fizik açık).
        var netRb = GetComponent<NetworkRigidbody>();
        if (netRb) netRb.AutoUpdateKinematicState = false;
        }
        rb = GetComponent<Rigidbody>();
        thrower = GetComponent<SnowballThrower>();
        if (!thrower) thrower = gameObject.AddComponent<SnowballThrower>();
        buffs = GetComponent<SnowballBuffs>();
        if (!buffs) buffs = gameObject.AddComponent<SnowballBuffs>();
        if (!GetComponent<SnowballFX>()) gameObject.AddComponent<SnowballFX>();
        cosmetics = GetComponent<SnowballCosmetics>();
        if (!cosmetics) cosmetics = gameObject.AddComponent<SnowballCosmetics>();
        if (!GetComponent<PhoneHaptics>()) gameObject.AddComponent<PhoneHaptics>();
        swallow = GetComponent<SnowballSwallow>();
        if (!swallow) swallow = gameObject.AddComponent<SnowballSwallow>();
        if (ball.visual) visualRenderer = ball.visual.GetComponentInChildren<Renderer>();
    }

    public override void OnNetworkSpawn()
    {
        All.Add(this);

        if (IsServer)
        {
            thrower.Thrown += OnServerThrown;
            ball.Respawned += OnServerRespawned;
            thrower.Ended += OnServerThrowEnded;
            buffs.MineDropped += OnServerMineDropped;
            buffs.MineRemoved += OnServerMineRemoved;
            buffs.AvalancheLaunched += OnServerAvalanche;
            slot.Value = PlayerSlots.GetSlot(OwnerClientId);
            srvPos.Value = transform.position;
            ball.SetSpawnPoint(transform.position, transform.eulerAngles.y);
        }
        else
        {
            ball.SetRemote(true);
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            if (IsOwner) SetPredicting(true);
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
        if (IsServer && serverPhoneCode.Length > 0 && PhoneLink.Instance) PhoneLink.Instance.Unwatch(serverPhoneCode);
        slot.OnValueChanged -= OnSlotChanged;
        thrower.Thrown -= OnServerThrown;
        ball.Respawned -= OnServerRespawned;
        thrower.Ended -= OnServerThrowEnded;
        buffs.MineDropped -= OnServerMineDropped;
        buffs.MineRemoved -= OnServerMineRemoved;
        buffs.AvalancheLaunched -= OnServerAvalanche;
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
        if (PhoneLink.Instance) PhoneLink.Instance.Pump();   // telefondan gelen en taze girdi

        if (IsServer)
        {
            // Sunucuda top her zaman fizikle hareket eder (yutulmuş/erimiş değilse).
            if (rb.isKinematic && !ball.Held && !ball.Consumed) rb.isKinematic = false;
            var race = RaceManager.Instance;
            bool canMove = race == null || race.InputAllowed;
            // Host bu oyuncunun telefonunu doğrudan alıyorsa onu kullan (istemci turunu beklemez).
            var rp = DirectPhone();
            Vector2 raw = rp != null && rp.IsActive(0.6f) ? new Vector2(rp.steer, rp.throttle) : input.Value;
            Vector2 i = canMove ? raw : Vector2.zero;
            // Bitirdiysem kontrol bende değil: top köye doğru dümdüz yuvarlanıp yıkar (GDD bowling finali).
            bool finished = race && race.State >= RaceState.Yaris && race.HasFinished(slot.Value);
            if (finished)
            {
                float yaw = TrackPath.Instance ? TrackPath.Instance.YawAt(transform.position, ref pathHint) : ball.Heading;
                ball.SetAutopilot(true, yaw);
                i = new Vector2(0f, -finishBrake);
            }
            else if (ball.Autopilot) ball.SetAutopilot(false, 0f);
            ball.SetInput(i.x, i.y);

            size.Value = ball.CurrentSize;
            if (consumed.Value != ball.Consumed) consumed.Value = ball.Consumed;
            heading.Value = ball.Heading;
            speed.Value = ball.Speed;
            srvPos.Value = rb.position;
            srvVel.Value = ball.CurrentVelocity;
            srvSeq.Value = inputSeq.Value;
            heldBuff.Value = (byte)buffs.Held;
            buffEffects.Value = (byte)buffs.Effects;
            var cap = swallow.Captor ? swallow.Captor.GetComponent<SnowballNetwork>() : null;
            sbyte cs = (sbyte)(cap ? cap.Slot : -1);
            if (captorSlot.Value != cs) captorSlot.Value = cs;
            byte st = (byte)Mathf.RoundToInt(swallow.Struggle01 * 255f);
            if (struggle.Value != st) struggle.Value = st;
        }
        else
        {
            swallow.ApplyRemote(captorSlot.Value, struggle.Value / 255f);
            // Yutulmuşken ya da köyde eridiyse tahmini bırak: konumu tamamen sunucu belirlesin.
            if (IsOwner) SetPredicting(captorSlot.Value < 0 && !consumed.Value);
            if (predicting) PredictStep();
            else ball.ApplyRemoteState(size.Value, heading.Value, speed.Value);
            if (ball.Consumed != consumed.Value) ball.SetConsumed(consumed.Value);
            buffs.SetRemoteState((BuffType)heldBuff.Value, (BuffEffect)buffEffects.Value);
        }
    }

    // ---------------- İstemci tahmini ----------------

    /// <summary>Düzeltme uygulanınca geçmişi de kaydır (aynı farkı tekrar tekrar düzeltmemek için).</summary>
    void ShiftHistory(Vector3 delta)
    {
        for (int k = 0; k < HistorySize; k++) histPos[k] += delta;
    }

    void SetPredicting(bool on)
    {
        on &= clientPrediction && predictedTransform != null && IsOwner && !IsServer;
        if (on == predicting) return;
        predicting = on;
        predictedTransform.SuspendApply = on;   // ağdan gelen konumu bu makinede uygulama
        ball.SetPredicted(on);
        if (on) ball.SnapPredicted(srvPos.Value, srvVel.Value, heading.Value);
    }

    /// <summary>Kendi topumu yerelde sür (sunucuyla aynı kurallar), sonra sunucuyla farkı kapat.</summary>
    void PredictStep()
    {
        if (rb.isKinematic) ball.SetPredicted(true);   // bir şey topu dondurduysa fiziği geri aç
        ball.ApplyServerSize(size.Value);

        var race = RaceManager.Instance;
        bool canMove = race == null || race.InputAllowed;
        Vector2 i = canMove ? input.Value : Vector2.zero;
        bool finished = race && race.State >= RaceState.Yaris && race.HasFinished(slot.Value);
        if (finished)
        {
            float yaw = TrackPath.Instance ? TrackPath.Instance.YawAt(transform.position, ref pathHint) : ball.Heading;
            ball.SetAutopilot(true, yaw);
            i = new Vector2(0f, -finishBrake);
        }
        else if (ball.Autopilot) ball.SetAutopilot(false, 0f);
        ball.SetInput(i.x, i.y);

        // Bu adımın kaydı: girdi numarası + adım öncesi konum (sunucu da konumu adım öncesi yazar).
        localSeq++;
        inputSeq.Value = localSeq;
        int slotNow = localSeq % HistorySize;
        histPos[slotNow] = rb.position;
        histVel[slotNow] = ball.CurrentVelocity;
        histHeading[slotNow] = ball.Heading;

        float dt = Time.fixedDeltaTime;
        int sSeq = srvSeq.Value;
        int age = localSeq - sSeq;
        bool haveHistory = sSeq > 0 && age >= 0 && age < HistorySize - 1;

        // Sunucunun konumu hangi andaysa, benim o andaki konumumla kıyasla.
        Vector3 err;
        if (haveHistory) err = srvPos.Value - histPos[sSeq % HistorySize];
        else err = (srvPos.Value + srvVel.Value * (age > 0 ? Mathf.Min(age, 30) * dt : 0f)) - rb.position;
        float e = err.magnitude;

        // Gerçekten kopmuşsa (düşüş, checkpoint, yarış başı, yutulma sonrası): ışınla.
        bigErrorTime = e > snapDistance ? bigErrorTime + dt : 0f;
        if (e > snapDistance * 3f || bigErrorTime > 0.3f)
        {
            Vector3 p = srvPos.Value + srvVel.Value * Mathf.Clamp(age, 0, 30) * dt;
            ShiftHistory(p - rb.position);
            ball.SnapPredicted(p, srvVel.Value, heading.Value);
            bigErrorTime = 0f;
            return;
        }

        // Küçük farklar (adım hizası, yuvarlama) yok sayılır; anlamlı fark yavaşça kapatılır.
        Vector3 posFix = Vector3.zero;
        if (e > 0.6f)
        {
            posFix = err * (1f - Mathf.Exp(-positionCorrection * dt));
            ShiftHistory(posFix);
        }
        Vector3 velErr = haveHistory ? srvVel.Value - histVel[sSeq % HistorySize] : Vector3.zero;
        float velBlend = velErr.sqrMagnitude > 3f * 3f ? 1f - Mathf.Exp(-4f * dt) : 0f;
        float headErr = haveHistory ? Mathf.DeltaAngle(histHeading[sSeq % HistorySize], heading.Value) : 0f;
        float headBlend = Mathf.Abs(headErr) > 20f ? 1f - Mathf.Exp(-3f * dt) : 0f;
        ball.CorrectPredicted(posFix, ball.CurrentVelocity + velErr, velBlend, ball.Heading + headErr, headBlend);
        // Uygulanan düzeltmeyi geçmişe de yansıt; aynı farkı bir sonraki adımda tekrar düzeltmeyelim.
        if (velBlend > 0f) { Vector3 dv = velErr * velBlend; for (int k = 0; k < HistorySize; k++) histVel[k] += dv; }
        if (headBlend > 0f) { float dh = headErr * headBlend; for (int k = 0; k < HistorySize; k++) histHeading[k] += dh; }
    }

    // ---------------- Sunucu komutları ----------------

    /// <summary>Sunucuda: topu başlangıç noktasına ışınla ve boyutunu sıfırla.</summary>
    /// <summary>Sunucuda: köyde bir şey yıktı.</summary>
    public void ServerAddVillagePoints(int points)
    {
        if (IsServer) villagePoints.Value += points;
    }

    public void ServerReset()
    {
        if (IsServer) villagePoints.Value = 0;
        if (!IsServer) return;
        swallow.ResetState();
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
    public void RequestThrowRpc() => ServerThrow();

    void ServerThrow()
    {
        if (RaceManager.Instance && !RaceManager.Instance.InputAllowed) return; // geri sayımda atış yok
        if (RaceManager.Instance && RaceManager.Instance.HasFinished(slot.Value)) return; // bitirdiysem atış yok
        if (swallow.IsCaptive) { swallow.ServerStruggle(); return; } // yutulmuşken tuş = debelenme
        thrower.TryThrow();
    }

    void OnServerThrown(int id, Vector3 position, Vector3 velocity, SnowballController target, byte kind)
    {
        SpawnThrowRpc(id, position, velocity, NetId(target), kind);
    }

    static ulong NetId(SnowballController c) =>
        c && c.TryGetComponent(out NetworkObject no) ? no.NetworkObjectId : ulong.MaxValue;

    SnowballController FromNetId(ulong id) =>
        id != ulong.MaxValue && NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(id, out var no)
            ? no.GetComponent<SnowballController>() : null;

    void OnServerThrowEnded(int id, Vector3 position, bool hit) => EndThrowRpc(id, position, hit);

    [Rpc(SendTo.NotServer)]
    void SpawnThrowRpc(int id, Vector3 position, Vector3 velocity, ulong targetId, byte kind)
    {
        thrower.SpawnVisual(id, position, velocity, FromNetId(targetId), kind);
    }

    [Rpc(SendTo.NotServer)]
    void EndThrowRpc(int id, Vector3 position, bool hit) => thrower.EndVisual(id, position, hit);

    /// <summary>Sahip: telefonu salladım (host telefonumu doğrudan almıyorsa).</summary>
    [Rpc(SendTo.Server)]
    public void RequestStruggleRpc(int count) => swallow.ServerStruggle(Mathf.Clamp(count, 1, 4));

    // ---------------- Buff ----------------

    [Rpc(SendTo.Server)]
    public void RequestUseBuffRpc() => ServerUseBuff();

    void ServerUseBuff()
    {
        var race = RaceManager.Instance;
        if (race && !race.InputAllowed) return;
        if (race && race.HasFinished(slot.Value)) return;
        if (swallow.IsCaptive) { swallow.ServerStruggle(); return; }
        buffs.Use();
    }

    void OnServerMineDropped(int id, Vector3 pos) => SpawnMineRpc(id, pos);
    void OnServerMineRemoved(int id, Vector3 pos, bool triggered) => RemoveMineRpc(id, triggered);
    void OnServerAvalanche(SnowballController target) => AvalancheRpc(NetId(target));

    [Rpc(SendTo.NotServer)]
    void SpawnMineRpc(int id, Vector3 pos) => buffs.SpawnMineVisual(id, pos);

    [Rpc(SendTo.NotServer)]
    void RemoveMineRpc(int id, bool triggered) => buffs.RemoveMineVisual(id, triggered);

    [Rpc(SendTo.NotServer)]
    void AvalancheRpc(ulong targetId)
    {
        var t = FromNetId(targetId);
        if (t) AvalancheFX.Spawn(t.transform);
    }

    // ---------------- Görünüm ----------------

    void OnSlotChanged(int previous, int current) => ApplyColor(current);

    void ApplyColor(int s)
    {
        if (cosmetics) cosmetics.SetSlot(s); // aksesuar (taç vb.)
        if (!visualRenderer) return;
        // Kartopu bembeyaz; oyuncu rengi altındaki ışıkta, isim etiketinde ve göstergelerde.
        visualRenderer.material.color = Color.white;
    }

    void OnGUI()
    {
        if (!IsSpawned || slot.Value < 0 || GameUI.Active) return;
        if (IsOwner)
        {
            // Kendi köy puanım
            if (villagePoints.Value > 0)
            {
                if (villageStyle == null)
                {
                    villageStyle = new GUIStyle(GUI.skin.label) { fontSize = 30, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                    villageStyle.normal.textColor = new Color(1f, 0.85f, 0.3f);
                }
                GUI.Label(new Rect(0, Screen.height * 0.28f, Screen.width, 40), "KÖY YIKIMI: +" + villagePoints.Value, villageStyle);
            }
            return;
        }
        // Diğer oyuncuların üstünde P1..P4 etiketi.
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
