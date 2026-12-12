using UnityEngine;

/// <summary>
/// Tek ortak parçacık sistemiyle anlık kar fışkırmaları (çarpma, kar yığını, isabet, yıkım).
/// </summary>
public static class SnowFX
{
    static ParticleSystem burst;

    static ParticleSystem PS
    {
        get
        {
            if (burst) return burst;
            var go = new GameObject("KarFiskirmasi");
            Object.DontDestroyOnLoad(go);
            burst = go.AddComponent<ParticleSystem>();
            burst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = burst.main;
            main.playOnAwake = false;
            main.loop = false;
            main.maxParticles = 2000;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.1f);
            main.gravityModifier = 1.2f;

            var emission = burst.emission;
            emission.enabled = false;

            var col = burst.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            var size = burst.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.3f));

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = FxMaterials.Particle;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            return burst;
        }
    }

    /// <summary>Bir noktadan her yöne kar fışkırt.</summary>
    public static void Burst(Vector3 position, float radius, int count, Color? color = null)
    {
        var ps = PS;
        var ep = new ParticleSystem.EmitParams();
        Color c = color ?? new Color(0.97f, 0.98f, 1f);
        for (int i = 0; i < count; i++)
        {
            Vector3 dir = Random.onUnitSphere;
            dir.y = Mathf.Abs(dir.y) + 0.3f;
            ep.position = position + Random.insideUnitSphere * radius * 0.6f;
            ep.velocity = dir.normalized * Random.Range(2f, 6f) * Mathf.Lerp(0.8f, 1.6f, radius);
            ep.startSize = Random.Range(0.12f, 0.35f) * Mathf.Clamp(radius, 0.5f, 1.8f);
            ep.startColor = c;
            ep.startLifetime = Random.Range(0.5f, 1.1f);
            ps.Emit(ep, 1);
        }
    }
}
