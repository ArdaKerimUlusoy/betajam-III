using UnityEngine;

/// <summary>
/// Efekt malzemeleri. Kurulum menüsü bunları Assets/Kartopu/Resources/KartopuFX altına kaydeder
/// (build'de shader'lar kaybolmasın diye). Yoksa çalışma anında kodla oluşturulur.
/// </summary>
public static class FxMaterials
{
    static Material particle, trail, aura, groove;
    static Texture2D softDot;

    /// <summary>Kar parçacıkları (yumuşak beyaz nokta, saydam).</summary>
    public static Material Particle => particle ? particle : particle = LoadOrCreate("KartopuFX/Parcacik", true, new Color(1f, 1f, 1f, 0.9f));
    /// <summary>Topun arkasındaki kar izi.</summary>
    public static Material Trail => trail ? trail : trail = LoadOrCreate("KartopuFX/Iz", true, new Color(0.85f, 0.9f, 1f, 0.55f));
    /// <summary>Buff aurası (renk çalışma anında verilir).</summary>
    public static Material Aura => aura ? aura : aura = LoadOrCreate("KartopuFX/Aura", false, new Color(1f, 1f, 1f, 0.3f));

    /// <summary>Karda oluk: opak, ışık alan, vertex renkli (gölgeli taban + beyaz setler).</summary>
    public static Material Groove
    {
        get
        {
            if (groove) return groove;
            groove = Resources.Load<Material>("KartopuFX/Oluk");
            if (!groove) groove = CreateGroove();
            return groove;
        }
    }

    public static Material CreateGroove()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Simple Lit")
                        ?? Shader.Find("Universal Render Pipeline/Particles/Lit")
                        ?? Shader.Find("Particles/Standard Surface")
                        ?? Shader.Find("Universal Render Pipeline/Lit");
        var m = new Material(shader) { color = Color.white };
        if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 0f); // opak
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.35f);
        return m;
    }

    static Material LoadOrCreate(string resource, bool particleShader, Color color)
    {
        var m = Resources.Load<Material>(resource);
        if (m) return m;
        return Create(particleShader, color);
    }

    /// <summary>Editör kurulumu da bunu kullanır.</summary>
    public static Material Create(bool particleShader, Color color)
    {
        Shader shader = particleShader
            ? Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit")
            : Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
        if (!shader) shader = Shader.Find("Sprites/Default");
        var m = new Material(shader) { color = color };
        MakeTransparent(m);
        if (particleShader)
        {
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", SoftDot);
            else m.mainTexture = SoftDot;
        }
        return m;
    }

    public static void MakeTransparent(Material m)
    {
        if (m.HasProperty("_Surface"))
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        }
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
    }

    /// <summary>Yumuşak kenarlı yuvarlak doku (parçacık ve iz için).</summary>
    public static Texture2D SoftDot
    {
        get
        {
            if (softDot) return softDot;
            const int n = 64;
            softDot = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "YumusakNokta", wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    softDot.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
            softDot.Apply();
            return softDot;
        }
    }
}
