using UnityEngine;

/// <summary>
/// Oyun içi hafif kar yağışı. Kameraya bağlı geniş bir kutudan, kameranın biraz önüne ve üstüne yağar;
/// taneler küçük ve seyrek, yakına gelenler ekranda büyümez (görüşü kapatmaz).
/// Sahneye bir şey eklemek gerekmez: SnowballCamera olan her sahnede kendiliğinden kurulur.
/// </summary>
public class GameSnowfall : MonoBehaviour
{
    [Tooltip("Saniyede düşen tane sayısı.")]
    public float rate = 700f;

    ParticleSystem ps;
    Transform cam;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, m) => Ensure();
        Ensure();
    }

    static void Ensure()
    {
        var sc = FindFirstObjectByType<SnowballCamera>();
        if (!sc || sc.GetComponentInChildren<GameSnowfall>()) return;
        var go = new GameObject("KarYagisi");
        go.transform.SetParent(sc.transform, false);
        go.AddComponent<GameSnowfall>();
    }

    void Start()
    {
        cam = transform.parent;
        ps = gameObject.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.duration = 5f;
        main.maxParticles = 12000;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.emitterVelocityMode = ParticleSystemEmitterVelocityMode.Transform;
        main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 8f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.16f);
        main.startColor = new Color(1f, 1f, 1f, 0.9f);
        main.gravityModifier = 0f;

        var em = ps.emission;
        em.rateOverTime = rate;

        // Kameranın önünde ve üstünde geniş, yassı kutu
        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Box;
        sh.scale = new Vector3(56f, 1f, 60f);
        sh.position = new Vector3(0f, 12f, 20f);

        // Taneler kamerayla birlikte ilerlesin: hızlı giderken kar kutusu geride kalıp yağış kesilmesin.
        // Hızın küçük bir kısmı aktarılmaz → kar yine akıp geçiyormuş gibi görünür.
        var inh = ps.inheritVelocity;
        inh.enabled = true;
        inh.mode = ParticleSystemInheritVelocityMode.Current;
        inh.curve = new ParticleSystem.MinMaxCurve(0.85f);

        var vel = ps.velocityOverLifetime;
        // Not: x/y/z eğrileri aynı modda olmalı (hepsi iki sabit arası) ve modül eğriler kurulduktan sonra açılmalı,
        // yoksa Unity "Particle Velocity curves must all be in the same mode" hatası verir.
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(0.2f, 0.9f);   // hafif rüzgâr
        vel.y = new ParticleSystem.MinMaxCurve(-2.4f, -1.4f);
        vel.z = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);
        vel.enabled = true;

        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.6f;
        noise.frequency = 0.35f;
        noise.scrollSpeed = 0.2f;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(1f, 0.85f), new GradientAlphaKey(0f, 1f) });
        col.color = g;

        var r = GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = FxMaterials.Particle;
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.maxParticleSize = 0.016f;   // kameraya çok yaklaşan tane ekranı kaplamasın
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;

        // İlk karede ekran boş görünmesin: havayı önceden doldur
        ps.Simulate(6f, true, true);
        ps.Play();
    }

    void Update()
    {
        if (!ps) return;
        // Fırtınada yağış yoğunlaşır ve rüzgârla yana savrulur
        float k = SnowStorm.Intensity;
        Vector3 w = SnowStorm.Wind;
        var em = ps.emission;
        em.rateOverTime = rate * (1f + k * 1.5f);
        var vel = ps.velocityOverLifetime;
        vel.x = new ParticleSystem.MinMaxCurve(0.2f + w.x * 0.7f, 0.9f + w.x);
        vel.z = new ParticleSystem.MinMaxCurve(-0.3f + w.z * 0.7f, 0.3f + w.z);
    }

    void LateUpdate()
    {
        // Kutu kameranın baktığı yöne dönsün ama yere paralel kalsın
        if (!cam) return;
        Vector3 f = cam.forward;
        f.y = 0f;
        if (f.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(f.normalized, Vector3.up);
    }
}
