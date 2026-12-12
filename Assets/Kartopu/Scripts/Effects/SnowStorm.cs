using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Yarış sırasında 1-2 kez çıkan kısa kar fırtınası: sert yan rüzgâr, yatay savrulan kar çizgileri,
/// sis yaklaşır (görüş azalır), renkler soğur, rüzgâr uğultusu. ~10 sn sürer, sonra eski havaya döner.
/// Pistin belli noktalarında tetiklenir (takip edilen topun ilerlemesine göre), bu yüzden ağ senkronu gerekmez:
/// o noktaya gelen her oyuncu fırtınaya girer. Sadece görüntü/ses: oynanışa dokunmaz.
/// Sahneye bir şey eklemek gerekmez: SnowballCamera olan her sahnede kendiliğinden kurulur.
/// </summary>
public class SnowStorm : MonoBehaviour
{
    public static SnowStorm Instance { get; private set; }

    /// <summary>0 = sakin, 1 = fırtınanın tepesi. GameSnowfall da bunu okur.</summary>
    public static float Intensity { get; private set; }
    /// <summary>Anlık rüzgâr (dünya uzayında, m/sn). Fırtına yokken sıfır.</summary>
    public static Vector3 Wind { get; private set; }

    /// <summary>Takip edilen oyuncu için fırtına başladı (UI uyarısı için).</summary>
    public static event System.Action Started;

    [Header("Zamanlama (sn)")]
    public float buildUp = 2.5f;
    public float hold = 7.5f;
    public float fadeOut = 3f;

    [Header("Nerede (pistin oranı)")]
    [Tooltip("Her satır bir fırtına: pistin bu aralığında rastgele bir noktada çıkar.")]
    public Vector2[] stormRanges = { new Vector2(0.28f, 0.42f), new Vector2(0.62f, 0.76f) };
    [Tooltip("Pist bulunamazsa: yarış başından bu saniyelerde.")]
    public float[] fallbackTimes = { 25f, 60f };

    [Header("Görünüm")]
    public float stormFogStart = 3f;
    public float stormFogEnd = 60f;
    public Color stormFogColor = new Color(0.42f, 0.47f, 0.6f);
    public float windSpeed = 26f;
    public float streakRate = 1600f;

    ParticleSystem streaks;
    AudioSource windSrc;
    Volume volume;
    Transform cam;
    Camera camComp;

    float[] triggers;      // ilerleme (m) ya da süre (sn)
    bool useTime;
    int nextTrigger;
    float stormAge = -1f;  // <0 = fırtına yok
    float windSide = 1f;
    float gustT;
    RaceState lastState = RaceState.Lobi;
    bool raceArmed;

    // Fırtına öncesi hava (her sakin karede tazelenir → NightAtmosphere ne ayarladıysa ona döner)
    bool baseFog;
    FogMode baseFogMode;
    float baseFogStart, baseFogEnd;
    Color baseFogColor, baseBg;
    bool appliedLastFrame;

    float Total => buildUp + hold + fadeOut;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, m) => Ensure();
        Ensure();
    }

    static void Ensure()
    {
        var sc = FindFirstObjectByType<SnowballCamera>();
        if (!sc || sc.GetComponentInChildren<SnowStorm>()) return;
        var go = new GameObject("KarFirtinasi");
        go.transform.SetParent(sc.transform, false);
        go.AddComponent<SnowStorm>();
    }

    void Awake() => Instance = this;

    void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
            Intensity = 0f;
            Wind = Vector3.zero;
        }
        if (appliedLastFrame) RestoreWeather();
        if (volume && volume.sharedProfile) Destroy(volume.sharedProfile);
    }

    void Start()
    {
        cam = transform.parent;
        camComp = cam ? cam.GetComponent<Camera>() : null;
        BuildStreaks();
        BuildVolume();
        BuildWindSound();
    }

    // ---------------- Kurulum ----------------

    void BuildStreaks()
    {
        var go = new GameObject("FirtinaCizgileri");
        go.transform.SetParent(transform, false);
        streaks = go.AddComponent<ParticleSystem>();
        streaks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = streaks.main;
        main.loop = true;
        main.duration = 5f;
        main.maxParticles = 4000;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.emitterVelocityMode = ParticleSystemEmitterVelocityMode.Transform;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.6f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f);
        main.startColor = new Color(0.92f, 0.95f, 1f, 0.75f);
        main.gravityModifier = 0f;

        var em = streaks.emission;
        em.rateOverTime = 0f;

        // Kameranın etrafında ve önünde kutu; rüzgâr yandan estiği için geniş
        var sh = streaks.shape;
        sh.shapeType = ParticleSystemShapeType.Box;
        sh.scale = new Vector3(46f, 12f, 40f);
        sh.position = new Vector3(0f, 2f, 14f);

        // Kamerayla birlikte gitsin (yoksa hızlı giderken taneler hemen geride kalır)
        var inh = streaks.inheritVelocity;
        inh.enabled = true;
        inh.mode = ParticleSystemInheritVelocityMode.Current;
        inh.curve = new ParticleSystem.MinMaxCurve(0.9f);

        var vel = streaks.velocityOverLifetime;
        // Not: x/y/z eğrileri aynı modda olmalı (hepsi iki sabit arası) ve modül eğriler kurulduktan sonra açılmalı,
        // yoksa Unity "Particle Velocity curves must all be in the same mode" hatası verir.
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(0f, 0f);
        vel.y = new ParticleSystem.MinMaxCurve(-5f, -2.5f);
        vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
        vel.enabled = true;

        var noise = streaks.noise;
        noise.enabled = true;
        noise.strength = 1.4f;
        noise.frequency = 0.5f;
        noise.scrollSpeed = 0.8f;

        var col = streaks.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
        col.color = g;

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = FxMaterials.Particle;
        r.renderMode = ParticleSystemRenderMode.Stretch;   // rüzgârda savrulan çizgiler
        r.velocityScale = 0.05f;
        r.lengthScale = 1.5f;
        r.maxParticleSize = 0.02f;   // kameraya yaklaşan tane ekranı kaplamasın
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;

        streaks.Play();
    }

    void BuildVolume()
    {
        var go = new GameObject("FirtinaPostProcessing");
        go.transform.SetParent(transform, false);
        volume = go.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 11f;   // gece ayarının (10) üstüne karışır
        volume.weight = 0f;
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        volume.sharedProfile = profile;

        var color = profile.Add<ColorAdjustments>(true);
        color.saturation.Override(-40f);
        color.postExposure.Override(0.35f);
        color.contrast.Override(-6f);

        var wb = profile.Add<WhiteBalance>(true);
        wb.temperature.Override(-22f);

        // Kenarlar buzlanmış gibi açık mavi-beyaz
        var vig = profile.Add<Vignette>(true);
        vig.intensity.Override(0.42f);
        vig.smoothness.Override(0.6f);
        vig.color.Override(new Color(0.72f, 0.78f, 0.9f));
    }

    void BuildWindSound()
    {
        windSrc = gameObject.AddComponent<AudioSource>();
        windSrc.clip = WindClip();
        windSrc.loop = true;
        windSrc.spatialBlend = 0f;
        windSrc.volume = 0f;
        windSrc.playOnAwake = false;
    }

    /// <summary>Uğuldayan rüzgâr: filtrelenmiş gürültü, yavaş dalgalanan genlik. Döngü ekleri duyulmasın diye uçlar karışık.</summary>
    static AudioClip WindClip()
    {
        const int rate = 22050;
        const float seconds = 6f;
        int n = (int)(rate * seconds);
        var data = new float[n];
        var rng = new System.Random(99);
        float lp1 = 0f, lp2 = 0f;
        for (int i = 0; i < n; i++)
        {
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            float t = (float)i / rate;
            // filtre frekansı yavaşça gezinsin → "vuuu" ıslığı
            float cut = 0.035f + 0.025f * Mathf.Sin(t * 1.3f) + 0.015f * Mathf.Sin(t * 3.7f + 1f);
            lp1 += (white - lp1) * cut;
            lp2 += (lp1 - lp2) * cut;
            float amp = 0.75f + 0.25f * Mathf.Sin(t * 2f * Mathf.PI / seconds * 2f);
            data[i] = lp2 * 9f * amp;
        }
        // döngü dikişini yumuşat
        int fade = rate / 2;
        for (int i = 0; i < fade; i++)
        {
            float k = (float)i / fade;
            data[i] = data[i] * k + data[n - fade + i] * (1f - k);
        }
        System.Array.Resize(ref data, n - fade);
        float peak = 0.001f;
        foreach (var v in data) peak = Mathf.Max(peak, Mathf.Abs(v));
        for (int i = 0; i < data.Length; i++) data[i] = data[i] / peak * 0.9f;
        var clip = AudioClip.Create("Ruzgar", data.Length, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    // ---------------- Zamanlama ----------------

    void ArmRace()
    {
        raceArmed = true;
        nextTrigger = 0;
        stormAge = -1f;
        var path = TrackPath.Instance;
        float len = path ? (path.finishDistance > 0f ? path.finishDistance : path.Length) : 0f;
        useTime = len < 50f;
        if (useTime)
        {
            triggers = (float[])fallbackTimes.Clone();
        }
        else
        {
            triggers = new float[stormRanges.Length];
            for (int i = 0; i < triggers.Length; i++)
                triggers[i] = Random.Range(stormRanges[i].x, stormRanges[i].y) * len;
        }
        System.Array.Sort(triggers);
    }

    void UpdateSchedule()
    {
        var rm = RaceManager.Instance;
        RaceState st = rm && rm.IsSpawned ? rm.State : RaceState.Yaris; // ağsız deneme sahnesi: hep yarış
        if (st == RaceState.Yaris && (lastState != RaceState.Yaris || !raceArmed)) ArmRace();
        if (st == RaceState.Lobi || st == RaceState.GeriSayim) raceArmed = false;
        lastState = st;

        if (st != RaceState.Yaris || stormAge >= 0f || triggers == null || nextTrigger >= triggers.Length) return;

        float now;
        if (useTime) now = rm && rm.IsSpawned ? rm.Elapsed : Time.timeSinceLevelLoad;
        else
        {
            var sc = SnowballCamera.Main;
            var ball = sc ? sc.target : null;
            if (!ball) return;
            now = RaceProgress.Of(ball.transform.position);
        }
        if (now >= triggers[nextTrigger])
        {
            nextTrigger++;
            BeginStorm();
        }
    }

    /// <summary>Elle fırtına başlat (test ya da başka bir olay için).</summary>
    public void BeginStorm()
    {
        if (stormAge >= 0f) return;
        stormAge = 0f;
        windSide = Random.value < 0.5f ? -1f : 1f;
        gustT = Random.value * 100f;
        if (windSrc && !windSrc.isPlaying) windSrc.Play();
        Started?.Invoke();
    }

    // ---------------- Kare kare ----------------

    void Update()
    {
        UpdateSchedule();

        float k = 0f;
        if (stormAge >= 0f)
        {
            stormAge += Time.deltaTime;
            float t = stormAge;
            if (t < buildUp) k = Mathf.SmoothStep(0f, 1f, t / buildUp);
            else if (t < buildUp + hold) k = 1f;
            else k = 1f - Mathf.SmoothStep(0f, 1f, (t - buildUp - hold) / fadeOut);
            if (t >= Total) { stormAge = -1f; k = 0f; }
        }

        // Ani sağanaklar: rüzgâr sabit değil, kükreyerek gelir
        gustT += Time.deltaTime * 0.9f;
        float gust = Mathf.Lerp(0.65f, 1.25f, Mathf.PerlinNoise(gustT, 0.37f));
        Intensity = k;

        // Rüzgâr kameranın yanından (pist boyunca ilerlerken yandan vurur), biraz da arkadan
        Vector3 fwd = cam ? cam.forward : Vector3.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
        fwd.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, fwd);
        Vector3 windDir = (right * windSide + fwd * -0.25f).normalized;
        Wind = windDir * windSpeed * k * gust;

        ApplyWeather(k);
        ApplyStreaks(k, gust);
        ApplySound(k, gust);

        if (volume) volume.weight = k;

        // Tepede ara ara sarsıntı
        if (k > 0.6f && gust > 1.05f && SnowballCamera.Main && Random.value < Time.deltaTime * 2f)
            SnowballCamera.Main.AddShake(0.12f);
    }

    void LateUpdate()
    {
        // Kutu kameranın baktığı yöne dönsün ama yere paralel kalsın
        if (!cam) return;
        Vector3 f = cam.forward;
        f.y = 0f;
        if (f.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(f.normalized, Vector3.up);
    }

    void ApplyStreaks(float k, float gust)
    {
        if (!streaks) return;
        var em = streaks.emission;
        em.rateOverTime = streakRate * k * Mathf.Lerp(0.8f, 1.2f, gust - 0.65f);
        var vel = streaks.velocityOverLifetime;
        Vector3 w = Wind;
        vel.x = new ParticleSystem.MinMaxCurve(w.x * 0.8f, w.x * 1.2f);
        vel.z = new ParticleSystem.MinMaxCurve(w.z * 0.8f, w.z * 1.2f);
    }

    void ApplySound(float k, float gust)
    {
        if (!windSrc) return;
        float v = k * Mathf.Lerp(0.6f, 1f, gust - 0.65f) * 0.75f * SoundBank.MasterVolume;
        windSrc.volume = v;
        windSrc.pitch = 0.85f + 0.3f * k * gust;
        if (k <= 0f && windSrc.isPlaying) windSrc.Stop();
    }

    void ApplyWeather(float k)
    {
        if (k <= 0f)
        {
            if (appliedLastFrame) { RestoreWeather(); appliedLastFrame = false; }
            CaptureBase();
            return;
        }
        if (!appliedLastFrame) CaptureBase();
        appliedLastFrame = true;

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        float fs = baseFog ? baseFogStart : 300f, fe = baseFog ? baseFogEnd : 600f;
        RenderSettings.fogStartDistance = Mathf.Lerp(fs, stormFogStart, k);
        RenderSettings.fogEndDistance = Mathf.Lerp(fe, stormFogEnd, k);
        Color fc = Color.Lerp(baseFogColor, stormFogColor, k);
        RenderSettings.fogColor = fc;
        // Arka plan sisle aynı renge gelsin (yoksa ufukta keskin çizgi kalır)
        var c = camComp ? camComp : Camera.main;
        if (c && !c.targetTexture) c.backgroundColor = Color.Lerp(baseBg, stormFogColor, k);
    }

    void CaptureBase()
    {
        baseFog = RenderSettings.fog;
        baseFogMode = RenderSettings.fogMode;
        baseFogStart = RenderSettings.fogStartDistance;
        baseFogEnd = RenderSettings.fogEndDistance;
        baseFogColor = RenderSettings.fogColor;
        var c = camComp ? camComp : Camera.main;
        baseBg = c ? c.backgroundColor : baseFogColor;
    }

    void RestoreWeather()
    {
        RenderSettings.fog = baseFog;
        RenderSettings.fogMode = baseFogMode;
        RenderSettings.fogStartDistance = baseFogStart;
        RenderSettings.fogEndDistance = baseFogEnd;
        RenderSettings.fogColor = baseFogColor;
        var c = camComp ? camComp : Camera.main;
        if (c && !c.targetTexture) c.backgroundColor = baseBg;
    }
}
