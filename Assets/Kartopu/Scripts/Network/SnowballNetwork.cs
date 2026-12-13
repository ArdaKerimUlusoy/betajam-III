using System.Collections.Generic;
using Unity.Collections;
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

    // ---------------- Takma ad ----------------
    public const string NickKey = "kartopu_nick";
    public const int NickMax = 14;
    readonly NetworkVariable<FixedString64Bytes> nick = new NetworkVariable<FixedString64Bytes>(
        default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    /// <summary>Oyuncunun yazdığı takma ad; boşsa "P1" gibi yuva adı.</summary>
    public string DisplayName
    {
        get
        {
            string n = nick.Value.ToString();
            return string.IsNullOrWhiteSpace(n) ? "P" + (slot.Value + 1) : n;
        }
    }

    /// <summary>Yuvadaki oyuncunun adı (oyuncu yoksa "P1").</summary>
    public static string NameOf(int slotIndex)
    {
        foreach (var p in All)
            if (p && p.Slot == slotIndex) return p.DisplayName;
        return "P" + (slotIndex + 1);
    }

    /// <summary>Kaydedilmiş takma ad (ana menüde yazılır).</summary>
    public static string SavedNick => CleanNick(PlayerPrefs.GetString(NickKey, ""));

    public static string CleanNick(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        s = s.Replace("\n", " ").Replace("\r", " ").Replace("<", "").Replace(">", "").Trim();
        if (s.Length > NickMax) s = s.Substring(0, NickMax);
        return s;
    }

    /// <summary>Sahibi: takma adımı ayarla (herkes görür).</summary>
    public void SetNick(string value)
    {
        if (!IsOwner || !IsSpawned) return;
        var v = new FixedString64Bytes(CleanNick(value));
        if (!nick.Value.Equals(v)) nick.Value = v;
    }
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
        if (!IsMine) return;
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

    // ---------------- AI VS ----------------
    /// <summary>AI VS botu ise kaçıncı bot (0..2), değilse -1. Sunucuda spawn'dan önce verilir.</summary>
    [System.NonSerialized] public int BotIndex = -1;
    public bool IsBot => BotIndex >= 0;
    /// <summary>Bu bilgisayarın oyuncusunun topu mu? (Botlar da host'a aittir ama "benim" değildir.)</summary>
    public bool IsMine => IsOwner && !IsBot;
    SnowballBot bot;
    /// <summary>Bu topu yapay zekâ mı sürüyor? (AI VS botu ya da tanıtım videosunda kendi topum)</summary>
    public SnowballBot Bot => bot;

    // ---------------- Mekanik klipleri (tanıtım çekimi) ----------------
    /// <summary>Sunucuda: verilirse bu topun girdisi buradan gelir (klavye/telefon/YZ yerine). x = direksiyon, y = gaz.</summary>
    [System.NonSerialized] public System.Func<Vector2> ScriptDrive;
    /// <summary>Tanıtım: bitişi geçse de otomatik pilota geçme (köyde senaryo sürsün).</summary>
    [System.NonSerialized] public bool ScriptFree;

    /// <summary>Sunucuda: kar at (tanıtım).</summary>
    public void ServerFireNow() { if (IsServer) ServerThrow(); }

    /// <summary>Sunucuda: elindeki buff'ı kullan (tanıtım).</summary>
    public void ServerUseBuffNow() { if (IsServer) ServerUseBuff(); }

    /// <summary>Sunucuda: topu verilen yere, yöne, hıza ve boya ışınla (tanıtım sahnesi kurmak için).</summary>
    public void ServerPlace(Vector3 position, float yaw, float sizeMeters, float speedMps)
    {
        if (!IsServer) return;
        ball.speedMultiplier = 1f;
        ball.Place(position, yaw, speedMps, sizeMeters);
        if (netTransform) netTransform.Teleport(transform.position, transform.rotation, transform.localScale);
    }

    public override void OnNetworkSpawn()
    {
        All.Add(this);
        if (IsMine) SetNick(SavedNick);
        ball.LogicAuthority = IsServer; // buff, yutma, puan kararları sunucuda

        if (IsServer)
        {
            thrower.Thrown += OnServerThrown;
            ball.Respawned += OnServerRespawned;
            thrower.Ended += OnServerThrowEnded;
            buffs.MineDropped += OnServerMineDropped;
            buffs.MineRemoved += OnServerMineRemoved;
            buffs.AvalancheLaunched += OnServerAvalanche;
            slot.Value = PlayerSlots.GetSlot(IsBot ? PlayerSlots.BotClientId(BotIndex) : OwnerClientId);
            if (IsBot)
            {
                bot = new SnowballBot(this, BotIndex);
                nick.Value = new FixedString64Bytes("AI " + (BotIndex + 1));
                ready.Value = true;
            }
            srvPos.Value = transform.position;
            ball.SetSpawnPoint(transform.position, transform.eulerAngles.y);
            if (!IsOwner && ownerAuthority && netTransform is PredictedNetworkTransform) MakeFollower();
        }
        else
        {
            ball.SetRemote(true);
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            if (IsOwner) SetPredicting(true);
        }

        slot.OnValueChanged += OnSlotChanged;
        ApplyColor(slot.Value);

        if (IsMine)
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
            if (ball.ServerFollower) FollowOwner();
            else ServerSimulate();
            WriteServerState();
        }
        else
        {
            ClientStep();
        }
    }

    void ServerSimulate()
    {
            var race = RaceManager.Instance;
            bool canMove = race == null || race.InputAllowed;
            // Host bu oyuncunun telefonunu doğrudan alıyorsa onu kullan (istemci turunu beklemez).
            var rp = DirectPhone();
            Vector2 raw = rp != null && rp.IsActive(0.6f) ? new Vector2(rp.steer, rp.throttle) : input.Value;
            bool botFire = false, botBuff = false;
            if (bot == null && IsMine && DemoMode.Active) bot = new SnowballBot(this, 3); // tanıtım: kendi topumu da YZ sürsün
            if (ScriptDrive != null) raw = ScriptDrive();          // tanıtım klibi: girdiyi senaryo verir
            else if (bot != null) raw = bot.Think(out botFire, out botBuff);
            Vector2 i = canMove ? raw : Vector2.zero;
            // Bitirdiysem kontrol bende değil: top köye doğru dümdüz yuvarlanıp yıkar (GDD bowling finali).
            bool finished = race && race.State >= RaceState.Yaris && race.HasFinished(slot.Value) && !ScriptFree;
            if (finished)
            {
                float yaw = TrackPath.Instance ? TrackPath.Instance.YawAt(transform.position, ref pathHint) : ball.Heading;
                ball.SetAutopilot(true, yaw);
                i = new Vector2(0f, -finishBrake);
                // Köyün sonuna geldi: dur (yoksa köyün ötesindeki duvarın / dağın içine giriyordu)
                if (DayiFinale.PastVillageEnd(transform.position)) { i = new Vector2(0f, -1f); ball.Nudge(0.85f); }
            }
            else if (ball.Autopilot) ball.SetAutopilot(false, 0f);
            ball.SetInput(i.x, i.y);
            if (canMove && !finished && race && race.State == RaceState.Yaris)
            {
                if (botFire) ServerThrow();
                if (botBuff) ServerUseBuff();
            }
    }

    void WriteServerState()
    {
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

    void ClientStep()
    {
            swallow.ApplyRemote(captorSlot.Value, struggle.Value / 255f);
            // Yutulmuşken ya da köyde eridiyse tahmini bırak: konumu tamamen sunucu belirlesin.
            if (IsOwner) SetPredicting(captorSlot.Value < 0 && !consumed.Value);
            if (predicting) PredictStep();
            else ball.ApplyRemoteState(size.Value, heading.Value, speed.Value);
            // Topu ben sürüyorsam erimeyi ben belirlerim (sunucu benden öğrenir)
            if (!predicting && ball.Consumed != consumed.Value) ball.SetConsumed(consumed.Value);
            buffs.SetRemoteState((BuffType)heldBuff.Value, (BuffEffect)buffEffects.Value);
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
        if (on) ball.SetRemote(false);          // kendi topum: engel, slalom, büyüme... hepsi burada, anında
        ball.SetPredicted(on);
        ball.OwnerDriven = on && ownerAuthority;   // sahip yetkisi: düşünce geri dönüşü sahip yapar
        if (!on) ball.SetRemote(true);          // yutuldum / eridim: konumu sunucu verir
        if (on)
        {
            ball.SnapPredicted(srvPos.Value, srvVel.Value, heading.Value);
            if (pendingKick != Vector3.zero) { ball.Kick(pendingKick); pendingKick = Vector3.zero; }
        }
    }

    /// <summary>Kendi topumu yerelde sür ve durumunu sunucuya bildir (sunucu beni takip eder, geri çekmez).</summary>
    void PredictStep()
    {
        if (rb.isKinematic && !ball.Consumed && !ball.Held) ball.SetPredicted(true);   // bir şey topu dondurduysa fiziği geri aç

        var race = RaceManager.Instance;
        bool canMove = race == null || race.InputAllowed;
        Vector2 i = canMove ? input.Value : Vector2.zero;
        bool finished = race && race.State >= RaceState.Yaris && race.HasFinished(slot.Value);
        if (finished)
        {
            float yaw = TrackPath.Instance ? TrackPath.Instance.YawAt(transform.position, ref pathHint) : ball.Heading;
            ball.SetAutopilot(true, yaw);
            i = new Vector2(0f, -finishBrake);
            // Köyün sonuna geldi: dur (yoksa köyün ötesindeki duvarın / dağın içine giriyordu)
            if (DayiFinale.PastVillageEnd(transform.position)) { i = new Vector2(0f, -1f); ball.Nudge(0.85f); }
        }
        else if (ball.Autopilot) ball.SetAutopilot(false, 0f);
        ball.SetInput(i.x, i.y);

        OwnerStateRpc(rb.position, ball.CurrentVelocity, ball.Heading, ball.TargetSize, ball.Consumed, ownerEpoch);
    }

    // ---------------- Sahip yetkisi: sahip → sunucu ----------------

    [Tooltip("Açık: her oyuncu kendi topunu kendi bilgisayarında sürer (gecikmesiz). Kapalı: eski usul, her şey sunucuda.")]
    public bool ownerAuthority = true;
    [Tooltip("Sunucudaki kopya sahibin konumundan bu kadar (m) koparsa doğrudan ışınlanır.")]
    public float followSnap = 6f;
    [Tooltip("Sunucudaki kopyanın sahibin konumuna yetişme sertliği.")]
    public float followGain = 10f;

    Vector3 ownPos, ownVel;
    float ownHeading, ownSize, ownTime = -1f;
    bool ownConsumed;
    Vector3 pendingKick;
    byte ownerEpoch;    // sahibinde: son sıfırlamanın numarası
    byte serverEpoch;   // sunucuda: sıfırlamadan önce yola çıkmış eski durumları atmak için

    void MakeFollower()
    {
        ball.ServerFollower = true;
        ball.SetRemote(true);
        rb.isKinematic = false;            // engellere/tetikleyicilere sunucuda da değsin (kırma, buff kutusu, bitiş)
        rb.interpolation = RigidbodyInterpolation.None;
        ball.ForwardEffect = (k, v, a) => OwnerEffectRpc(k, v, a);
        ownSize = ball.TargetSize;
        ownHeading = ball.Heading;
    }

    /// <summary>Sahip her fizik adımında kendi topunun durumunu yollar (kaybolan paket önemsiz: sonraki gelir).</summary>
    [Rpc(SendTo.Server, Delivery = RpcDelivery.Unreliable)]
    void OwnerStateRpc(Vector3 pos, Vector3 vel, float yaw, float targetSize, bool isConsumed, byte epoch)
    {
        if (!ball.ServerFollower || epoch != serverEpoch) return;
        ownPos = pos; ownVel = vel; ownHeading = yaw; ownSize = targetSize; ownConsumed = isConsumed;
        ownTime = Time.time;
    }

    /// <summary>Sunucudaki kopya: sahibin bildirdiği konuma yetiş (çarpışma ve tetikleyiciler sunucuda da olsun).</summary>
    void FollowOwner()
    {
        if (ball.Consumed != ownConsumed && ownTime > 0f) ball.SetConsumed(ownConsumed);
        if (ball.Consumed) { if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.isKinematic = true; } return; }
        if (ball.Held) { ownTime = -1f; return; }   // yutulmuşken konumu yutan belirler; çıkınca sahibin yeni durumunu bekle
        if (ownTime < 0f) return;

        ball.ApplyServerSize(ownSize);
        ball.ApplyRemoteState(ownSize, ownHeading, new Vector2(ownVel.x, ownVel.z).magnitude);
        Vector3 target = ownPos + ownVel * Mathf.Min(Time.time - ownTime, 0.1f);
        Vector3 err = target - rb.position;
        if (err.sqrMagnitude > followSnap * followSnap)
        {
            rb.position = target;
            transform.position = target;
            rb.linearVelocity = ownVel;
            if (netTransform) netTransform.Teleport(target, transform.rotation, transform.localScale);
            return;
        }
        rb.linearVelocity = ownVel + Vector3.ClampMagnitude(err * followGain, 25f);
    }

    // ---------------- Sahip yetkisi: sunucu → sahip ----------------

    /// <summary>Sunucuda verilen etki (buff, kar isabeti, yutma çıkışı...) topu süren sahibine uygulanır.</summary>
    [Rpc(SendTo.Owner)]
    void OwnerEffectRpc(byte kind, Vector3 v, float a)
    {
        switch (kind)
        {
            case SnowballController.FxKick:
                if (ball.IsRemote) pendingKick += v;   // yutulmadan çıkış itişi: topu yeniden sürmeye başlayınca uygula
                else ball.Kick(v);
                break;
            case SnowballController.FxSlow: ball.ApplySlow(v.x, v.y); break;
            case SnowballController.FxSize: ball.SetSize(ball.TargetSize + a); break;
            case SnowballController.FxNudge: ball.Nudge(a); break;
            case SnowballController.FxDeflect: ball.Deflect(v, a); break;
        }
    }

    /// <summary>Sunucu topu başa aldı: sahibi de kendi kopyasını sıfırlasın.</summary>
    [Rpc(SendTo.Owner)]
    void OwnerResetRpc(Vector3 pos, float yaw, byte epoch)
    {
        ownerEpoch = epoch;
        if (IsServer) return;
        ball.SetSpawnPoint(pos, yaw);
        bool wasPredicting = predicting;
        if (!wasPredicting) ball.SetRemote(false);
        ball.ResetBall();
        if (!wasPredicting) ball.SetRemote(true);
        ball.SnapPredicted(pos, Vector3.zero, yaw);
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
        if (ball.ServerFollower)
        {
            serverEpoch++;
            ownTime = -1f;   // sahipten yeni durum gelene kadar başlangıçta bekle
            ownConsumed = false;
            OwnerResetRpc(transform.position, ball.Heading, serverEpoch);
        }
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
        if (IsMine)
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
