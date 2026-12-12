using UnityEngine;
using UnityEngine.UI;

/// <summary>Menü ve lobide ekranın önünde süzülen kar taneleri (UI noktaları, çok ucuz).</summary>
public class UIFlakes : MonoBehaviour
{
    public int count = 40;

    RectTransform rt;
    RectTransform[] flakes;
    float[] speed, sway, phase, size;

    void Start()
    {
        rt = (RectTransform)transform;
        flakes = new RectTransform[count];
        speed = new float[count];
        sway = new float[count];
        phase = new float[count];
        size = new float[count];
        for (int i = 0; i < count; i++)
        {
            var img = KisUI.Disc(transform, "Tane" + i, new Color(1f, 1f, 1f, Random.Range(0.45f, 0.95f)));
            flakes[i] = img.rectTransform;
            size[i] = Random.Range(6f, 15f);
            flakes[i].anchorMin = flakes[i].anchorMax = new Vector2(0f, 1f);
            flakes[i].sizeDelta = new Vector2(size[i], size[i]);
            speed[i] = Random.Range(28f, 70f) * (size[i] / 10f);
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
            p.x += Mathf.Sin(t * 0.8f + phase[i]) * sway[i] * dt;
            if (p.y < -h - 20f) { p.y = 20f; p.x = Random.Range(0f, w); }
            if (p.x > w + 20f) p.x = -20f;
            if (p.x < -20f) p.x = w + 20f;
            flakes[i].anchoredPosition = p;
        }
    }
}
