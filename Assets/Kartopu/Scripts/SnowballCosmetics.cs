using System;
using UnityEngine;

/// <summary>
/// Oyuncuları ayırt eden aksesuar (taç vb.). Resources/Aksesuarlar içindeki prefab'lar isim sırasıyla
/// oyuncu sırasına dağıtılır: P1 → 1. aksesuar, P2 → 2. ... (az aksesuar varsa başa döner).
/// Aksesuar topla birlikte büyür ama yuvarlanmaz: hep topun tepesinde, gidiş yönüne bakar.
/// Yeni aksesuar eklemek: FBX'i Assets/Kartopu/Modeller/Aksesuarlar'a koy → menü: Kartopu > Aksesuarları Hazırla.
/// </summary>
[RequireComponent(typeof(SnowballController))]
public class SnowballCosmetics : MonoBehaviour
{
    static GameObject[] catalog;

    SnowballController ball;
    GameObject accessory;
    SnowballFace face;
    int shownSlot = -2;

    public static GameObject[] Catalog
    {
        get
        {
            if (catalog != null) return catalog;
            catalog = Resources.LoadAll<GameObject>("Aksesuarlar");
            Array.Sort(catalog, (a, b) => string.CompareOrdinal(a.name, b.name));
            return catalog;
        }
    }

    void Awake() => ball = GetComponent<SnowballController>();

    void Start()
    {
        // Çevrimdışı sahnede ağ yok: ilk aksesuarı tak.
        if (!GetComponent<SnowballNetwork>()) SetSlot(0);
    }

    public void SetSlot(int slot)
    {
        if (slot == shownSlot) return;
        shownSlot = slot;
        if (accessory) Destroy(accessory);
        accessory = null;
        var list = Catalog;
        if (slot < 0 || list.Length == 0) return;
        accessory = Instantiate(list[slot % list.Length], transform);
        accessory.name = "Aksesuar";
        accessory.transform.localPosition = Vector3.zero;
        accessory.transform.localRotation = Quaternion.identity;
        foreach (var c in accessory.GetComponentsInChildren<Collider>()) Destroy(c);
    }

    void LateUpdate()
    {
        if (!face) face = GetComponent<SnowballFace>();
        // Yüz varsa aksesuar yüzle aynı yöne bakar (taç/şapka yüze göre dursun)
        if (accessory) accessory.transform.rotation = Quaternion.Euler(0f, face ? face.Yaw : ball.Heading, 0f);
    }
}
