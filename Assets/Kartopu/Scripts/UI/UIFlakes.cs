using UnityEngine;
using UnityEngine.UI;

/// <summary>Menü ve lobide ekranın önünde süzülen kar taneleri (UI noktaları, çok ucuz).</summary>
public class UIFlakes : MonoBehaviour
{
    public int count = 40;

    RectTransform rt;
    RectTransform[] flakes;
    float[] speed, sway, phase, size, spin;
    static Sprite flakeSprite;
    static bool flakeTried;

    void Start()
    {
        rt = (RectTransform)transform;
        flakes = new RectTransform[count];
        speed = new float[count];
        sway = new float[count];
        phase = new float[count];
        size = new float[count];
        spin = new float[count];
        if (!flakeTried)
        {
            flakeTried = true;
            var tex = Resources.Load<Texture2D>("UI/El/KarTanesi");
            if (tex) flakeSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }
        for (int i = 0; i < count; i++)
        {
            float s = Random.value;
            float sz = Mathf.Lerp(4f, 26f, s * s);           // çoğu küçük, birkaçı iri
            Image img;
            if (flakeSprite && sz > 13f)
            {
                // İri taneler: el çizimi kar tanesi, kendi etrafında döner
                var node = KisUI.Node(transform, "Tane" + i);
                img = node.gameObject.AddComponent<Image>();
                img.sprite = flakeSprite;
                img.raycastTarget = false;
                img.color = new Color(1f, 1f, 1f, Random.Range(0.8f, 1f));
                sz *= 1.6f;
            }
            else
                img = KisUI.Disc(transform, "Tane" + i, new Color(1f, 1f, 1f, Random.Range(0.55f, 0.95f)));
            flakes[i] = img.rectTransform;
            size[i] = sz;
            spin[i] = Random.Range(-40f, 40f);
            flakes[i].anchorMin = flakes[i].anchorMax = new Vector2(0f, 1f);
            flakes[i].sizeDelta = new Vector2(size[i], size[i]);
            speed[i] = Random.Range(40f, 80f) * Mathf.Clamp(size[i] / 10f, 0.5f, 2.2f);
            sway[i] = Random.Range(10f, 34f);
            phase[i] = Random.Range(0f, 100f);
            flakes[i].anchoredPosition = new Vector2(Random.Range(0f, 1920f), -Random.Range(0f, 1080f));
        }
    }

    void Update()
    {
        if (flakes == null) return;
        var r = rt.rect;
        float w = Mathf.Max(100f, r.width), h = Mathf.Max(100f, r.height);
        float dt = Time.unscaledDeltaTime;
        float t = Time.unscaledTime;
        for (int i = 0; i < flakes.Length; i++)
        {
            var p = flakes[i].anchoredPosition;
            p.y -= speed[i] * dt;
            p.x += (Mathf.Sin(t * 0.8f + phase[i]) * sway[i] + 18f) * dt;   // hafif rüzgâr sağa
            if (spin[i] != 0f) flakes[i].localEulerAngles = new Vector3(0f, 0f, t * spin[i] + phase[i] * 30f);
            if (p.y < -h - 20f) { p.y = 20f; p.x = Random.Range(0f, w); }
            if (p.x > w + 20f) p.x = -20f;
            if (p.x < -20f) p.x = w + 20f;
            flakes[i].anchoredPosition = p;
        }
    }
}
