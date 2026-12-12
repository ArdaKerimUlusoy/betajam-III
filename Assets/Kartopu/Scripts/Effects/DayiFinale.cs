using System;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Son sinematik: köy yıkıldıktan sonra köyün ötesinde dev Kardan Dayı tahtında oturur,
/// ayağını kaldırır ve kameraya (bize) basar. Ardından liderlik tablosu gelir.
/// - Model: Resources/Final/KardanDayi (Taht, TahtSus, Govde, Bacak; Bacak'ın pivotu dizde).
/// - Doku: Resources/Final/DayiDoku varsa Dayı'ya giydirilir, yoksa kar beyazı.
/// - Her makinede yerel oynar (ağ trafiği yok). Boşluk / Enter / tık ile atlanır.
/// </summary>
public class DayiFinale : MonoBehaviour
{
    public static DayiFinale Instance { get; private set; }
    public static bool Playing => Instance != null;

    [Tooltip("Dayı + tahtın toplam yüksekliği (m).")]
    public float height = 34f;
    [Tooltip("Köyün son evinden bu kadar ötede oturur (m).")]
    public float distanceBeyondVillage = 30f;

    const float Duration = 8.2f;

    Transform model, leg;
    Vector3 basePos, face, up = Vector3.up, knee, legAxis;
    Quaternion legRestRot;
    float legLength, H, t;
    Camera cam, mainCam;
    bool mainWasEnabled, impacted;
    float shake;
    Image flash, barTop, barBottom;
    Text caption, skipHint;
    RectTransform captionRt;
    Action onDone;

    // ---------------- Dışarıdan ----------------

    public static void Play(Action done = null)
    {
        if (Instance) return;
        var go = new GameObject("KardanDayiFinali");
        var f = go.AddComponent<DayiFinale>();
        f.onDone = done;
        if (!f.Setup()) { Destroy(go); done?.Invoke(); }
    }

    public static void Stop()
    {
        if (Instance) Instance.Finish();
    }

    // ---------------- Kurulum ----------------

    bool Setup()
    {
        Instance = this;
        var prefab = Resources.Load<GameObject>("Final/KardanDayi");
        if (!prefab) { Debug.LogWarning("[Final] Resources/Final/KardanDayi bulunamadı, sinematik atlandı."); Instance = null; return false; }

        model = Instantiate(prefab).transform;
        model.name = "KardanDayi";
        model.SetParent(transform, false);
        ApplyMaterials();

        leg = FindDeep(model, "Bacak");
        var body = FindDeep(model, "Govde");
        if (!leg || !body) { Debug.LogWarning("[Final] Modelde Govde/Bacak yok."); Instance = null; return false; }

        // Ölçek: toplam yükseklik = height
        var b = GetBounds(model);
        float s = height / Mathf.Max(0.01f, b.size.y);
        model.localScale *= s;

        // Yer ve yön: köyün ötesinde, yüzü köye (oyunculara) dönük
        Vector3 fwd = RaceForward();
        Vector3 village = VillageFar(fwd, out Vector3 villageCenter);
        basePos = village + fwd * distanceBeyondVillage;
        basePos.y = GroundY(basePos, villageCenter.y);
        face = -fwd;

        // Modelin baktığı yön: gövdeden bacağa (bacak önde)
        Vector3 f0 = Center(leg) - Center(body);
        f0.y = 0f;
        if (f0.sqrMagnitude < 0.0001f) f0 = Vector3.forward;
        float ang = Vector3.SignedAngle(f0.normalized, face, Vector3.up);
        model.rotation = Quaternion.AngleAxis(ang, Vector3.up) * model.rotation;

        // Tabanın ortası basePos'a otursun
        b = GetBounds(model);
        model.position += basePos - new Vector3(b.center.x, b.min.y, b.center.z);
        b = GetBounds(model);
        H = b.size.y;

        knee = leg.position;
        legRestRot = leg.rotation;
        legLength = Mathf.Max(1f, knee.y - GetBounds(leg).min.y);
        legAxis = Vector3.Cross(-up, face).normalized; // bu eksende +açı ayağı öne/yukarı kaldırır
        // Dayı artık modelin kendi 2B çizimi (Noel Dayı dokusu). Eski 3B el yapımı karakter kapalı:
        // Decorate(body);

        // Sis uzaktaki Dayı'nın renklerini soluklaştırıyordu: sinematik boyunca kapat
        fogWas = RenderSettings.fog;
        RenderSettings.fog = false;

        BuildCamera();
        BuildOverlay();
        SoundBank.Play(SoundBank.Sfx.Avalanche, null, 0.7f, 0.55f);
        return true;
    }

    void ApplyMaterials()
    {
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        if (!lit) lit = Shader.Find("Standard");
        Material Make(Color c, float smooth, Texture tex = null)
        {
            var m = new Material(lit);
            m.color = c;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f); // ince düzlemler iki yüzden de görünsün
            m.doubleSidedGI = true;
            if (tex)
            {
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
                m.mainTexture = tex;
            }
            return m;
        }
        // Noel Dayı 2B çizim: ışıktan etkilenmeyen (unlit) malzeme, kağıttan kesilmiş gibi düz görünür.
        var dayiMat = Resources.Load<Material>("Final/DayiMat");
        var doku = Resources.Load<Texture2D>("Final/DayiDoku");
        // Renkler Blender'da boyanan dokuda (DayiDoku = "Plane Base Color"); modelin UV'leri birebir ona göre.
        // Malzemeyi her seferinde sıfırdan kuruyoruz: ışıksız (Unlit) gölgelendirici + doku, iki yüz açık.
        Shader unlit = dayiMat && dayiMat.shader && dayiMat.shader.isSupported ? dayiMat.shader : null;
        if (!unlit) unlit = Shader.Find("Universal Render Pipeline/Unlit");
        if (!unlit || !unlit.isSupported) unlit = Shader.Find("Unlit/Texture");
        Material snow;
        if (doku && unlit)
        {
            snow = new Material(unlit) { name = "DayiDoku_Unlit" };
            doku.wrapMode = TextureWrapMode.Clamp;
            if (snow.HasProperty("_BaseMap")) { snow.SetTexture("_BaseMap", doku); snow.SetTextureScale("_BaseMap", Vector2.one); snow.SetTextureOffset("_BaseMap", Vector2.zero); }
            if (snow.HasProperty("_MainTex")) snow.SetTexture("_MainTex", doku);
            snow.mainTexture = doku;
            // Gece pozlaması + bloom ışıksız renkleri beyaza kaçırmasın diye biraz kısık
            var tint = new Color(0.82f, 0.82f, 0.82f, 1f);
            if (snow.HasProperty("_BaseColor")) snow.SetColor("_BaseColor", tint);
            if (snow.HasProperty("_Color")) snow.SetColor("_Color", tint);
            if (snow.HasProperty("_Cull")) snow.SetFloat("_Cull", 0f);
            if (snow.HasProperty("_Surface")) snow.SetFloat("_Surface", 0f);
            snow.renderQueue = -1;
            Debug.Log("[Final] Dayı: '" + unlit.name + "' + doku '" + doku.name + "' (" + doku.width + "x" + doku.height + ")");
        }
        else
        {
            Debug.LogWarning("[Final] Dayı dokusu ya da gölgelendiricisi yok (doku: " + (doku ? doku.name : "YOK") +
                             ", shader: " + (unlit ? unlit.name : "YOK") + "). Resources/Final/DayiDoku.png olmalı.");
            snow = Make(new Color(0.96f, 0.98f, 1f), 0.35f, doku);
        }
        var gold = Make(new Color(0.85f, 0.62f, 0.18f), 0.55f);
        var red = Make(new Color(0.78f, 0.1f, 0.14f), 0.45f);
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
        {
            bool dayi = !r.name.Contains("Taht") && !r.name.Contains("Sus");
            var mat = r.name.Contains("Sus") ? red : r.name.Contains("Taht") ? gold : snow;
            var arr = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
            for (int i = 0; i < arr.Length; i++) arr[i] = mat;
            r.sharedMaterials = arr;
            r.shadowCastingMode = dayi ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.TwoSided;
        }
    }

    // ---------------- Final karakteri (Noel Baba kıyafetli Dayı) ----------------
    // Model tek renk geliyor; karakteri renkleriyle çalışma anında kuruyoruz.

    Material Paint(Color c, float smooth, float glow = 0f)
    {
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        if (!lit) lit = Shader.Find("Standard");
        var m = new Material(lit);
        m.color = c;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);   // koni gibi elle yapılan parçalar iki yüzden görünsün
        if (glow > 0f && m.HasProperty("_EmissionColor"))
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", c * glow);
        }
        return m;
    }

    Transform legRig;   // kalkıp basan bacak (dizden döner, Update'te FBX bacağıyla aynı açıyı alır)
    System.Random rng;

    float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);

    static void Limb(Transform p, Material m, Vector3 a, Vector3 b, float r, bool cap = true)
    {
        Vector3 d = b - a;
        float len = d.magnitude;
        if (len < 1e-3f) return;
        Part(p, PrimitiveType.Cylinder, m, (a + b) * 0.5f, Quaternion.FromToRotation(Vector3.up, d / len), new Vector3(2f * r, len * 0.5f, 2f * r));
        if (cap) Part(p, PrimitiveType.Sphere, m, b, Quaternion.identity, Vector3.one * 2f * r);
    }

    /// <summary>
    /// Final karakteri: Noel Baba kıyafetli Dayı (kırmızı takım, beyaz kürk kenarlar, açık yaka + göğüs kılı,
    /// kirli sakal, kalın çatık kaş, sarkan ponponlu bere, beyaz çorap, sivri kırmızı ayakkabı, elde tespih).
    /// FBX'ten sadece taht kullanılır; gövde ve bacak gizlenir, yerlerine bu karakter kurulur.
    /// Kalkıp basan bacak FBX'teki bacağın dizine bağlıdır, sinematik aynen çalışır.
    /// </summary>
    void Decorate(Transform body)
    {
        rng = new System.Random(7);
        var B = GetBounds(body);
        foreach (var r in body.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
        foreach (var r in leg.GetComponentsInChildren<Renderer>(true)) r.enabled = false;

        Vector3 up = Vector3.up;
        Vector3 side = Vector3.Cross(up, face).normalized;   // karakterin sağı
        Vector3 c0 = new Vector3(B.center.x, 0f, B.center.z);
        Vector3 At(float f, float l, float y) => c0 + face * f + side * l + up * y;

        float kneeY = knee.y;
        float A = Mathf.Max(1f, B.max.y - kneeY);            // kalçadan tepeye oturma yüksekliği
        float W = Mathf.Abs(B.size.x * side.x) + Mathf.Abs(B.size.z * side.z);
        float kneeLat = Vector3.Dot(knee - c0, side);
        float kneeFwd = Vector3.Dot(knee - c0, face);
        float otherLat = Mathf.Abs(kneeLat) > A * 0.08f ? -kneeLat : kneeLat + (kneeLat >= 0f ? -1f : 1f) * A * 0.3f;
        float tl = (kneeLat + otherLat) * 0.5f;              // gövde iki bacağın ortasında

        float torsoW = Mathf.Clamp(W * 0.75f, A * 0.4f, A * 0.58f);
        float torsoD = torsoW * 0.62f;
        float R = A * 0.15f;                                  // kafa yarıçapı
        float hipY = kneeY + A * 0.02f;
        float shoulderY = kneeY + A * 0.47f;
        float tf = Mathf.Min(-torsoD * 0.1f, kneeFwd - A * 0.3f);
        Vector3 hc = At(tf + torsoD * 0.05f, tl, shoulderY + A * 0.07f + R);
        Quaternion look = Quaternion.LookRotation(face);

        var red = Paint(new Color(0.92f, 0.06f, 0.07f), 0.35f);
        var white = Paint(new Color(0.97f, 0.97f, 0.95f), 0.12f);
        var skin = Paint(new Color(0.97f, 0.78f, 0.6f), 0.3f);
        var dark = Paint(new Color(0.07f, 0.05f, 0.05f), 0.3f);
        var shoe = Paint(new Color(0.9f, 0.04f, 0.06f), 0.85f);
        var sole = Paint(new Color(0.22f, 0.02f, 0.03f), 0.3f);
        var bead = Paint(new Color(1f, 0.98f, 0.94f), 0.95f, 0.25f);

        var root = new GameObject("DayiKarakter").transform;
        root.SetParent(transform, false);

        // ---- Gövde: kırmızı ceket, göbek, beyaz kemer ve etek kenarı ----
        float midY = (hipY + shoulderY) * 0.5f;
        Part(root, PrimitiveType.Capsule, red, At(tf, tl, midY + A * 0.02f), look,
             new Vector3(torsoW, (shoulderY - hipY + torsoW * 0.35f) * 0.5f, torsoD));
        float bellyY = hipY + A * 0.15f, bellyF = tf + torsoD * 0.22f;
        Part(root, PrimitiveType.Sphere, red, At(bellyF, tl, bellyY), look, new Vector3(torsoW * 0.98f, A * 0.3f, torsoD * 1.05f));
        Part(root, PrimitiveType.Cylinder, white, At(bellyF, tl, bellyY - A * 0.02f), look, new Vector3(torsoW * 1.01f, A * 0.03f, torsoD * 1.08f));
        Part(root, PrimitiveType.Cylinder, white, At(tf + torsoD * 0.12f, tl, hipY + A * 0.015f), look, new Vector3(torsoW * 1.04f, A * 0.03f, torsoD * 1.2f));
        // Ceketin ön kenarı (beyaz şerit) ve açık yaka
        float chestF = tf + torsoD * 0.44f;
        Part(root, PrimitiveType.Cube, white, At(bellyF + torsoD * 0.5f, tl, (bellyY + shoulderY - A * 0.2f) * 0.5f - A * 0.04f), look,
             new Vector3(A * 0.035f, shoulderY - A * 0.2f - bellyY, torsoD * 0.08f));
        Part(root, PrimitiveType.Sphere, skin, At(chestF, tl, shoulderY - A * 0.1f), look, new Vector3(torsoW * 0.4f, A * 0.24f, torsoD * 0.22f));
        foreach (float s in new[] { -1f, 1f })
            Part(root, PrimitiveType.Cube, white, At(chestF + torsoD * 0.08f, tl + s * torsoW * 0.11f, shoulderY - A * 0.1f),
                 look * Quaternion.Euler(0f, 0f, s * 22f), new Vector3(A * 0.045f, A * 0.26f, torsoD * 0.08f));
        // Göğüs kılları
        for (int k = 0; k < 55; k++)
        {
            float u = Rand(-1f, 1f), v = Rand(-1f, 1f);
            if (u * u + v * v > 0.85f || u > 0.75f) continue;
            float y = shoulderY - A * 0.1f + u * A * 0.11f;
            float l = v * torsoW * 0.16f * (1f - Mathf.Max(0f, u) * 0.5f);
            float f = chestF + torsoD * 0.11f * Mathf.Sqrt(Mathf.Max(0.05f, 1f - u * u - v * v)) + A * 0.004f;
            Part(root, PrimitiveType.Sphere, dark, At(f, tl + l, y), Quaternion.Euler(Rand(0, 360), Rand(0, 360), 0f),
                 new Vector3(A * 0.016f, A * 0.007f, A * 0.007f));
        }

        // ---- Boyun ve kafa ----
        Part(root, PrimitiveType.Cylinder, white, At(tf, tl, shoulderY), look, new Vector3(torsoW * 0.5f, A * 0.03f, torsoD * 0.62f));
        Limb(root, skin, At(tf + torsoD * 0.05f, tl, shoulderY), hc + up * (-R * 0.6f), R * 0.52f, false);
        float rx = R * 0.92f, ry = R * 1.08f, rz = R * 0.95f;
        Part(root, PrimitiveType.Sphere, skin, hc, look, new Vector3(2f * rx, 2f * ry, 2f * rz));
        Vector3 FaceP(float u, float v, float lift = 0f) =>
            hc + up * (u * ry) + side * (v * rx) + face * (rz * Mathf.Sqrt(Mathf.Max(0f, 1f - u * u - v * v)) + lift * R);
        foreach (float s in new[] { -1f, 1f })
            Part(root, PrimitiveType.Sphere, skin, hc + side * s * rx * 0.97f - up * R * 0.05f, look, new Vector3(0.18f, 0.38f, 0.3f) * R);
        // Kalın çatık kaş
        foreach (float s in new[] { -1f, 1f })
            Part(root, PrimitiveType.Cube, dark, FaceP(0.24f, s * 0.26f, 0.02f), look * Quaternion.Euler(0f, 0f, -s * 14f),
                 new Vector3(0.56f, 0.14f, 0.18f) * R);
        // Kısık gözler
        foreach (float s in new[] { -1f, 1f })
            Part(root, PrimitiveType.Sphere, dark, FaceP(0.07f, s * 0.29f), look, new Vector3(0.16f, 0.09f, 0.08f) * R);
        // Burun
        Part(root, PrimitiveType.Sphere, skin, FaceP(-0.1f, 0f, 0.05f), look * Quaternion.Euler(-12f, 0f, 0f), new Vector3(0.22f, 0.38f, 0.26f) * R);
        foreach (float s in new[] { -1f, 1f })
            Part(root, PrimitiveType.Sphere, dark, FaceP(-0.27f, s * 0.08f, 0.06f), look, new Vector3(0.06f, 0.04f, 0.04f) * R);
        // Bıyık ve asık ağız
        Part(root, PrimitiveType.Cube, dark, FaceP(-0.36f, 0f, 0.01f), look, new Vector3(0.46f, 0.08f, 0.08f) * R);
        foreach (float s in new[] { -1f, 1f })
            Part(root, PrimitiveType.Cube, dark, FaceP(-0.5f, s * 0.1f, 0.0f), look * Quaternion.Euler(0f, 0f, s * 12f), new Vector3(0.22f, 0.045f, 0.06f) * R);
        // Kirli sakal: alt yüz boyunca koyu noktalar
        for (int k = 0; k < 220; k++)
        {
            float u = Rand(-0.98f, -0.12f), v = Rand(-0.85f, 0.85f);
            if (u * u + v * v > 0.93f) continue;
            if (Mathf.Abs(v) < 0.17f && u > -0.32f) continue;                    // burun
            if (Mathf.Abs(v) < 0.24f && u < -0.31f && u > -0.56f) continue;      // ağız
            if (Mathf.Abs(v) > 0.55f && u > -0.3f) continue;                     // elmacık
            Part(root, PrimitiveType.Sphere, dark, FaceP(u, v, 0.005f), look, Vector3.one * R * 0.038f);
        }

        // ---- Noel Baba beresi: beyaz kürk, kırmızı külah, sarkan ponpon ----
        Vector3 band = hc + up * R * 0.66f;
        Part(root, PrimitiveType.Cylinder, white, band, look * Quaternion.Euler(-6f, 0f, 4f), new Vector3(2.05f * rx, 0.17f * R, 2.05f * rz));
        Part(root, PrimitiveType.Cylinder, red, band + up * R * 0.36f, look * Quaternion.Euler(-6f, 0f, 4f), new Vector3(1.8f * rx, 0.24f * R, 1.8f * rz));
        Vector3 coneBase = band + up * R * 0.5f;
        Vector3 dir = (up * 0.7f - side * 0.7f).normalized;          // karakterin soluna yatık
        var cone = new GameObject("Bere");
        cone.transform.SetParent(root, false);
        cone.transform.SetPositionAndRotation(coneBase, Quaternion.LookRotation(dir, face));
        cone.AddComponent<MeshFilter>().sharedMesh = Cone(0.9f * R, 1.5f * R, 16);
        cone.AddComponent<MeshRenderer>().sharedMaterial = red;
        Vector3 tip = coneBase + dir * 1.5f * R;
        Vector3 droop = (-side * 0.5f - up * 0.85f).normalized;
        var cone2 = new GameObject("BereUcu");
        cone2.transform.SetParent(root, false);
        cone2.transform.SetPositionAndRotation(tip - dir * 0.35f * R, Quaternion.LookRotation(droop, face));
        cone2.AddComponent<MeshFilter>().sharedMesh = Cone(0.32f * R, 0.7f * R, 12);
        cone2.AddComponent<MeshRenderer>().sharedMaterial = red;
        Part(root, PrimitiveType.Sphere, white, tip - dir * 0.35f * R + droop * 0.75f * R, Quaternion.identity, Vector3.one * 0.5f * R);

        // ---- Kollar: kırmızı kol, beyaz manşet, ten rengi el; sağ elde tespih ----
        foreach (float s in new[] { -1f, 1f })
        {
            Vector3 sh = At(tf, tl + s * torsoW * 0.5f, shoulderY - A * 0.05f);
            Vector3 el = sh + up * (-A * 0.25f) + side * (s * A * 0.07f) - face * A * 0.02f;
            Vector3 wr = el + face * A * 0.2f - up * A * 0.03f + side * (s * A * 0.015f);
            Part(root, PrimitiveType.Sphere, red, sh, look, Vector3.one * A * 0.17f);
            Limb(root, red, sh, el, A * 0.075f);
            Limb(root, red, el, wr, A * 0.07f, false);
            Vector3 fd = (wr - el).normalized;
            Limb(root, white, wr - fd * A * 0.035f, wr + fd * A * 0.015f, A * 0.085f, false);
            Vector3 hand = wr + fd * A * 0.065f;
            Part(root, PrimitiveType.Sphere, skin, hand, Quaternion.LookRotation(fd), new Vector3(0.11f, 0.12f, 0.14f) * A);
            Part(root, PrimitiveType.Sphere, skin, hand + side * (-s * A * 0.05f) + up * A * 0.03f, Quaternion.LookRotation(fd), new Vector3(0.04f, 0.04f, 0.07f) * A);
            if (s > 0f)
            {
                // Tespih: elden sarkan inci taneleri + püskül
                const int n = 15;
                Vector3 bottom = hand;
                for (int k = 0; k < n; k++)
                {
                    float a = k / (n - 1f);
                    Vector3 p = hand + up * (-A * 0.02f - A * 0.17f * Mathf.Sin(a * Mathf.PI)) + face * (A * 0.06f * (a - 0.5f)) + side * A * 0.03f;
                    Part(root, PrimitiveType.Sphere, bead, p, Quaternion.identity, Vector3.one * A * 0.028f);
                    if (k == n / 2) bottom = p;
                }
                for (int k = 1; k <= 3; k++)
                    Part(root, PrimitiveType.Sphere, bead, bottom - up * A * 0.03f * k, Quaternion.identity, Vector3.one * A * 0.026f);
                Part(root, PrimitiveType.Cylinder, bead, bottom - up * A * 0.14f, Quaternion.identity, new Vector3(0.03f, 0.03f, 0.03f) * A);
            }
        }

        // ---- Bacaklar: kırmızı pantolon, beyaz çorap, sivri parlak kırmızı ayakkabı ----
        legRig = new GameObject("BasanBacak").transform;
        legRig.SetParent(root, false);
        legRig.position = knee;
        float shoeH = Mathf.Clamp(legLength * 0.12f, A * 0.05f, A * 0.1f);
        foreach (bool stomp in new[] { true, false })
        {
            Transform p = stomp ? legRig : root;
            float lat = stomp ? kneeLat : otherLat;
            Vector3 k = stomp ? knee : At(kneeFwd, otherLat, kneeY);
            Vector3 hip = At(tf + torsoD * 0.1f, lat, hipY + A * 0.07f);
            Limb(root, red, hip, k, A * 0.11f);                     // uyluk (hep sabit)
            if (stomp) Part(legRig, PrimitiveType.Sphere, red, k, Quaternion.identity, Vector3.one * A * 0.22f);
            Vector3 ground = k - up * legLength;
            Vector3 ankle = ground + up * shoeH * 1.9f;
            Limb(p, red, k, ankle + up * shoeH * 0.6f, A * 0.095f, false);
            Part(p, PrimitiveType.Cylinder, red, ankle + up * shoeH * 0.75f, Quaternion.identity, new Vector3(A * 0.22f, shoeH * 0.15f, A * 0.22f)); // paça
            Limb(p, white, ankle + up * shoeH * 0.6f, ground + up * shoeH * 0.8f, A * 0.075f, false);              // çorap
            Vector3 sc = ground + up * shoeH * 0.5f + face * A * 0.07f;
            Part(p, PrimitiveType.Sphere, shoe, sc, look, new Vector3(A * 0.18f, shoeH, A * 0.36f));
            Part(p, PrimitiveType.Cube, sole, ground + up * shoeH * 0.06f + face * A * 0.07f, look, new Vector3(A * 0.17f, shoeH * 0.12f, A * 0.34f));
            Part(p, PrimitiveType.Cube, sole, ground + up * shoeH * 0.25f - face * A * 0.07f, look, new Vector3(A * 0.1f, shoeH * 0.5f, A * 0.08f)); // topuk
            var toe = new GameObject("SivriBurun");
            toe.transform.SetParent(p, false);
            Vector3 toeDir = (face + up * 0.35f).normalized;
            toe.transform.SetPositionAndRotation(sc + face * A * 0.14f, Quaternion.LookRotation(toeDir, up));
            toe.AddComponent<MeshFilter>().sharedMesh = Cone(shoeH * 0.45f, A * 0.18f, 12);
            toe.AddComponent<MeshRenderer>().sharedMaterial = shoe;
        }
    }


    static void Part(Transform parent, PrimitiveType type, Material mat, Vector3 pos, Quaternion rot, Vector3 scale)
    {
        var go = GameObject.CreatePrimitive(type);
        var col = go.GetComponent<Collider>();
        if (col) Destroy(col);
        go.transform.SetParent(parent, true);
        go.transform.SetPositionAndRotation(pos, rot);
        Vector3 ps = parent.lossyScale;
        go.transform.localScale = new Vector3(scale.x / Mathf.Max(1e-4f, ps.x), scale.y / Mathf.Max(1e-4f, ps.y), scale.z / Mathf.Max(1e-4f, ps.z));
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
    }

    /// <summary>Ucu +Z'ye bakan koni (havuç burun).</summary>
    static Mesh Cone(float radius, float length, int sides)
    {
        var verts = new Vector3[sides + 2];
        var tris = new int[sides * 6];
        for (int i = 0; i < sides; i++)
        {
            float a = i * Mathf.PI * 2f / sides;
            verts[i] = new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0f);
        }
        verts[sides] = new Vector3(0f, 0f, length);
        verts[sides + 1] = Vector3.zero;
        for (int i = 0; i < sides; i++)
        {
            int n = (i + 1) % sides;
            tris[i * 6] = i; tris[i * 6 + 1] = n; tris[i * 6 + 2] = sides;
            tris[i * 6 + 3] = n; tris[i * 6 + 4] = i; tris[i * 6 + 5] = sides + 1;
        }
        var m = new Mesh { name = "HavucBurun", vertices = verts, triangles = tris };
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    static Vector3 RaceForward()
    {
        Vector3 f = Vector3.forward;
        var line = FinishLine.Instance;
        if (line) f = line.direction;
        else if (TrackPath.Instance && TrackPath.Instance.yaws.Length > 0)
            f = Quaternion.Euler(0f, TrackPath.Instance.yaws[TrackPath.Instance.yaws.Length - 1], 0f) * Vector3.forward;
        f.y = 0f;
        return f.sqrMagnitude > 0.001f ? f.normalized : Vector3.forward;
    }

    /// <summary>Köyün yarış yönündeki en uç noktası.</summary>
    static Vector3 VillageFar(Vector3 fwd, out Vector3 center)
    {
        var v = VillageField.Instance;
        center = FinishLine.Instance ? FinishLine.Instance.transform.position
               : TrackPath.Instance && TrackPath.Instance.points.Length > 0 ? TrackPath.Instance.points[TrackPath.Instance.points.Length - 1]
               : Vector3.zero;
        if (!v || v.items == null || v.items.Length == 0) return center + fwd * 60f;
        Vector3 sum = Vector3.zero; int n = 0;
        foreach (var it in v.items) if (it.t) { sum += it.t.position; n++; }
        if (n == 0) return center + fwd * 60f;
        center = sum / n;
        float far = 0f;
        foreach (var it in v.items) if (it.t) far = Mathf.Max(far, Vector3.Dot(it.t.position - center, fwd));
        return center + fwd * far;
    }

    // ---------------- Köyün sonu ----------------
    static VillageField endFor;
    static Vector3 endPoint, endDir;

    /// <summary>Top köyün sonuna geldi mi? (her şeyi yıkıp en sona varınca sinematik hemen başlasın)</summary>
    public static bool PastVillageEnd(Vector3 p)
    {
        var v = VillageField.Instance;
        if (!v || v.items == null || v.items.Length == 0) return false;
        if (endFor != v)
        {
            endFor = v;
            endDir = RaceForward();
            endPoint = VillageFar(endDir, out _);
        }
        return Vector3.Dot(p - endPoint, endDir) > -3f;
    }

    static float GroundY(Vector3 p, float fallback)
    {
        var hits = Physics.RaycastAll(p + Vector3.up * 300f, Vector3.down, 800f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.NegativeInfinity;
        foreach (var h in hits)
            if (!h.collider.GetComponentInParent<SnowballController>()) best = Mathf.Max(best, h.point.y);
        return float.IsNegativeInfinity(best) ? fallback : best;
    }

    static Transform FindDeep(Transform root, string name)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
    }

    static Bounds GetBounds(Transform root)
    {
        var rs = root.GetComponentsInChildren<Renderer>(true);
        if (rs.Length == 0) return new Bounds(root.position, Vector3.one);
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static Vector3 Center(Transform t) => GetBounds(t).center;

    void BuildCamera()
    {
        mainCam = Camera.main;
        var go = new GameObject("FinalKamera");
        go.transform.SetParent(transform, false);
        cam = go.AddComponent<Camera>();
        cam.fieldOfView = 55f;
        cam.nearClipPlane = 0.2f;
        cam.farClipPlane = 3000f;
        if (mainCam)
        {
            cam.clearFlags = mainCam.clearFlags;
            cam.backgroundColor = mainCam.backgroundColor;
            cam.depth = mainCam.depth + 10f;
            mainWasEnabled = mainCam.enabled;
            mainCam.enabled = false; // ses dinleyicisi ana kamerada kalır
        }
    }

    void BuildOverlay()
    {
        var canvasGo = new GameObject("FinalPerde", typeof(RectTransform));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 90;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        var root = (RectTransform)canvasGo.transform;

        barTop = Bar(root, "UstBant", new Vector2(0f, 1f));
        barBottom = Bar(root, "AltBant", new Vector2(0f, 0f));

        caption = KisUI.Label(root, "Yazi", "", 64, Color.white, TextAnchor.MiddleCenter);
        captionRt = caption.rectTransform;
        KisUI.Place(captionRt, KisUI.BottomCenter, 0f, 150f, 1700f, 110f);
        var o = caption.gameObject.AddComponent<Outline>();
        o.effectColor = KisUI.Navy;
        o.effectDistance = new Vector2(4f, -4f);

        skipHint = KisUI.Label(root, "Atla", "Enter: atla", 22, KisUI.A(Color.white, 0.7f), TextAnchor.MiddleRight);
        KisUI.Place(skipHint.rectTransform, KisUI.BottomRight, 40f, 30f, 400f, 34f);

        var fg = new GameObject("Flas", typeof(RectTransform));
        fg.transform.SetParent(root, false);
        KisUI.Stretch((RectTransform)fg.transform);
        flash = fg.AddComponent<Image>();
        flash.color = new Color(1f, 1f, 1f, 0f);
        flash.raycastTarget = false;
    }

    static Image Bar(RectTransform parent, string name, Vector2 pivotY)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = new Vector2(0f, pivotY.y);
        rt.anchorMax = new Vector2(1f, pivotY.y);
        rt.pivot = new Vector2(0.5f, pivotY.y);
        rt.sizeDelta = new Vector2(0f, 0f);
        var img = go.AddComponent<Image>();
        img.color = Color.black;
        img.raycastTarget = false;
        return img;
    }

    // ---------------- Akış ----------------

    void Update()
    {
        if (!cam) { Finish(); return; }
        t += Time.deltaTime;
        if (SkipPressed() && t > 1f) { Finish(); return; }

        // Sinema bantları
        float bars = Smooth(Mathf.Clamp01(t / 0.6f)) * (1f - Smooth(Mathf.Clamp01((t - (Duration - 0.5f)) / 0.5f)));
        barTop.rectTransform.sizeDelta = new Vector2(0f, 120f * bars);
        barBottom.rectTransform.sizeDelta = new Vector2(0f, 120f * bars);

        Vector3 head = basePos + up * (H * 0.86f);
        Vector3 pos, look;
        float legAng = 0f;

        if (t < 3.2f)
        {
            // 1) Yıkılmış köyün üstünden Dayı'ya doğru süzül
            float k = Smooth(t / 3.2f);
            pos = Vector3.Lerp(basePos + face * (H * 3.4f) + up * (H * 1.0f),
                               basePos + face * (H * 1.7f) + up * (H * 0.5f), k);
            look = Vector3.Lerp(basePos + up * (H * 0.4f), head, k);
            Caption(t < 1.6f ? "Köy yerle bir oldu..." : "...ama KARDAN DAYI uyandı!", t < 1.6f ? 0.6f : 1.6f, 54);
        }
        else if (t < 5.4f)
        {
            // 2) Yerden, aşağıdan: Dayı ayağını kaldırıyor
            float k = (t - 3.2f) / 2.2f;
            pos = basePos + face * (legLength * 2.6f + H * 0.25f) + up * 2.2f + legAxis * (H * 0.08f);
            look = Vector3.Lerp(head, knee + up * legLength * 0.6f, Smooth(k));
            legAng = 105f * Smooth(Mathf.Clamp01((t - 3.5f) / 1.3f));
            if (t > 3.5f && t - Time.deltaTime <= 3.5f) SoundBank.Play(SoundBank.Sfx.Avalanche, null, 0.8f, 0.4f);
            shake = Mathf.Max(shake, 0.08f);
            Caption("Dayı çok sinirli!", 3.3f, 58);
        }
        else
        {
            // 3) Ayağın altındayız... BAM!
            float k = t - 5.4f;
            float drop = Mathf.Clamp01((k - 0.35f) / 0.32f);
            legAng = Mathf.Lerp(105f, 0f, drop * drop);
            // Kamera ayağın iniş yayının üstünde: ayak tam üstümüze iner
            Vector3 arc = (-up * Mathf.Cos(38f * Mathf.Deg2Rad) + face * Mathf.Sin(38f * Mathf.Deg2Rad)) * legLength * 0.9f;
            pos = knee + arc + up * 0.4f;
            Vector3 foot = knee + Quaternion.AngleAxis(legAng, legAxis) * (-up * legLength);
            look = Vector3.Lerp(foot, knee, 0.25f);
            if (legAng < 45f && !impacted) Impact(pos);
            if (impacted)
            {
                float after = t - impactAt;
                flash.color = new Color(1f, 1f, 1f, Mathf.Clamp01(1.4f - after * 0.6f));
                pos += up * -Mathf.Min(after * 2f, 1.2f);
            }
        }

        // Ayak
        leg.rotation = Quaternion.AngleAxis(legAng, legAxis) * legRestRot;
        leg.position = knee;
        if (legRig) { legRig.position = knee; legRig.rotation = Quaternion.AngleAxis(legAng, legAxis); }

        // Kamera + sarsıntı
        shake = Mathf.MoveTowards(shake, 0f, Time.deltaTime * 0.8f);
        float n = Time.time * 23f;
        Vector3 jitter = new Vector3(Mathf.PerlinNoise(n, 0f) - 0.5f, Mathf.PerlinNoise(0f, n) - 0.5f, 0f) * shake * 2.4f;
        cam.transform.position = pos;
        var dir = look - pos;
        if (dir.sqrMagnitude > 0.0001f) cam.transform.rotation = Quaternion.LookRotation(dir, up);
        cam.transform.position += cam.transform.rotation * jitter;
        cam.transform.rotation *= Quaternion.Euler(jitter.y * 6f, 0f, jitter.x * 6f);

        if (t >= Duration) Finish();
    }

    float impactAt;

    void Impact(Vector3 at)
    {
        impacted = true;
        impactAt = t;
        shake = 1f;
        SoundBank.Play(SoundBank.Sfx.Hit, null, 1f, 0.35f);
        SoundBank.Play(SoundBank.Sfx.Break, null, 1f, 0.5f);
        SoundBank.Play(SoundBank.Sfx.Land, null, 1f, 0.45f);
        SnowFX.Burst(at + face * 1.5f, 6f, 90);
        SnowFX.Chunks(at + face * 1.5f, 4f, 30);
        captionStart = t;
        caption.text = "EZİLDİN!";
        caption.fontSize = 140;
        caption.color = KisUI.Berry;
        captionRt.anchoredPosition = new Vector2(0f, 420f);
        captionRt.sizeDelta = new Vector2(1700f, 200f);
        captionLocked = true;
        if (PhoneLink.Instance) PhoneLink.Instance.Buzz(PhoneHaptics.Crash);
    }

    string captionNow;
    float captionStart;
    bool captionLocked;

    void Caption(string text, float _, int size)
    {
        if (captionLocked) return;
        if (captionNow != text) { captionNow = text; captionStart = t; caption.text = text; caption.fontSize = size; }
        float a = Mathf.Clamp01((t - captionStart) * 3f);
        caption.color = new Color(1f, 1f, 1f, a);
        caption.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.85f, 1f, Smooth(a));
    }

    static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

    static bool SkipPressed()
    {
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        var ms = Mouse.current;
        // Sadece Enter: Boşluk kar atma tuşu, oyuncular basıp sinematiği yanlışlıkla geçiyordu.
        return kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame);
#else
        return Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
#endif
    }

    bool fogWas;

    void Finish()
    {
        RenderSettings.fog = fogWas;
        if (Instance == this) Instance = null;
        if (mainCam && mainWasEnabled) mainCam.enabled = true;
        var done = onDone;
        onDone = null;
        Destroy(gameObject);
        done?.Invoke();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (mainCam && !mainCam.enabled) mainCam.enabled = true;
    }
}
