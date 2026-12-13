using UnityEngine;

/// <summary>
/// AI VS modunda yapay zekâ rakibin beyni (yalnızca sunucuda çalışır).
/// Zorluk oyuncuya göre: her bot oyuncunun pist üzerindeki konumuna göre kendine bir hedef mesafe tutar
/// (biri biraz önde, biri yanında, biri biraz arkada; bu mesafeler yavaşça yer değiştirir). Oyuncu hızlıysa
/// botlar da hızlanır, yavaşsa onlar da yavaşlar → ne kolay ne zor. Kar atma sıklığı da oyuncunun
/// kendi kar atma sıklığını taklit eder.
/// Pisti ileriden takip eder, kendine yavaşça değişen bir şerit seçer, önündeki ezemeyeceği engelden kaçar,
/// elindeki buff'ı biraz bekletip kullanır, önündeki rakibe kar atar, takılırsa son checkpoint'e döner.
/// </summary>
public class SnowballBot
{
    readonly SnowballNetwork net;
    readonly SnowballController ball;
    readonly SnowballBuffs buffs;
    readonly float skill, seed, aim;

    /// <summary>Tanıtım: bu topu kovala (yutma sahnesi için).</summary>
    public SnowballController Hunt;
    public float HuntUntil;

    int hint, humanHint;
    float speedMul = 1f;
    readonly int index;

    // Oyuncuya göre hedef mesafe (m): + önde, - arkada
    // Zor mod: biri öne kaçmaya çalışır (kazanmaya oynar), biri yanında, biri hemen arkada pusuda
    static readonly float[] Offsets = { 22f, 6f, -6f };

    // Oyuncunun kar atma alışkanlığı (tüm botlar ortak)
    static SnowballThrower watchedThrower;
    static int humanThrows;
    static float watchStart;
    static void OnHumanThrew(int a, Vector3 b, Vector3 c, SnowballController d, byte e) => humanThrows++;
    float lane, avoidLane, avoidUntil, buffAt = -1f, nextThrow, stuckTime;
    float wallLane, wallLaneUntil, nextWallScan;
    int wallHint;

    // Üç bot farklı karakterde: biri hızlı, biri saldırgan, biri temkinli
    static readonly float[] Skills = { 1f, 1f, 0.97f };
    static readonly float[] Aims = { 0.94f, 0.9f, 0.96f };

    public SnowballBot(SnowballNetwork net, int index)
    {
        this.net = net;
        ball = net.Ball;
        buffs = net.GetComponent<SnowballBuffs>();
        skill = Skills[Mathf.Abs(index) % Skills.Length];
        aim = Aims[Mathf.Abs(index) % Aims.Length];
        seed = 3.7f + index * 13.1f;
        this.index = index;
        nextThrow = Time.time + 4f;
    }

    /// <summary>Bu bilgisayarın (host) oyuncusu; kar atışlarını da sayar.</summary>
    static SnowballNetwork Human()
    {
        foreach (var p in SnowballNetwork.All)
        {
            if (!p || !p.IsMine || !p.Ball) continue;
            var t = p.GetComponent<SnowballThrower>();
            if (t && t != watchedThrower)
            {
                if (watchedThrower) watchedThrower.Thrown -= OnHumanThrew;
                watchedThrower = t;
                watchedThrower.Thrown += OnHumanThrew;
                humanThrows = 0;
                watchStart = Time.time;
            }
            return p;
        }
        return null;
    }

    /// <summary>Oyuncu ne sıklıkta kar atıyorsa botlar da aşağı yukarı öyle (3–10 sn arası).</summary>
    static float ThrowInterval()
    {
        float played = Time.time - watchStart;
        if (played < 20f) return 5f;
        return Mathf.Clamp(played / Mathf.Max(1, humanThrows), 3f, 10f);
    }

    /// <summary>Bu fizik adımının girdisi: x = direksiyon, y = gaz. fire/useBuff: kar at / buff kullan.</summary>
    public Vector2 Think(out bool fire, out bool useBuff)
    {
        fire = useBuff = false;
        var path = TrackPath.Instance;
        if (!path || path.points == null || path.points.Length < 2) return new Vector2(0f, skill);

        float dt = Time.fixedDeltaTime;
        Vector3 p = ball.transform.position;
        int n = path.points.Length;
        int i = path.Nearest(p, ref hint);
        float speed = ball.Speed;
        float look = 9f + speed * 0.7f;
        int j = Mathf.Min(n - 1, i + Mathf.CeilToInt(look / Mathf.Max(0.5f, path.step)));
        float hw = Mathf.Max(0.5f, (j < path.widths.Length ? path.widths[j] : 20f) * 0.5f - ball.Radius - 1.2f);

        // Tercih edilen şerit: yavaşça kayan gürültü (her bot farklı)
        float wanted = (Mathf.PerlinNoise(seed, Time.time * 0.07f) * 2f - 1f) * 0.6f * hw;

        // Önünde ezemeyeceğim bir şey varsa yana kaç
        Vector3 fwd = ball.Forward;
        float r = Mathf.Max(0.3f, ball.Radius * 0.85f);
        if (Physics.SphereCast(p + Vector3.up * 0.15f, r, fwd, out RaycastHit hit, 5f + speed * 0.6f,
                               Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            && !hit.collider.transform.IsChildOf(ball.transform))
        {
            var ob = hit.collider.GetComponentInParent<Obstacle>();
            bool canCrush = ob && ob.crushable && ball.Tier >= ob.crushFrom;
            bool ground = hit.normal.y > 0.55f; // rampa / yokuş: kaçılacak şey değil
            if (!canCrush && !ground)
            {
                Vector3 right = i < path.rights.Length ? path.rights[i] : Vector3.Cross(Vector3.up, fwd);
                float side = Vector3.Dot(hit.point - p, right);
                float dodge = (side >= 0f ? -1f : 1f) * (r * 2f + 3f);
                avoidLane = Mathf.Clamp(lane + dodge, -hw, hw);
                avoidUntil = Time.time + 0.9f;
            }
        }
        // Buz Kalesi: ezemeyeceğim bir buz duvarı sırası yaklaşıyorsa çok önceden en yakın kapının şeridine geç
        if (Time.time >= nextWallScan)
        {
            nextWallScan = Time.time + 0.2f;
            wallLaneUntil = 0f;
            float bestAlong = 50f;
            foreach (var o in Obstacle.All)
            {
                if (!o || o.type != ObstacleType.BuzDuvar || o.IsBroken) continue;
                if (o.crushable && ball.Tier >= o.crushFrom) continue;      // kırıp geçerim
                Vector3 v = o.transform.position - p; v.y = 0f;
                float along = Vector3.Dot(v, fwd);
                if (along < -1f || along > bestAlong) continue;
                // şu anki gidişime en yakın kapı
                Vector3 aim = p + fwd * Mathf.Max(0f, along);
                if (!o.NearestGap(aim, out Vector3 gap)) continue;
                int gi = path.Nearest(gap, ref wallHint);
                Vector3 rgt = gi < path.rights.Length ? path.rights[gi] : Vector3.Cross(Vector3.up, fwd);
                float gapLane = Vector3.Dot(gap - path.points[gi], rgt);
                bestAlong = along;
                wallLane = gapLane;
                wallLaneUntil = Time.time + 0.6f;
            }
        }
        float targetLane = Time.time < wallLaneUntil ? wallLane : Time.time < avoidUntil ? avoidLane : wanted;
        // Kapıya hizalanırken daha çabuk kay (duvara çok yaklaşmadan önce hizalansın)
        float laneSpeed = Time.time < wallLaneUntil ? 12f : 7f;
        float laneMax = Time.time < wallLaneUntil ? Mathf.Max(hw, Mathf.Abs(wallLane)) : hw;
        lane = Mathf.MoveTowards(lane, Mathf.Clamp(targetLane, -laneMax, laneMax), laneSpeed * dt);

        Vector3 target = path.points[j] + (j < path.rights.Length ? path.rights[j] : Vector3.right) * lane;
        // Tanıtım: avını kovala
        if (Hunt && Time.time < HuntUntil && !Hunt.Held && !Hunt.Consumed)
        {
            Vector3 hp = Hunt.transform.position + Hunt.CurrentVelocity * 0.3f;
            if ((hp - p).sqrMagnitude < 35f * 35f) target = hp;
        }
        Vector3 to = target - p;
        to.y = 0f;
        float desired = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
        float d = Mathf.DeltaAngle(ball.Heading, desired);
        float steer = Mathf.Clamp(d / 18f, -1f, 1f);
        float throttle = skill * (Mathf.Abs(d) > 55f ? 0.55f : 1f);

        // Takıldıysa (duvara gömüldü vb.) son checkpoint'e dön
        var race = RaceManager.Instance;
        bool racing = race == null || race.State == RaceState.Yaris;

        // Oyuncuya göre hız: hedef mesafemin ne kadar önündeysem o kadar yavaşla, gerisindeysem hızlan
        var human = Human();
        float wantMul = 1f;
        ball.growthMultiplier = 1f;
        if (racing && human && human != net && !human.Ball.Consumed && !(race && race.HasFinished(human.Slot)))
        {
            float myP = i * path.step;
            float humanP = path.Nearest(human.transform.position, ref humanHint) * path.step;
            float offset = Offsets[index % Offsets.Length] + (Mathf.PerlinNoise(seed + 50f, Time.time * 0.05f) * 2f - 1f) * 10f;
            float diff = myP - (humanP + offset);
            // Gerideyse yetiş (35 m geride ≈ %35 daha hızlı); öndeyse neredeyse hiç bekleme yok → botlar da kazanabilir.
            // Işınlanma yok: her şey pistte, gözle görülür şekilde olur.
            wantMul = diff < 0f ? 1f + Mathf.Min(0.35f, -diff * 0.01f) : 1f - Mathf.Min(0.06f, diff * 0.002f);

            // Oyuncudan çok küçük kaldıysa daha hızlı büyü (küçük top engellerde çok yavaşlıyor)
            if (ball.TargetSize < human.Ball.TargetSize * 0.85f) ball.growthMultiplier = 1.8f;
        }
        speedMul = Mathf.MoveTowards(speedMul, wantMul, 0.6f * dt);
        ball.speedMultiplier = speedMul;
        if (speedMul < 0.95f) throttle *= Mathf.Lerp(0.7f, 1f, Mathf.Clamp01((speedMul - 0.8f) / 0.15f));
        if (racing && !ball.Autopilot && !ball.Held && speed < 1.2f) stuckTime += dt; else stuckTime = 0f;
        if (stuckTime > 2.5f) { stuckTime = 0f; ball.RespawnAfterFall(); }

        // Buff: alınca biraz beklet, sonra kullan
        if (buffs && buffs.Held != BuffType.Yok)
        {
            if (buffAt < 0f) buffAt = Time.time + Random.Range(0.8f, 3.5f);
            else if (Time.time >= buffAt) { useBuff = true; buffAt = -1f; }
        }
        else buffAt = -1f;

        // Kar at: tam önümde 30 m içinde bir rakip varsa
        if (racing && Time.time >= nextThrow && ball.TargetSize > 0.9f)
        {
            foreach (var other in SnowballNetwork.All)
            {
                if (!other || other == net || !other.Ball || other.Ball.Consumed || other.Ball.Held) continue;
                Vector3 v = other.transform.position - p;
                float dist = v.magnitude;
                if (dist < 4f || dist > 30f) continue;
                if (Vector3.Dot(v / dist, fwd) < aim) continue;
                fire = true;
                nextThrow = Time.time + ThrowInterval() * Random.Range(0.7f, 1.3f);
                break;
            }
        }
        return new Vector2(steer, throttle);
    }
}
