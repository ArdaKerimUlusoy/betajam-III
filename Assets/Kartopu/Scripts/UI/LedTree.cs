using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Ana menüdeki RGB LED'li yılbaşı ağacı (el çizimi ağaç + kodla yanıp sönen ampuller).
/// Işık programları birkaç saniyede bir değişir: gökkuşağı kayması, R-G-B yanıp sönme,
/// rastgele pırıltı, renk dalgası. Görseller: Resources/UI/El/LedAgac, Ampul, Isik.
/// </summary>
public class LedTree : MonoBehaviour
{
    [Tooltip("Her ışık programının süresi (sn).")]
    public float modeDuration = 7f;

    // Ampul konumları: ağaç görselinde (0,0) sol üst, (1,1) sağ alt.
    static readonly float[] Bulbs =
    {
        0.3786f, 0.7083f, 0.4343f, 0.7277f, 0.4939f, 0.7407f, 0.5563f, 0.7433f,
        0.6181f, 0.7367f, 0.2160f, 0.8440f, 0.2796f, 0.8486f, 0.3434f, 0.8519f,
        0.4072f, 0.8534f, 0.4712f, 0.8525f, 0.5349f, 0.8489f, 0.5982f, 0.8428f,
        0.6609f, 0.8344f, 0.7231f, 0.8243f, 0.7849f, 0.8131f, 0.4287f, 0.5653f,
        0.5078f, 0.5656f, 0.5779f, 0.5398f, 0.2860f, 0.6347f, 0.3448f, 0.6482f,
        0.4045f, 0.6599f, 0.4653f, 0.6684f, 0.5270f, 0.6730f, 0.5891f, 0.6734f,
        0.6510f, 0.6703f, 0.7126f, 0.6649f, 0.4476f, 0.3637f, 0.4899f, 0.3895f,
        0.5448f, 0.3911f, 0.3640f, 0.4870f, 0.4345f, 0.4936f, 0.5054f, 0.4912f,
        0.5740f, 0.4784f, 0.6391f, 0.4588f, 0.4564f, 0.2689f, 0.5102f, 0.2671f,
        0.5511f, 0.2413f
    };
    static readonly Vector2 Star = new Vector2(0.5000f, 0.0854f);

    Image[] bulb, glow;
    float[] phase, hueSeed;
    Image starGlow;
    int mode = -1;
    float modeStart;

    public static LedTree Create(RectTransform parent, float height)
    {
        var tex = Resources.Load<Texture2D>("UI/El/LedAgac");
        if (!tex) return null;
        var rt = KisUI.Node(parent, "LedAgac");
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0f), 100f);
        img.raycastTarget = false;
        rt.sizeDelta = new Vector2(height * tex.width / tex.height, height);
        var led = rt.gameObject.AddComponent<LedTree>();
        led.Build(height);
        return led;
    }

    void Build(float height)
    {
        var bulbTex = Resources.Load<Texture2D>("UI/El/Ampul");
        var glowTex = Resources.Load<Texture2D>("UI/El/Isik");
        Sprite bulbSprite = bulbTex ? Sprite.Create(bulbTex, new Rect(0, 0, bulbTex.width, bulbTex.height), new Vector2(0.5f, 0.5f), 100f) : null;
        Sprite glowSprite = glowTex ? Sprite.Create(glowTex, new Rect(0, 0, glowTex.width, glowTex.height), new Vector2(0.5f, 0.5f), 100f) : null;
        var rt = (RectTransform)transform;
        int n = Bulbs.Length / 2;
        bulb = new Image[n];
        glow = new Image[n];
        phase = new float[n];
        hueSeed = new float[n];
        float bs = height * 0.034f;

        starGlow = Light(rt, "YildizIsik", Star, glowSprite, height * 0.22f);
        for (int i = 0; i < n; i++)
        {
            var p = new Vector2(Bulbs[i * 2], Bulbs[i * 2 + 1]);
            glow[i] = Light(rt, "Isik" + i, p, glowSprite, bs * 3.2f);
            bulb[i] = Light(rt, "Ampul" + i, p, bulbSprite, bs);
            phase[i] = Random.value * 10f;
        }
    }

    static Image Light(RectTransform parent, string name, Vector2 uv, Sprite sprite, float size)
    {
        var r = KisUI.Node(parent, name);
        r.anchorMin = r.anchorMax = new Vector2(uv.x, 1f - uv.y);
        r.pivot = new Vector2(0.5f, 0.5f);
        r.anchoredPosition = Vector2.zero;
        r.sizeDelta = new Vector2(size, size);
        var img = r.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.raycastTarget = false;
        if (!sprite) img.enabled = false;
        return img;
    }

    void Update()
    {
        if (bulb == null) return;
        float t = Time.unscaledTime;
        int m = (int)(t / Mathf.Max(1f, modeDuration)) % 4;
        if (m != mode)
        {
            mode = m;
            modeStart = t;
            for (int i = 0; i < hueSeed.Length; i++) hueSeed[i] = Random.value;
        }
        float mt = t - modeStart;
        int n = bulb.Length;
        for (int i = 0; i < n; i++)
        {
            float hue, bright;
            switch (mode)
            {
                case 0: // gökkuşağı kayması
                    hue = Mathf.Repeat(i / (float)n * 1.5f - t * 0.35f, 1f);
                    bright = 1f;
                    break;
                case 1: // R-G-B sırayla
                    int step = Mathf.FloorToInt(mt * 2.5f);
                    hue = ((i + step) % 3) / 3f;
                    bright = ((i + step) % 2 == 0) ? 1f : 0.55f;
                    break;
                case 2: // rastgele pırıltı
                    hue = hueSeed[i];
                    bright = 0.25f + 0.75f * Mathf.Max(0f, Mathf.Sin(t * 3.2f + phase[i]));
                    break;
                default: // tek renk, aşağıdan yukarı akan dalga
                    hue = Mathf.Repeat(t * 0.08f, 1f);
                    bright = 0.3f + 0.7f * (0.5f + 0.5f * Mathf.Sin(i * 0.45f - t * 6f));
                    break;
            }
            var full = Color.HSVToRGB(hue, 0.85f, 1f);
            var c = Color.Lerp(full * 0.35f, full, bright);
            c.a = 1f;
            bulb[i].color = c;
            full.a = 0.85f * bright;
            glow[i].color = full;
        }
        var gold = new Color(1f, 0.82f, 0.35f, 0.45f + 0.35f * (0.5f + 0.5f * Mathf.Sin(t * 2.2f)));
        starGlow.color = gold;
    }
}
