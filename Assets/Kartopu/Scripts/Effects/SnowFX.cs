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

    static ParticleSystem chunks;

    /// <summary>Topun yüzeyinden kopan kar parçaları (alçak poligon, ışık alan, yerde seken topaklar).</summary>
    static ParticleSystem ChunkPS
    {
        get
        {
            if (chunks) return chunks;
            var go = new GameObject("KarParcalari");
            Object.DontDestroyOnLoad(go);
            chunks = go.AddComponent<ParticleSystem>();
            chunks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = chunks.main;
            main.playOnAwake = false;
            main.loop = false;
            main.maxParticles = 600;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 2f;
            main.startRotation3D = true;
            main.startSize3D = true;

            var emission = chunks.emission;
            emission.enabled = false;

            var rot = chunks.rotationOverLifetime;
            rot.enabled = true;
            rot.separateAxes = true;
            rot.x = new ParticleSystem.MinMaxCurve(-6f, 6f);
            rot.y = new ParticleSystem.MinMaxCurve(-6f, 6f);
            rot.z = new ParticleSystem.MinMaxCurve(-6f, 6f);

            var size = chunks.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 1f), new Keyframe(0.75f, 0.9f), new Keyframe(1f, 0f)));

            var col = chunks.collision;   // karda sekip dursunlar
            col.enabled = true;
            col.type = ParticleSystemCollisionType.World;
            col.mode = ParticleSystemCollisionMode.Collision3D;
            col.quality = ParticleSystemCollisionQuality.Medium;
            col.dampen = 0.55f;
            col.bounce = 0.25f;
            col.radiusScale = 0.5f;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            r.mesh = tmp.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(tmp);
            r.sharedMaterial = FxMaterials.Groove;   // opak, ışık alan, beyaz kar
            r.alignment = ParticleSystemRenderSpace.Local;
            return chunks;
        }
    }

    /// <summary>
    /// Topun çevresinden kar topakları kopar. center: top merkezi, radius: yarıçap,
    /// toward: varsa çarpmanın olduğu yön (parçalar daha çok o taraftan saçılır).
    /// </summary>
    public static void Chunks(Vector3 center, float radius, int count, Vector3? toward = null)
    {
        var ps = ChunkPS;
        var ep = new ParticleSystem.EmitParams();
        Vector3 bias = toward.HasValue ? toward.Value.normalized : Vector3.zero;
        float power = Mathf.Lerp(0.8f, 1.5f, Mathf.InverseLerp(0.2f, 1.5f, radius));
        for (int i = 0; i < count; i++)
        {
            Vector3 dir = (Random.onUnitSphere + bias * 0.9f).normalized;
            if (dir.y < -0.2f) dir.y = -dir.y * 0.5f;
            ep.position = center + dir * radius * 0.92f;
            ep.velocity = (dir * Random.Range(2.5f, 6.5f) + Vector3.up * Random.Range(1.5f, 4f)) * power;
            float s = radius * Random.Range(0.14f, 0.32f);
            ep.startSize3D = new Vector3(s * Random.Range(0.8f, 1.3f), s * Random.Range(0.6f, 1f), s * Random.Range(0.8f, 1.3f));
            ep.rotation3D = new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), Random.Range(0f, 360f));
            float shade = Random.Range(0.9f, 1f);
            ep.startColor = new Color(shade, shade + 0.02f, 1f);
            ep.startLifetime = Random.Range(0.9f, 1.6f);
            ps.Emit(ep, 1);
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
