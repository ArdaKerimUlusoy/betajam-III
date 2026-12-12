using UnityEngine;

/// <summary>
/// Topun "his" katmanı. Her makinede çalışır (online istemcide de), ağ trafiği yoktur:
/// - Arkada kar izi, hızla artan kar püskürmesi (top büyüdükçe parçacıklar da büyür)
/// - Boyuta göre kalınlaşan yuvarlanma sesi
/// - Çarpma/isabette kar patlaması + ses + (kendi topumsa) kamera sarsıntısı
/// - Zıplayıp yere inince tok ses
/// - Buff aurası (rakip bakınca "zırhı var" diyebilsin)
/// </summary>
[RequireComponent(typeof(SnowballController))]
public class SnowballFX : MonoBehaviour
{
    [Tooltip("Eski saydam iz (oluk varken gerek yok).")]
    public bool trail = false;
    [Tooltip("Karda kalıcı oluk/çukur izi.")]
    public bool groove = true;
    [Tooltip("Oluk genişliği / top çapı.")]
    public float grooveWidth = 0.62f;
    public bool spray = true;
    public bool rollSound = true;
    [Range(0f, 1f)] public float rollVolume = 0.55f;

    SnowballController ball;
    SnowballThrower thrower;
    SnowballBuffs buffs;

    TrailRenderer trailRenderer;
    SnowGroove grooveTrail;
    ParticleSystem sprayPS;
    ParticleSystem.EmissionModule sprayEmission;
    AudioSource rollSource;
    float rollLevel;
    Transform aura;
    Material auraMat;

    Vector3 lastPos;
    bool hasLast;
    float speed, airTime, refSize, ignoreShrinkUntil;
    bool grounded;
    Vector3 groundNormal = Vector3.up, groundPoint;
    readonly RaycastHit[] hits = new RaycastHit[4];

    void Awake()
    {
        ball = GetComponent<SnowballController>();
        thrower = GetComponent<SnowballThrower>();
        buffs = GetComponent<SnowballBuffs>();
    }

    void Start()
    {
        if (!thrower) thrower = GetComponent<SnowballThrower>();
        if (!buffs) buffs = GetComponent<SnowballBuffs>();
        if (thrower) thrower.Launched += OnLaunched;
        if (buffs)
        {
            buffs.PickedUp += t => Play(SoundBank.Sfx.Pickup, 0.8f);
            buffs.Used += t => Play(SoundBank.Sfx.BuffUse, 0.9f);
            buffs.Absorbed += () =>
            {
                SnowFX.Burst(transform.position, ball.Radius, 30, new Color(0.5f, 1f, 0.95f));
                Play(SoundBank.Sfx.Mine, 0.8f);
            };
        }

        if (trail) CreateTrail();
        if (groove) grooveTrail = new SnowGroove();
        if (spray) CreateSpray();
        if (rollSound) CreateRollSound();
        CreateAura();
        refSize = transform.lossyScale.x;
    }

    void OnDestroy()
    {
        if (thrower) thrower.Launched -= OnLaunched;
        if (trailRenderer) Destroy(trailRenderer.gameObject);
        if (grooveTrail != null) grooveTrail.Dispose();
        if (sprayPS) Destroy(sprayPS.gameObject);
    }

    bool IsCameraTarget => SnowballCamera.Main && SnowballCamera.Main.target == ball;

    // ---------------- Kurulum ----------------

    void CreateTrail()
    {
        var go = new GameObject("KarIzi");
        trailRenderer = go.AddComponent<TrailRenderer>();
        trailRenderer.sharedMaterial = FxMaterials.Trail;
        trailRenderer.time = 2.5f;
        trailRenderer.minVertexDistance = 0.4f;
        trailRenderer.alignment = LineAlignment.TransformZ;
        trailRenderer.textureMode = LineTextureMode.Stretch;
        trailRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        trailRenderer.receiveShadows = false;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0.7f, 0f), new GradientAlphaKey(0f, 1f) });
        trailRenderer.colorGradient = g;
        trailRenderer.emitting = false;
    }

    void CreateSpray()
    {
        var go = new GameObject("KarPuskurmesi");
        sprayPS = go.AddComponent<ParticleSystem>();
        sprayPS.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = sprayPS.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.9f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.3f);
        main.gravityModifier = 1.4f;
        main.maxParticles = 600;
        main.startColor = new Color(0.97f, 0.98f, 1f);

        var shape = sprayPS.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 35f;
        shape.radius = 0.3f;

        var col = sprayPS.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
        col.color = g;

        sprayEmission = sprayPS.emission;
        sprayEmission.rateOverTime = 0f;
        go.GetComponent<ParticleSystemRenderer>().sharedMaterial = FxMaterials.Particle;
        sprayPS.Play();
    }

    void CreateRollSound()
    {
        rollSource = gameObject.AddComponent<AudioSource>();
        rollSource.clip = SoundBank.Clip(SoundBank.Sfx.Roll);
        rollSource.loop = true;
        rollSource.volume = 0f;
        rollSource.minDistance = 6f;
        rollSource.maxDistance = 70f;
        rollSource.rolloffMode = AudioRolloffMode.Linear;
        rollSource.dopplerLevel = 0f;
        rollSource.Play();
    }

    void CreateAura()
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "BuffAura";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(transform, false);
        go.transform.localScale = Vector3.one * 1.3f; // top ile birlikte büyür
        var r = go.GetComponent<Renderer>();
        auraMat = new Material(FxMaterials.Aura);
        r.sharedMaterial = auraMat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        aura = go.transform;
        go.SetActive(false);
    }

    // ---------------- Kare kare ----------------

    void LateUpdate()
    {
        float dt = Mathf.Max(Time.deltaTime, 0.0001f);
        Vector3 p = transform.position;
        float radius = transform.lossyScale.x * 0.5f;

        if (!hasLast) { lastPos = p; hasLast = true; }
        Vector3 delta = p - lastPos;
        lastPos = p;
        if (delta.magnitude > 8f) { delta = Vector3.zero; ClearTrail(); grooveTrail?.Break(); } // ışınlanma
        float instSpeed = new Vector3(delta.x, 0f, delta.z).magnitude / dt;
        speed = Mathf.Lerp(speed, instSpeed, 1f - Mathf.Exp(-10f * dt));

        CheckGround(p, radius);
        UpdateLanding(p, radius);
        UpdateTrail(p, radius);
        UpdateGroove(radius, delta);
        UpdateSpray(p, radius, delta);
        UpdateRollSound(radius);
        UpdateHitDetection(p, radius);
        UpdateAura();
    }

    void CheckGround(Vector3 p, float radius)
    {
        int n = Physics.RaycastNonAlloc(p, Vector3.down, hits, radius + 0.4f, ~0, QueryTriggerInteraction.Ignore);
        grounded = false;
        float best = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            if (hits[i].collider.transform.IsChildOf(transform)) continue;
            if (hits[i].distance < best)
            {
                best = hits[i].distance;
                groundNormal = hits[i].normal;
                groundPoint = hits[i].point;
                grounded = true;
            }
        }
    }

    void UpdateLanding(Vector3 p, float radius)
    {
        if (!grounded) { airTime += Time.deltaTime; return; }
        if (airTime > 0.4f)
        {
            SnowFX.Burst(groundPoint, radius, 25);
            Play(SoundBank.Sfx.Land, Mathf.Clamp01(airTime));
            if (IsCameraTarget) SnowballCamera.Main.AddShake(Mathf.Clamp(airTime * 0.25f, 0.1f, 0.4f));
        }
        airTime = 0f;
    }

    void UpdateTrail(Vector3 p, float radius)
    {
        if (!trailRenderer) return;
        trailRenderer.transform.position = grounded ? groundPoint + groundNormal * 0.04f : p - Vector3.up * radius;
        trailRenderer.transform.rotation = Quaternion.LookRotation(groundNormal);
        trailRenderer.widthMultiplier = radius * 1.4f;
        trailRenderer.emitting = grounded && speed > 1f;
    }

    void UpdateGroove(float radius, Vector3 delta)
    {
        if (grooveTrail == null) return;
        if (!grounded) { grooveTrail.Break(); return; }
        Vector3 dir = Vector3.ProjectOnPlane(delta, groundNormal);
        if (dir.sqrMagnitude < 0.000001f) return;
        grooveTrail.Add(groundPoint, groundNormal, dir.normalized, radius * 2f * grooveWidth);
    }

    void UpdateSpray(Vector3 p, float radius, Vector3 delta)
    {
        if (!sprayPS) return;
        Vector3 back = delta.sqrMagnitude > 0.0001f ? -new Vector3(delta.x, 0f, delta.z).normalized : -ball.Forward;
        sprayPS.transform.position = (grounded ? groundPoint : p - Vector3.up * radius) + back * radius * 0.8f + Vector3.up * 0.1f;
        sprayPS.transform.rotation = Quaternion.LookRotation((back + Vector3.up * 0.9f).normalized);
        var main = sprayPS.main;
        main.startSizeMultiplier = Mathf.Lerp(0.6f, 1.6f, Mathf.InverseLerp(0.4f, 3f, radius * 2f));
        sprayEmission.rateOverTime = grounded ? Mathf.Clamp(speed - 2f, 0f, 30f) * 3f * Mathf.Max(0.6f, radius * 2f) : 0f;
    }

    void UpdateRollSound(float radius)
    {
        if (!rollSource) return;
        // Yuvarlanma sesi yumuşak açılıp kapanır; ses ayarı ise anında uygulanır.
        float target = grounded ? Mathf.Clamp01(speed / 20f) * rollVolume : 0f;
        rollLevel = Mathf.MoveTowards(rollLevel, target, Time.deltaTime * 2f);
        rollSource.volume = rollLevel * SoundBank.MasterVolume;
        // GDD: boyuta göre kalınlaşır
        rollSource.pitch = Mathf.Lerp(1.35f, 0.55f, Mathf.InverseLerp(0.4f, 3f, radius * 2f)) * Mathf.Lerp(0.85f, 1.15f, Mathf.Clamp01(speed / 25f));
        rollSource.spatialBlend = IsCameraTarget ? 0f : 1f;
    }

    void UpdateHitDetection(Vector3 p, float radius)
    {
        // Boyut ağdan yumuşakça geldiği için "ani düşüşü" birikimli algılıyoruz.
        float size = radius * 2f;
        if (Time.time < ignoreShrinkUntil || ball.Held) { refSize = size; return; }
        if (size > refSize) refSize = size;
        else if (size < refSize * 0.97f)
        {
            float drop = (refSize - size) / refSize;
            refSize = size;
            SnowFX.Burst(p, radius, 30);
            // topun çevresinden kopan kar parçaları: ne kadar çok küçüldüyse o kadar çok
            SnowFX.Chunks(p, radius, Mathf.RoundToInt(Mathf.Lerp(8f, 30f, Mathf.Clamp01(drop * 6f))));
            Play(SoundBank.Sfx.Hit, Mathf.Clamp01(0.5f + drop * 4f));
            if (IsCameraTarget) SnowballCamera.Main.AddShake(Mathf.Clamp(0.3f + drop * 3f, 0.3f, 1f));
            PhoneHaptics.Buzz(ball, drop > 0.07f ? PhoneHaptics.Crash : PhoneHaptics.Bump);
        }
    }

    void UpdateAura()
    {
        if (!aura) return;
        BuffEffect fx = buffs ? buffs.Effects : BuffEffect.None;
        bool on = fx != BuffEffect.None;
        if (aura.gameObject.activeSelf != on) aura.gameObject.SetActive(on);
        if (!on) return;
        Color c = SnowballBuffs.AuraColor(fx);
        c.a = 0.22f + Mathf.Sin(Time.time * 6f) * 0.08f;
        auraMat.color = c;
        aura.localScale = Vector3.one * (1.3f + Mathf.Sin(Time.time * 4f) * 0.05f);
    }

    void ClearTrail()
    {
        if (trailRenderer) trailRenderer.Clear();
    }

    void OnLaunched(Vector3 position)
    {
        ignoreShrinkUntil = Time.time + 0.9f; // kendi atışımın küçülmesi "çarpma" sayılmasın
        Play(SoundBank.Sfx.Throw, 0.8f);
    }

    void Play(SoundBank.Sfx sfx, float volume)
    {
        SoundBank.Play(sfx, IsCameraTarget ? (Vector3?)null : transform.position, volume);
    }
}
