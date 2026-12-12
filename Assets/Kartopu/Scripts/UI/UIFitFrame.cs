using UnityEngine;

/// <summary>
/// 1920x1080'lik sabit bir tasarım çerçevesi: ebeveynin ortasında durur ve ekrana orantılı sığacak kadar
/// ölçeklenir. İçindeki düğmeler her çözünürlükte / en-boy oranında birbirine göre aynı yerde kalır
/// (16:10 ekranda üstte-altta, 21:9'da yanlarda biraz boşluk kalır; arka plan o boşluğu zaten kaplar).
/// </summary>
[ExecuteAlways]
public class UIFitFrame : MonoBehaviour
{
    public Vector2 designSize = new Vector2(1920f, 1080f);
    RectTransform rt, parent;

    public static RectTransform Create(RectTransform parent, string name = "Cerceve")
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        var r = (RectTransform)go.transform;
        r.SetParent(parent, false);
        go.AddComponent<UIFitFrame>().Fit();
        return r;
    }

    void OnEnable() => Fit();
    void LateUpdate() => Fit();

    void Fit()
    {
        if (!rt) rt = (RectTransform)transform;
        if (!parent) parent = transform.parent as RectTransform;
        if (!parent) return;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = designSize;
        Vector2 p = parent.rect.size;
        if (p.x <= 0f || p.y <= 0f) return;
        float s = Mathf.Min(p.x / designSize.x, p.y / designSize.y);
        if (!Mathf.Approximately(rt.localScale.x, s)) rt.localScale = new Vector3(s, s, 1f);
    }
}
