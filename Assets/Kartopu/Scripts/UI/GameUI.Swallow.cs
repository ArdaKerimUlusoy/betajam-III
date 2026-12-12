using UnityEngine;
using UnityEngine.UI;

/// <summary>Yutulunca: ortada titreyen "SALLA!" + kurtulma çubuğu; yutunca kısa bir "HAM!" ve kenar parlaması.</summary>
public partial class GameUI
{
    RectTransform swallowRoot;
    Text swallowTitle, swallowSub;
    Image swallowFill;
    float swallowShownAt = -10f;

    void BuildSwallowUi()
    {
        swallowRoot = KisUI.Node(hudRoot, "Yutuldun");
        KisUI.Place(swallowRoot, KisUI.Center, 0f, 40f, 900f, 300f);
        swallowTitle = KisUI.Label(swallowRoot, "Baslik", "SALLA!", 150, KisUI.Gold, TextAnchor.MiddleCenter);
        KisUI.Place(swallowTitle.rectTransform, KisUI.Center, 0f, 50f, 900f, 170f);
        var o = swallowTitle.gameObject.AddComponent<Outline>();
        o.effectColor = KisUI.Navy;
        o.effectDistance = new Vector2(6f, -6f);
        KisUI.Drop(swallowTitle, KisUI.A(KisUI.Navy, 0.45f), 0f, -10f);
        swallowSub = KisUI.Label(swallowRoot, "Alt", "Yutuldun! Telefonu salla ya da KAR AT'a art arda bas", 34, Color.white, TextAnchor.MiddleCenter);
        KisUI.Place(swallowSub.rectTransform, KisUI.Center, 0f, -50f, 1100f, 50f);
        var o2 = swallowSub.gameObject.AddComponent<Outline>();
        o2.effectColor = KisUI.Navy;
        o2.effectDistance = new Vector2(3f, -3f);

        var bar = KisUI.Panel(swallowRoot, "Cubuk", KisUI.A(KisUI.Navy, 0.75f), 14f, false);
        KisUI.Place(bar.rectTransform, KisUI.Center, 0f, -110f, 560f, 30f);
        swallowFill = KisUI.Panel(bar.rectTransform, "Dolgu", KisUI.Gold, 12f, false);
        var f = swallowFill.rectTransform;
        f.anchorMin = new Vector2(0f, 0f);
        f.anchorMax = new Vector2(0f, 1f);
        f.pivot = new Vector2(0f, 0.5f);
        f.offsetMin = new Vector2(4f, 4f);
        f.offsetMax = new Vector2(4f, -4f);
        swallowRoot.gameObject.SetActive(false);
    }

    void UpdateSwallowUi(SnowballController ball)
    {
        if (!swallowRoot) return;
        SnowballSwallow sw = null;
        if (ball) ball.TryGetComponent(out sw);
        bool on = sw && sw.IsCaptive && !ball.Consumed;
        if (on != swallowRoot.gameObject.activeSelf)
        {
            swallowRoot.gameObject.SetActive(on);
            if (on) { swallowShownAt = Time.time; FlashEdge(KisUI.Gold, 0.7f); }
        }
        if (!on) return;

        float t = Time.time - swallowShownAt;
        float pop = t < 0.25f ? Mathf.Lerp(1.6f, 1f, t / 0.25f) : 1f + Mathf.Sin(Time.time * 18f) * 0.04f;
        swallowTitle.rectTransform.localScale = Vector3.one * pop;
        swallowTitle.rectTransform.anchoredPosition = new Vector2(Mathf.Sin(Time.time * 47f) * 9f, 50f + Mathf.Cos(Time.time * 39f) * 5f);
        // Süre azaldıkça yazı kırmızıya döner
        swallowTitle.color = Color.Lerp(KisUI.Gold, KisUI.Berry, sw.Hold01);
        float w = 552f * Mathf.Clamp01(sw.Struggle01);
        swallowFill.rectTransform.sizeDelta = new Vector2(w, swallowFill.rectTransform.sizeDelta.y);
        swallowFill.enabled = w > 1f;
    }
}
