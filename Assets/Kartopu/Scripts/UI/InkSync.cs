using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// El çizimi arayüz katmanı (kalem çizgisi / parlaklık): sahibinin görünürlüğünü ve saydamlığını izler.
/// Böylece paneller solunca ya da gizlenince çizgileri de onlarla birlikte gider.
/// </summary>
public class InkSync : MonoBehaviour
{
    public Graphic source;
    float baseAlpha = 1f;
    Graphic self;

    void Awake()
    {
        self = GetComponent<Graphic>();
        if (self) baseAlpha = self.color.a;
    }

    void LateUpdate()
    {
        if (!source || !self) return;
        if (self.enabled != source.enabled) self.enabled = source.enabled;
        var c = self.color;
        float a = baseAlpha * source.color.a;
        if (!Mathf.Approximately(c.a, a))
        {
            c.a = a;
            self.color = c;
        }
    }
}
