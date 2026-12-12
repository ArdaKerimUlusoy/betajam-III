using UnityEngine;
using UnityEngine.UI;

/// <summary>Bir RectTransform'u diğerinin konumuna kilitler (butonların altındaki gölge için).</summary>
public class FollowRect : MonoBehaviour
{
    public RectTransform target;
    public Vector2 offset = new Vector2(0f, -6f);
    RectTransform rt;

    void Awake() => rt = (RectTransform)transform;

    void LateUpdate()
    {
        if (!target) { Destroy(gameObject); return; }
        bool on = target.gameObject.activeInHierarchy;
        var g = GetComponent<Graphic>();
        if (g) g.enabled = on;
        rt.anchorMin = target.anchorMin;
        rt.anchorMax = target.anchorMax;
        rt.pivot = target.pivot;
        rt.sizeDelta = target.sizeDelta;
        rt.anchoredPosition = target.anchoredPosition + offset;
        rt.localScale = target.localScale;
        rt.localRotation = target.localRotation;
    }
}
