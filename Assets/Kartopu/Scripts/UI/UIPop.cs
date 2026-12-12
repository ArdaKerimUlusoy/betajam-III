using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Butonlara "dokunsal" his: üstüne gelince hafif büyür, basınca taban gölgesine çöker.
/// Taban gölgesini kendisi oluşturur.
/// </summary>
public class UIPop : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    public Color lipColor = new Color(0f, 0f, 0f, 0.25f);
    public float lipDepth = 7f;

    RectTransform rt, lipRt;
    Image lip;
    bool hover, down;
    float scale = 1f, press;
    Vector2 basePos;
    bool baseSet;

    void Start()
    {
        rt = (RectTransform)transform;
        var img = GetComponent<Image>();
        if (img && lipColor.a > 0f)
        {
            lip = KisUI.Panel(transform.parent, name + "_Taban", lipColor, KisUI.RadiusOf(img), false);
            lip.transform.SetSiblingIndex(transform.GetSiblingIndex());
            lipRt = lip.rectTransform;
        }
    }

    public void OnPointerEnter(PointerEventData e) => hover = true;
    public void OnPointerExit(PointerEventData e) { hover = false; down = false; }
    public void OnPointerDown(PointerEventData e) => down = true;
    public void OnPointerUp(PointerEventData e) => down = false;

    void LateUpdate()
    {
        if (!rt) return;
        var sel = GetComponent<Selectable>();
        bool interactable = !sel || sel.IsInteractable();
        if (!baseSet || (!down && press < 0.01f)) { basePos = rt.anchoredPosition + new Vector2(0f, press * lipDepth * 0.7f); baseSet = true; }
        float targetScale = interactable && hover && !down ? 1.035f : 1f;
        scale = Mathf.Lerp(scale, targetScale, Time.unscaledDeltaTime * 14f);
        press = Mathf.Lerp(press, interactable && down ? 1f : 0f, Time.unscaledDeltaTime * 20f);
        rt.localScale = Vector3.one * scale;
        rt.anchoredPosition = basePos - new Vector2(0f, press * lipDepth * 0.7f);
        if (lipRt)
        {
            lip.enabled = rt.gameObject.activeInHierarchy;
            lipRt.anchorMin = rt.anchorMin;
            lipRt.anchorMax = rt.anchorMax;
            lipRt.pivot = rt.pivot;
            lipRt.sizeDelta = rt.sizeDelta;
            lipRt.localScale = rt.localScale;
            lipRt.localRotation = rt.localRotation;
            lipRt.anchoredPosition = basePos - new Vector2(0f, lipDepth);
        }
    }

    void OnDisable()
    {
        hover = down = false;
        if (lip) lip.enabled = false;
    }

    void OnEnable()
    {
        if (lip) lip.enabled = true;
    }

    void OnDestroy()
    {
        if (lip) Destroy(lip.gameObject);
    }
}
