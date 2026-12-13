using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Köy yıkımı (GDD bowling finali): bitişten sonraki düz alanda yüzlerce küçük yapı.
/// Top içinden geçtikçe yapılar havaya savrulur. Büyük ve hızlı top daha geniş bir yol açar, daha çok yıkar.
/// - Çarpışma kutusu yok: yakınlık kontrolüyle her makinede yerel yıkılır (ağ trafiği yok, yüzlerce obje ucuz).
/// - Puan ve yavaşlama sadece yetkili tarafta (sunucu / çevrimdışı) uygulanır.
/// Kurulum menüsü (Parkur Pisti Kur) doldurur.
/// </summary>
public class VillageField : MonoBehaviour
{
    public static VillageField Instance { get; private set; }

    [Serializable]
    public struct Item
    {
        public Transform t;
        public float radius;  // yatay yarıçap (m)
        public float height;  // yükseklik (m)
        public int points;    // yıkım puanı
        public float mass;    // yavaşlatma ağırlığı
    }

    public Item[] items = new Item[0];
    public float cellSize = 4f;
    [Tooltip("Yıkılan her yapının topu yavaşlatma katsayısı (kütle / top boyutu² ile çarpılır).")]
    public float speedLossPerMass = 0.035f;
    [Tooltip("Yıkılan her yapı topu kütlesi × bu kadar metre eritir. Top minimuma inince yok olur.")]
    public float erodePerMass = 0.012f;
    [Tooltip("Yıkılan her yapının topu yavaşlatması (kütle / boyut² ile çarpılır). Küçük tutulur ki top erimeden durmasın.")]
    public float slowPerMass = 0.018f;
    [Tooltip("Art arda yıkımlar bu süre içinde gelirse kombo sürer (sn).")]
    public float comboWindow = 1.0f;
    [Tooltip("Kombonun her adımı puanı bu kadar artırır (x3'e kadar).")]
    public float comboStep = 0.1f;
    [Tooltip("Kardan adamlar top bu kadar yaklaşınca kaçmaya başlar (m, top yarıçapına eklenir).")]
    public float fleeRadius = 10f;
    public float fleeSpeed = 3.6f;
    [Tooltip("Kardan adam en fazla bu kadar uzaklaşabilir (m).")]
    public float fleeMax = 4.5f;
    [Tooltip("Bu kadar saniye savrulup kaybolur.")]
    public float flyLife = 1.8f;

    bool[] broken;
    Vector3[] basePos, baseScale, flyVel, spin;
    Quaternion[] baseRot;
    float[] flyAge;
    readonly List<int> flying = new List<int>();
    readonly Dictionary<long, List<int>> grid = new Dictionary<long, List<int>>();
    readonly Dictionary<SnowballController, Vector3> lastPos = new Dictionary<SnowballController, Vector3>();
    readonly List<int> query = new List<int>();
    Bounds area;
    float maxItemRadius;
    int burstsThisFrame, soundsThisFrame;

    void OnEnable() => Instance = this;
    void OnDisable() { if (Instance == this) Instance = null; }

    /// <summary>Bir yapı yıkıldı (her makinede): top, yer, kazanılan puan (kombo dahil), kombo sayısı.</summary>
    public static event Action<SnowballController, Vector3, int, int> Smashed;

    class Combo { public int count; public float last; }
    readonly Dictionary<SnowballController, Combo> combos = new Dictionary<SnowballController, Combo>();
    Vector3[] homePos;
    bool[] isSnowman;
    readonly List<int> snowmen = new List<int>();

    /// <summary>Bu topun şu anki kombosu (süresi geçtiyse 0).</summary>
    /// <summary>Bu eşya yıkıldı mı? (tanıtım: sıradaki hedefi seçmek için)</summary>
    public bool IsBroken(int i) => broken != null && i >= 0 && i < broken.Length && broken[i];

    public int ComboOf(SnowballController ball)
    {
        Combo c;
        return combos.TryGetValue(ball, out c) && Time.time - c.last <= comboWindow ? c.count : 0;
    }

    void Awake()
    {
        int n = items.Length;
        homePos = new Vector3[n];
        isSnowman = new bool[n];
        broken = new bool[n];
        basePos = new Vector3[n]; baseScale = new Vector3[n]; flyVel = new Vector3[n]; spin = new Vector3[n];
        baseRot = new Quaternion[n]; flyAge = new float[n];
        bool first = true;
        for (int i = 0; i < n; i++)
        {
            var t = items[i].t;
            if (!t) { broken[i] = true; continue; }
            basePos[i] = homePos[i] = t.position; baseRot[i] = t.rotation; baseScale[i] = t.localScale;
            if (t.name.Contains("KardanAdam")) { isSnowman[i] = true; snowmen.Add(i); }
            maxItemRadius = Mathf.Max(maxItemRadius, items[i].radius);
            long key = Key(basePos[i]);
            if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<int>();
            list.Add(i);
            if (first) { area = new Bounds(basePos[i], Vector3.one); first = false; }
            else area.Encapsulate(basePos[i]);
        }
        area.Expand(new Vector3(12f, 30f, 12f));
    }

    long Key(Vector3 p) => Key(Mathf.FloorToInt(p.x / cellSize), Mathf.FloorToInt(p.z / cellSize));
    static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

    /// <summary>Yeni yarış: her şey yerine (her makinede ayrı çağrılır).</summary>
    public void ResetAll()
    {
        if (broken == null) return;
        for (int i = 0; i < items.Length; i++)
        {
            var t = items[i].t;
            if (!t) continue;
            broken[i] = false;
            if (basePos[i] != homePos[i]) MoveItem(i, homePos[i]);
            t.SetPositionAndRotation(basePos[i], baseRot[i]);
            t.localScale = baseScale[i];
            t.gameObject.SetActive(true);
        }
        flying.Clear();
        lastPos.Clear();
        combos.Clear();
    }

    /// <summary>Yapının konumunu değiştir (ızgara hücresini de güncelle).</summary>
    void MoveItem(int i, Vector3 to)
    {
        long oldKey = Key(basePos[i]), newKey = Key(to);
        basePos[i] = to;
        if (oldKey == newKey) return;
        List<int> list;
        if (grid.TryGetValue(oldKey, out list)) list.Remove(i);
        if (!grid.TryGetValue(newKey, out list)) grid[newKey] = list = new List<int>();
        list.Add(i);
    }

    /// <summary>Kardan adamlar yaklaşan toptan zıplaya zıplaya kaçar (yerel görüntü; yıkım puanı yine sunucuda).</summary>
    void UpdateSnowmen(float dt)
    {
        float now = Time.time;
        foreach (int i in snowmen)
        {
            if (broken[i]) continue;
            var t = items[i].t;
            if (!t) continue;
            Vector3 flee = Vector3.zero;
            float danger = 0f;
            foreach (var ball in SnowballController.All)
            {
                if (!ball || ball.Consumed) continue;
                Vector3 d = basePos[i] - ball.transform.position; d.y = 0f;
                float range = fleeRadius + ball.Radius;
                float dist = d.magnitude;
                if (dist > range || dist < 0.01f) continue;
                float w = 1f - dist / range;
                flee += d / dist * w;
                danger = Mathf.Max(danger, w);
            }
            Vector3 home = homePos[i];
            if (danger > 0f && flee.sqrMagnitude > 0.0001f)
            {
                Vector3 step = flee.normalized * fleeSpeed * (0.6f + danger) * dt;
                Vector3 next = basePos[i] + step;
                Vector3 off = next - home; off.y = 0f;
                if (off.magnitude > fleeMax) next = home + off.normalized * fleeMax;
                next.y = home.y;
                MoveItem(i, next);
                // zıplayarak, kaçtığı yöne dönük
                float hop = Mathf.Abs(Mathf.Sin(now * 14f + i)) * 0.35f * danger;
                t.position = basePos[i] + Vector3.up * hop;
                t.rotation = Quaternion.LookRotation(-flee.normalized) * Quaternion.Euler(Mathf.Sin(now * 20f + i) * 8f, 0f, 0f);
            }
        }
    }

    void Update()
    {
        if (broken == null) return;
        float dt = Time.deltaTime;
        burstsThisFrame = soundsThisFrame = 0;

        foreach (var ball in SnowballController.All)
        {
            if (!ball || ball.Consumed) continue;
            Vector3 p = ball.transform.position;
            Vector3 vel = lastPos.TryGetValue(ball, out var lp) && dt > 0f ? (p - lp) / dt : Vector3.zero;
            if (vel.sqrMagnitude > 60f * 60f) vel = Vector3.zero; // ışınlanma
            lastPos[ball] = p;
            if (!area.Contains(p)) continue;
            CheckBall(ball, p, vel);
        }
        UpdateSnowmen(dt);
        AnimateFlying(dt);
    }

    void CheckBall(SnowballController ball, Vector3 p, Vector3 vel)
    {
        float r = ball.Radius;
        float reach = r + maxItemRadius;
        int x0 = Mathf.FloorToInt((p.x - reach) / cellSize), x1 = Mathf.FloorToInt((p.x + reach) / cellSize);
        int z0 = Mathf.FloorToInt((p.z - reach) / cellSize), z1 = Mathf.FloorToInt((p.z + reach) / cellSize);
        for (int x = x0; x <= x1; x++)
            for (int z = z0; z <= z1; z++)
            {
                if (!grid.TryGetValue(Key(x, z), out var list)) continue;
                foreach (int i in list)
                {
                    if (broken[i] || ball.Consumed) continue;
                    Vector3 d = basePos[i] - p;
                    float horiz = new Vector2(d.x, d.z).magnitude;
                    if (horiz > r + items[i].radius * 0.85f) continue;
                    if (p.y - r > basePos[i].y + items[i].height) continue; // üstünden uçtu
                    Smash(i, ball, p, vel);
                }
            }
    }

    void Smash(int i, SnowballController ball, Vector3 ballPos, Vector3 vel)
    {
        broken[i] = true;
        var t = items[i].t;
        Vector3 away = basePos[i] - ballPos; away.y = 0f;
        away = away.sqrMagnitude > 0.001f ? away.normalized : UnityEngine.Random.insideUnitSphere;
        float power = Mathf.Lerp(0.7f, 1.6f, Mathf.InverseLerp(0.5f, 3f, ball.CurrentSize));
        flyVel[i] = vel * UnityEngine.Random.Range(0.6f, 1.1f) + away * UnityEngine.Random.Range(2f, 6f) * power
                    + Vector3.up * UnityEngine.Random.Range(4f, 9f) * power;
        spin[i] = UnityEngine.Random.insideUnitSphere * 540f;
        flyAge[i] = 0f;
        flying.Add(i);

        if (burstsThisFrame++ < 4)
        {
            SnowFX.Burst(basePos[i] + Vector3.up * items[i].height * 0.5f, items[i].radius, 14);
            // çarpılan taraftan topun kendisinden de kar kopar
            SnowFX.Chunks(ballPos, ball.Radius, 5, away);
        }
        if (soundsThisFrame++ < 2)
            SoundBank.Play(SoundBank.Sfx.Break, basePos[i], 0.45f, UnityEngine.Random.Range(0.9f, 1.4f) / Mathf.Max(0.6f, items[i].radius));
        if (SnowballCamera.Main && SnowballCamera.Main.target == ball) SnowballCamera.Main.AddShake(0.04f + items[i].mass * 0.02f);

        // Kombo: art arda yıkımlar puanı katlar (x3'e kadar). Her makine kendi sayar; puanı sunucu yazar.
        Combo combo;
        if (!combos.TryGetValue(ball, out combo)) combos[ball] = combo = new Combo();
        float now = Time.time;
        combo.count = now - combo.last <= comboWindow ? combo.count + 1 : 1;
        combo.last = now;
        float mult = 1f + Mathf.Min(combo.count - 1, 20) * comboStep;
        int award = Mathf.Max(1, Mathf.RoundToInt(items[i].points * mult));
        Smashed?.Invoke(ball, basePos[i] + Vector3.up * items[i].height, award, combo.count);

        // Yetkili taraf: puan + yavaşlama
        if (ball.LogicAuthority) // puan sunucuda
        {
            var net = ball.GetComponent<SnowballNetwork>();
            if (net) net.ServerAddVillagePoints(award);
            else OfflinePoints += award;
        }
        if (!ball.IsRemote) // yavaşlama ve erime topu süren makinede (sahibi)
        {
            float size = Mathf.Max(0.4f, ball.CurrentSize);
            ball.Nudge(Mathf.Clamp01(1f - slowPerMass * items[i].mass / (size * size)));
            // Yıktıkça erir (büyük yapı daha çok); tamamen erirse top yok olur ve köy koşusu biter.
            ball.Erode(erodePerMass * items[i].mass);
        }
    }

    /// <summary>Çevrimdışı testte toplanan puan.</summary>
    public static int OfflinePoints;

    void AnimateFlying(float dt)
    {
        for (int k = flying.Count - 1; k >= 0; k--)
        {
            int i = flying[k];
            var t = items[i].t;
            if (!t) { flying.RemoveAt(k); continue; }
            flyAge[i] += dt;
            flyVel[i] += Physics.gravity * dt;
            t.position += flyVel[i] * dt;
            t.rotation = Quaternion.Euler(spin[i] * dt) * t.rotation;
            float fade = Mathf.InverseLerp(flyLife * 0.6f, flyLife, flyAge[i]);
            t.localScale = baseScale[i] * (1f - fade);
            if (flyAge[i] >= flyLife)
            {
                t.gameObject.SetActive(false);
                flying.RemoveAt(k);
            }
        }
    }
}
