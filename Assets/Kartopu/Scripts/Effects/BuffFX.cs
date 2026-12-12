using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Buff'ların dünyadaki "his" katmanı (her makinede, her topta; ağ trafiği yok):
/// - Buff alınca: renkli kar patlaması
/// - Buff kullanınca: buff rengi genişleyen halka + patlama + buff'a özel ses
/// - Etki sürerken: topun çevresinde parçacıklar (Turbo: arkada turuncu iz, Fırtına: dönen kar, Zırh: buz pırıltısı...)
/// - Zırh bir darbeyi emince: buz kırılması
/// Ekrandaki yazı/çerçeve/kamera tarafı GameUI'dedir (sadece kendi topun için).
/// </summary>
[RequireComponent(typeof(SnowballController))]
public class BuffFX : MonoBehaviour
{
    SnowballController ball;
    SnowballBuffs buffs;
    ParticleSystem effectPS;
    ParticleSystem.EmissionModule emission;

    class RingFx { public Transform t; public Material mat; public float age, life, maxScale; public Color color; }
    readonly List<RingFx> rings = new List<RingFx>();

    void Awake()
    {
        ball = GetComponent<SnowballController>();
        buffs = GetComponent<SnowballBuffs>();
    }

    void Start()
    {
        if (!buffs) buffs = GetComponent<SnowballBuffs>();
        if (!buffs) { enabled = false; return; }
        buffs.PickedUp += OnPickedUp;
        buffs.Used += OnUsed;
        buffs.Absorbed += OnAbsorbed;
        CreateEffectParticles();
    }

    void OnDestroy()
    {
        if (buffs)
        {
            buffs.PickedUp -= OnPickedUp;
            buffs.Used -= OnUsed;
            buffs.Absorbed -= OnAbsorbed;
        }
        if (effectPS) Destroy(effectPS.gameObject);
        foreach (var r in rings) if (r.t) { Destroy(r.mat); Destroy(r.t.gameObject); }
    }

    float Radius => Mathf.Max(0.2f, ball.Radius);
    bool Mine => SnowballCamera.Main && SnowballCamera.Main.target == ball;

    // ---------------- Olaylar ----------------

    void OnPickedUp(BuffType t)
    {
        Color c = ColorOf(t);
        SnowFX.Burst(transform.position + Vector3.up * Radius, Radius * 1.2f, 26, c);
        SpawnRing(c, Radius * 3f, 0.35f);
    }

    void OnUsed(BuffType t)
    {
        Color c = ColorOf(t);
        Vector3 p = transform.position;
        SnowFX.Burst(p, Radius * 1.6f, 48, c);
        SpawnRing(c, Radius * 6f, 0.55f);
        SpawnRing(Color.white, Radius * 4f, 0.4f);
        PlayUseSound(t, p);
    }

    void OnAbsorbed()
    {
        Color ice = SnowballBuffs.Colors[(int)BuffType.BuzZirhi];
        SnowFX.Chunks(transform.position, Radius * 1.1f, 14);
        SpawnRing(ice, Radius * 5f, 0.45f);
        SoundBank.Play(SoundBank.Sfx.BeepHigh, transform.position, 0.6f, 1.7f);
        SoundBank.Play(SoundBank.Sfx.Break, transform.position, 0.7f, 1.6f);
    }

    static Color ColorOf(BuffType t)
    {
        if (t == BuffType.KarFirtinasi) return new Color(0.85f, 0.93f, 1f);
        return SnowballBuffs.Colors[(int)t];
    }

    /// <summary>Her buff'ın kendi sesi (mevcut ses bankasından katmanlanarak).</summary>
    static void PlayUseSound(BuffType t, Vector3 p)
    {
        switch (t)
        {
            case BuffType.Turbo:
                SoundBank.Play(SoundBank.Sfx.BuffUse, p, 1f, 1.35f);
                SoundBank.Play(SoundBank.Sfx.Throw, p, 1f, 0.6f);
                SoundBank.Play(SoundBank.Sfx.Land, p, 0.8f, 0.8f);
                break;
            case BuffType.KarFirtinasi:
                SoundBank.Play(SoundBank.Sfx.Avalanche, p, 0.35f, 1.7f);
                SoundBank.Play(SoundBank.Sfx.Pickup, p, 0.7f, 0.8f);
                break;
            case BuffType.SinirsizKar:
                SoundBank.Play(SoundBank.Sfx.Pickup, p, 0.9f, 1.25f);
                SoundBank.Play(SoundBank.Sfx.BeepHigh, p, 0.35f, 1.2f);
                break;
            case BuffType.BuzZirhi:
                SoundBank.Play(SoundBank.Sfx.Mine, p, 0.9f, 1.2f);
                SoundBank.Play(SoundBank.Sfx.Mine, p, 0.6f, 1.5f);
                break;
            case BuffType.GudumluKartopu:
                SoundBank.Play(SoundBank.Sfx.BuffUse, p, 0.9f, 0.8f);
                SoundBank.Play(SoundBank.Sfx.Throw, p, 1f, 1.2f);
                break;
            case BuffType.CigDalgasi:
                SoundBank.Play(SoundBank.Sfx.Avalanche, p, 0.6f, 1f);
                break;
            default:
                SoundBank.Play(SoundBank.Sfx.BuffUse, p, 0.8f, 1f);
                break;
        }
    }

    // ---------------- Halka ----------------

    void SpawnRing(Color color, float maxScale, float life)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "BuffHalka";
        Destroy(go.GetComponent<Collider>());
        go.transform.position = transform.position - Vector3.up * Radius * 0.85f;
        go.transform.localScale = new Vector3(0.1f, 0.01f, 0.1f);
        var mat = new Material(FxMaterials.Aura) { color = color };
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rings.Add(new RingFx { t = go.transform, mat = mat, life = life, maxScale = maxScale, color = color });
    }

    // ---------------- Süren etki parçacıkları ----------------

    void CreateEffectParticles()
    {
        var go = new GameObject("BuffParcaciklari");
        effectPS = go.AddComponent<ParticleSystem>();
        effectPS.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = effectPS.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 1.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.22f);
        main.maxParticles = 500;
        main.gravityModifier = 0f;
        var shape = effectPS.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.6f;
        var col = effectPS.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var size = effectPS.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));
        var noise = effectPS.noise;
        noise.enabled = true;
        noise.strength = 0.6f;
        noise.frequency = 0.8f;
        emission = effectPS.emission;
        emission.rateOverTime = 0f;
        go.GetComponent<ParticleSystemRenderer>().sharedMaterial = FxMaterials.Particle;
        effectPS.Play();
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        for (int i = rings.Count - 1; i >= 0; i--)
        {
            var r = rings[i];
            r.age += dt;
            float k = Mathf.Clamp01(r.age / r.life);
            if (!r.t || k >= 1f)
            {
                if (r.t) Destroy(r.t.gameObject);
                Destroy(r.mat);
                rings.RemoveAt(i);
                continue;
            }
            float s = Mathf.Lerp(0.2f, r.maxScale, 1f - (1f - k) * (1f - k));
            r.t.localScale = new Vector3(s, 0.01f, s);
            r.t.position = transform.position - Vector3.up * Radius * 0.85f;
            var c = r.color;
            c.a = 0.75f * (1f - k);
            r.mat.color = c;
        }

        if (!effectPS || !buffs) return;
        var fx = buffs.Effects;
        if (ball.Consumed) fx = BuffEffect.None;
        var main = effectPS.main;
        var shape = effectPS.shape;
        float rad = Radius;
        shape.radius = rad * 1.15f;
        main.startSizeMultiplier = Mathf.Lerp(0.8f, 1.8f, Mathf.InverseLerp(0.2f, 1.5f, rad));

        float rate = 0f;
        Vector3 pos = transform.position;
        if ((fx & BuffEffect.Turbo) != 0)
        {
            // Arkada turuncu-sarı alev izi
            rate = 120f;
            pos -= ball.Forward * rad * 0.9f;
            shape.radius = rad * 0.6f;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.3f), new Color(1f, 0.45f, 0.1f));
        }
        else if ((fx & BuffEffect.Firtina) != 0)
        {
            rate = 70f; // dönen kar
            main.startColor = new ParticleSystem.MinMaxGradient(Color.white, new Color(0.8f, 0.9f, 1f));
        }
        else if ((fx & BuffEffect.Sinirsiz) != 0)
        {
            rate = 40f;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.4f, 0.65f, 1f), Color.white);
        }
        else if ((fx & BuffEffect.Kayma) != 0)
        {
            rate = 45f;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.65f, 0.9f, 1f), Color.white);
        }
        else if ((fx & BuffEffect.Zirh) != 0)
        {
            rate = 22f; // buz pırıltısı
            main.startColor = new ParticleSystem.MinMaxGradient(SnowballBuffs.Colors[(int)BuffType.BuzZirhi], Color.white);
        }
        effectPS.transform.position = pos;
        emission.rateOverTime = rate;
    }
}
