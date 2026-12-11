using UnityEngine;

/// <summary>Basit kar patlaması: büyüyüp sönen bir küre. Çarpma ve isabet anlarında.</summary>
public class SnowPuff : MonoBehaviour
{
    static Material sharedMat;

    float age, life = 0.3f, endSize;
    Material mat;
    Color color;

    public static void Spawn(Vector3 position, float size) => Spawn(position, size, Color.white);

    public static void Spawn(Vector3 position, float size, Color color)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "KarPatlamasi";
        Destroy(go.GetComponent<Collider>());
        go.transform.position = position;
        go.transform.localScale = Vector3.one * size * 0.3f;

        var r = go.GetComponent<Renderer>();
        if (!sharedMat) sharedMat = CreateMaterial();
        if (sharedMat) r.sharedMaterial = sharedMat;
        var puff = go.AddComponent<SnowPuff>();
        puff.endSize = size;
        puff.color = color;
        puff.mat = r.material; // kendi kopyası (saydamlık için)
    }

    static Material CreateMaterial()
    {
        var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
        if (!shader) return null;
        var m = new Material(shader);
        // URP Unlit: saydam yüzey
        if (m.HasProperty("_Surface"))
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
        return m;
    }

    void Update()
    {
        age += Time.deltaTime;
        float t = Mathf.Clamp01(age / life);
        transform.localScale = Vector3.one * Mathf.Lerp(endSize * 0.3f, endSize, 1f - (1f - t) * (1f - t));
        if (mat)
        {
            var c = color;
            c.a = 1f - t;
            mat.color = c;
        }
        if (t >= 1f)
        {
            if (mat) Destroy(mat);
            Destroy(gameObject);
        }
    }
}
