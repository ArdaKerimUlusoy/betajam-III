using System;
using System.Collections.Generic;
using UnityEngine;

public enum BuffType : byte { Yok, KarFirtinasi, SinirsizKar, BuzZirhi, Turbo, GudumluKartopu, BuzMayini, CigDalgasi }

[Flags]
public enum BuffEffect : byte { None = 0, Firtina = 1, Sinirsiz = 2, Zirh = 4, Turbo = 8, Kayma = 16 }

/// <summary>
/// Buff'lar (GDD): kutudan rastgele bir buff alınır, tek slotta tutulur, BUFF tuşuyla kullanılır.
/// - Kar Fırtınası: 3 sn 2 kat büyüme         - Sınırsız Kar: 5 sn atışlar küçültmez
/// - Buz Zırhı: bir sonraki çarpma/isabeti emer - Turbo: 1,5 sn hız patlaması
/// - Güdümlü Kartopu: öndekine kilitlenir      - Buz Mayını: arkaya bırakılır, üstünden geçen kayar (10 sn)
/// - Çığ Dalgası: birincinin arkasından çığ salar (sadece son iki sıradakilere çıkar)
/// Dağılım: öndekiler savunma, arkadakiler saldırı/hız alır; sonuncu %5 hız bonusu kazanır.
/// Yetkili taraf (sunucu / çevrimdışı) karar verir; istemciler durumu ağdan alır.
/// </summary>
[RequireComponent(typeof(SnowballController))]
public class SnowballBuffs : MonoBehaviour
{
    [Header("Süreler (GDD)")]
    public float stormSeconds = 3f;
    public float unlimitedSeconds = 5f;
    public float turboSeconds = 1.5f;
    public float mineLifetime = 10f;
    public float mineSlipSeconds = 2.5f;

    [Header("Güç")]
    public float turboSpeedMultiplier = 1.5f;
    public float turboKick = 8f;
    [Tooltip("Sonuncuya hız bonusu (GDD: %5).")]
    public float catchUpBonus = 1.05f;
    [Range(0f, 1f)] public float avalancheSpeedKeep = 0.35f;
    public float avalancheSlowSeconds = 2.5f;
    [Range(0f, 1f)] public float avalancheShrink = 0.06f;

    public BuffType Held { get; private set; }
    public BuffEffect Effects { get; private set; }

    // Kontrolcü / atıcı bunları okur
    public float GrowthMultiplier => stormT > 0f ? 2f : 1f;
    public float SpeedMultiplier => (turboT > 0f ? turboSpeedMultiplier : 1f) * catchUp;
    public float AccelMultiplier => turboT > 0f ? 3f : 1f;
    public bool Slippery => slipT > 0f;
    public bool FreeThrows => unlimitedT > 0f;
    public bool HasArmor => armor;

    // Olaylar: hem yetkili tarafta hem (ağdan gelen değişimle) istemcide tetiklenir → efekt/ses için
    public event Action<BuffType> PickedUp;
    public event Action<BuffType> Used;
    public event Action Absorbed;

    // Sadece yetkili tarafta: ağ katmanı istemcilere iletir
    public event Action<int, Vector3> MineDropped;
    public event Action<int, Vector3, bool> MineRemoved;
    public event Action<SnowballController> AvalancheLaunched;

    SnowballController ball;
    SnowballThrower thrower;
    float stormT, unlimitedT, turboT, slipT, catchUp = 1f;
    bool armor;

    class Mine { public int id; public Vector3 pos; public float age; public GameObject visual; public bool authoritative; }
    readonly List<Mine> mines = new List<Mine>();
    int nextMineId;

    class PendingAvalanche { public SnowballController target; public float hitTime; }
    readonly List<PendingAvalanche> avalanches = new List<PendingAvalanche>();

    public static readonly string[] Names =
        { "—", "Kar Fırtınası", "Sınırsız Kar", "Buz Zırhı", "Turbo", "Güdümlü Kartopu", "Buz Mayını", "Çığ Dalgası" };

    public static readonly Color[] Colors =
    {
        Color.gray,
        Color.white,                          // Kar Fırtınası
        new Color(0.3f, 0.55f, 1f),           // Sınırsız Kar (mavi)
        new Color(0.25f, 0.95f, 0.85f),       // Buz Zırhı (turkuaz)
        new Color(1f, 0.55f, 0.15f),          // Turbo (turuncu)
        new Color(1f, 0.25f, 0.25f),          // Güdümlü (kırmızı)
        new Color(0.6f, 0.85f, 1f),           // Buz Mayını (açık mavi)
        new Color(0.65f, 0.35f, 1f),          // Çığ (mor)
    };

    public static Color AuraColor(BuffEffect fx)
    {
        if ((fx & BuffEffect.Turbo) != 0) return Colors[(int)BuffType.Turbo];
        if ((fx & BuffEffect.Zirh) != 0) return Colors[(int)BuffType.BuzZirhi];
        if ((fx & BuffEffect.Sinirsiz) != 0) return Colors[(int)BuffType.SinirsizKar];
        if ((fx & BuffEffect.Kayma) != 0) return Colors[(int)BuffType.BuzMayini];
        return Color.white; // Fırtına
    }

    void Awake()
    {
        ball = GetComponent<SnowballController>();
        thrower = GetComponent<SnowballThrower>();
    }

    bool Authoritative => ball.LogicAuthority; // online: sunucu (sahip topu kendisi sürse de buff kararı sunucuda)

    // ---------------- Yetkili taraf ----------------

    /// <summary>Kutudan buff ver (slot doluysa false).</summary>
    public bool TryGiveRandom()
    {
        if (!Authoritative || Held != BuffType.Yok) return false;
        Held = PickRandom();
        PickedUp?.Invoke(Held);
        return true;
    }

    /// <summary>Belirli bir buff ver (tanıtım videosu her buff'ı göstermek için kullanır).</summary>
    public void ServerGive(BuffType t)
    {
        if (!Authoritative || t == BuffType.Yok) return;
        Held = t;
        PickedUp?.Invoke(t);
    }

    public void Use()
    {
        if (!Authoritative || Held == BuffType.Yok) return;
        var t = Held;
        Held = BuffType.Yok;
        Apply(t);
        Used?.Invoke(t);
    }

    /// <summary>Çarpma/isabet geldiğinde: zırh varsa emer (true döner).</summary>
    public bool TryAbsorbHit()
    {
        if (!armor) return false;
        armor = false;
        RecomputeEffects();
        Absorbed?.Invoke();
        return true;
    }

    public void ApplySlip(float seconds) => slipT = Mathf.Max(slipT, seconds);

    public void ResetAll()
    {
        Held = BuffType.Yok;
        stormT = unlimitedT = turboT = slipT = 0f;
        armor = false;
        catchUp = 1f;
        foreach (var m in mines) if (m.visual) Destroy(m.visual);
        mines.Clear();
        avalanches.Clear();
        RecomputeEffects();
    }

    BuffType PickRandom()
    {
        int rank = RaceProgress.Rank(ball, out int total);
        var pool = new List<(BuffType, int)>();
        if (total < 2)
        {
            pool.Add((BuffType.KarFirtinasi, 2)); pool.Add((BuffType.SinirsizKar, 2));
            pool.Add((BuffType.BuzZirhi, 2)); pool.Add((BuffType.Turbo, 3)); pool.Add((BuffType.BuzMayini, 1));
        }
        else if (rank <= (total + 1) / 2)
        {
            // Öndekiler: savunma ağırlıklı
            pool.Add((BuffType.BuzZirhi, 3)); pool.Add((BuffType.SinirsizKar, 3)); pool.Add((BuffType.KarFirtinasi, 2));
            pool.Add((BuffType.BuzMayini, 2)); pool.Add((BuffType.Turbo, 1));
        }
        else
        {
            // Arkadakiler: saldırı ve hız
            pool.Add((BuffType.Turbo, 3)); pool.Add((BuffType.GudumluKartopu, 3));
            pool.Add((BuffType.KarFirtinasi, 1)); pool.Add((BuffType.BuzMayini, 1));
            if (rank > 1 && rank >= total - 1) pool.Add((BuffType.CigDalgasi, 3)); // sadece son iki sıra
        }
        int sum = 0;
        foreach (var p in pool) sum += p.Item2;
        int r = UnityEngine.Random.Range(0, sum);
        foreach (var p in pool)
        {
            if (r < p.Item2) return p.Item1;
            r -= p.Item2;
        }
        return BuffType.Turbo;
    }

    void Apply(BuffType t)
    {
        switch (t)
        {
            case BuffType.KarFirtinasi: stormT = stormSeconds; break;
            case BuffType.SinirsizKar: unlimitedT = unlimitedSeconds; break;
            case BuffType.BuzZirhi: armor = true; break;
            case BuffType.Turbo:
                turboT = turboSeconds;
                ball.Kick(ball.Forward * turboKick);
                break;
            case BuffType.GudumluKartopu:
                if (thrower) thrower.FireHoming(RaceProgress.Ahead(ball));
                break;
            case BuffType.BuzMayini: DropMine(); break;
            case BuffType.CigDalgasi:
                var leader = RaceProgress.Leader(ball);
                if (leader)
                {
                    avalanches.Add(new PendingAvalanche { target = leader, hitTime = Time.time + AvalancheFX.TravelSeconds });
                    AvalancheFX.Spawn(leader.transform);
                    AvalancheLaunched?.Invoke(leader);
                }
                break;
        }
        RecomputeEffects();
    }

    void DropMine()
    {
        Vector3 pos = transform.position - ball.Forward * (ball.Radius + 1.5f);
        if (Physics.Raycast(pos + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 10f, ~0, QueryTriggerInteraction.Ignore))
            pos = hit.point;
        var m = SpawnMine(nextMineId++, pos, true);
        MineDropped?.Invoke(m.id, pos);
    }

    void FixedUpdate()
    {
        if (!Authoritative) { UpdateMinesVisualOnly(); return; }
        float dt = Time.fixedDeltaTime;
        stormT = Mathf.Max(0f, stormT - dt);
        unlimitedT = Mathf.Max(0f, unlimitedT - dt);
        turboT = Mathf.Max(0f, turboT - dt);
        slipT = Mathf.Max(0f, slipT - dt);

        // Yakalama mekaniği: sonuncu %5 hızlı
        int rank = RaceProgress.Rank(ball, out int total);
        catchUp = total >= 2 && rank == total ? catchUpBonus : 1f;

        UpdateMines(dt);
        UpdateAvalanches();
        RecomputeEffects();
    }

    void UpdateMines(float dt)
    {
        for (int i = mines.Count - 1; i >= 0; i--)
        {
            var m = mines[i];
            m.age += dt;
            if (m.age > 0.5f) // bırakanın hemen kendine değmesin
            {
                foreach (var other in SnowballController.All)
                {
                    if (!other || (other == ball && m.age < 2f)) continue;
                    if (Vector3.Distance(other.transform.position, m.pos) > other.Radius + 0.9f) continue;
                    var ob = other.Buffs;
                    if (!(ob && ob.TryAbsorbHit()))
                    {
                        if (ob) ob.ApplySlip(mineSlipSeconds);
                        other.ApplySlow(0.85f, 0.5f);
                    }
                    RemoveMine(i, true);
                    goto next;
                }
            }
            if (m.age > mineLifetime) RemoveMine(i, false);
            next:;
        }
    }

    void UpdateMinesVisualOnly()
    {
        foreach (var m in mines) AnimateMine(m);
    }

    void UpdateAvalanches()
    {
        for (int i = avalanches.Count - 1; i >= 0; i--)
        {
            var a = avalanches[i];
            if (Time.time < a.hitTime) continue;
            avalanches.RemoveAt(i);
            if (!a.target) continue;
            var tb = a.target.Buffs;
            if (tb && tb.TryAbsorbHit()) continue;
            a.target.Shrink(avalancheShrink);
            a.target.ApplySlow(avalancheSpeedKeep, avalancheSlowSeconds);
        }
    }

    void RecomputeEffects()
    {
        var fx = BuffEffect.None;
        if (stormT > 0f) fx |= BuffEffect.Firtina;
        if (unlimitedT > 0f) fx |= BuffEffect.Sinirsiz;
        if (armor) fx |= BuffEffect.Zirh;
        if (turboT > 0f) fx |= BuffEffect.Turbo;
        if (slipT > 0f) fx |= BuffEffect.Kayma;
        Effects = fx;
    }

    // ---------------- İstemci (ağdan gelen durum) ----------------

    public void SetRemoteState(BuffType held, BuffEffect fx)
    {
        if (held != Held)
        {
            var old = Held;
            Held = held;
            if (old == BuffType.Yok && held != BuffType.Yok) PickedUp?.Invoke(held);
            else if (old != BuffType.Yok && held == BuffType.Yok) Used?.Invoke(old);
        }
        if ((Effects & BuffEffect.Zirh) != 0 && (fx & BuffEffect.Zirh) == 0) Absorbed?.Invoke();
        Effects = fx;
    }

    public void SpawnMineVisual(int id, Vector3 pos) => SpawnMine(id, pos, false);

    public void RemoveMineVisual(int id, bool triggered)
    {
        int i = mines.FindIndex(m => m.id == id);
        if (i >= 0) RemoveMine(i, triggered, raiseEvent: false);
    }

    // ---------------- Mayın görüntüsü ----------------

    Mine SpawnMine(int id, Vector3 pos, bool authoritative)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "BuzMayini";
        Destroy(go.GetComponent<Collider>());
        go.transform.position = pos + Vector3.up * 0.05f;
        go.transform.localScale = new Vector3(1.8f, 0.04f, 1.8f);
        var r = go.GetComponent<Renderer>();
        var mat = new Material(FxMaterials.Aura) { color = new Color(0.6f, 0.9f, 1f, 0.75f) };
        r.sharedMaterial = mat;
        var m = new Mine { id = id, pos = pos, visual = go, authoritative = authoritative };
        mines.Add(m);
        SoundBank.Play(SoundBank.Sfx.Mine, pos, 0.6f);
        return m;
    }

    void AnimateMine(Mine m)
    {
        if (!m.visual) return;
        var r = m.visual.GetComponent<Renderer>();
        var c = r.sharedMaterial.color;
        c.a = 0.45f + Mathf.Abs(Mathf.Sin(Time.time * 5f)) * 0.4f;
        r.sharedMaterial.color = c;
    }

    void RemoveMine(int index, bool triggered, bool raiseEvent = true)
    {
        var m = mines[index];
        mines.RemoveAt(index);
        if (m.visual)
        {
            Destroy(m.visual.GetComponent<Renderer>().sharedMaterial);
            Destroy(m.visual);
        }
        if (triggered)
        {
            SnowFX.Burst(m.pos + Vector3.up * 0.3f, 1f, 40, new Color(0.7f, 0.92f, 1f));
            SoundBank.Play(SoundBank.Sfx.Mine, m.pos, 1f, 0.7f);
        }
        if (raiseEvent && m.authoritative) MineRemoved?.Invoke(m.id, m.pos, triggered);
    }

    void Update()
    {
        if (Authoritative) foreach (var m in mines) AnimateMine(m);
    }

    void OnDestroy()
    {
        foreach (var m in mines) if (m.visual) Destroy(m.visual);
    }

    // ---------------- Ekran (sadece kendi topum) ----------------

    GUIStyle slotStyle, nameStyle, fxStyle;

    void OnGUI()
    {
        if (GameUI.Active) return;
        var net = GetComponent<SnowballNetwork>();
        if (net != null && (!net.IsSpawned || !net.IsOwner)) return;
        if (slotStyle == null)
        {
            slotStyle = new GUIStyle(GUI.skin.box);
            nameStyle = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            fxStyle = new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.MiddleCenter };
        }

        float w = 300f, h = 70f;
        var r = new Rect((Screen.width - w) * 0.5f, Screen.height - h - 50f, w, h);
        GUI.Box(r, GUIContent.none, slotStyle);
        nameStyle.normal.textColor = Colors[(int)Held];
        GUI.Label(new Rect(r.x, r.y + 6, w, 32), Held == BuffType.Yok ? "Buff yok — kutulardan al" : Names[(int)Held], nameStyle);
        fxStyle.normal.textColor = Color.white;
        string hint = Held == BuffType.Yok ? "" : "Q / telefonda BUFF: kullan";
        if (Effects != BuffEffect.None) hint = "Aktif: " + Effects.ToString().Replace("Firtina", "Fırtına").Replace("Sinirsiz", "Sınırsız").Replace("Zirh", "Zırh");
        GUI.Label(new Rect(r.x, r.y + 38, w, 26), hint, fxStyle);
    }
}
