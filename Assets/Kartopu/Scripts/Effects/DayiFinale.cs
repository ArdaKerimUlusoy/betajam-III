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
        Decorate(body);   // yüz, atkı, şapka, düğmeler (model tek renk geliyor)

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
        var doku = Resources.Load<Texture2D>("Final/DayiDoku");
        var snow = doku ? Make(Color.white, 0.2f, doku) : Make(new Color(0.96f, 0.98f, 1f), 0.35f);
        var gold = Make(new Color(0.85f, 0.62f, 0.18f), 0.55f);
        var red = Make(new Color(0.78f, 0.1f, 0.14f), 0.45f);
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
        {
            var mat = r.name.Contains("Sus") ? red : r.name.Contains("Taht") ? gold : snow;
            var arr = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
            for (int i = 0; i < arr.Length; i++) arr[i] = mat;
            r.sharedMaterials = arr;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided;
        }
    }

    // ---------------- Renkler: göz, burun, ağız, atkı, şapka, düğme ----------------
    // Model tek parça kar beyazı (renk dokusu yok); yüzü ve aksesuarları çalışma anında ekliyoruz.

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

    readonly System.Collections.Generic.List<Vector3> bodyVerts = new System.Collections.Generic.List<Vector3>();

    /// <summary>Gövdenin (dünya) köşe noktaları; mesh okunamıyorsa boş kalır, sınır kutusuyla tahmin edilir.</summary>
    void CollectVerts(Transform body)
    {
        bodyVerts.Clear();
        foreach (var mf in body.GetComponentsInChildren<MeshFilter>(true))
        {
            var mesh = mf.sharedMesh;
            if (!mesh || !mesh.isReadable) continue;
            var m = mf.transform.localToWorldMatrix;
            foreach (var v in mesh.vertices) bodyVerts.Add(m.MultiplyPoint3x4(v));
        }
    }

    /// <summary>Verilen yükseklikte gövdenin yüze dönük (face yönündeki) yüzeyine uzaklık.</summary>
    float FrontAt(float y, Vector3 c, float band, float fallback)
    {
        float best = float.NegativeInfinity;
        foreach (var v in bodyVerts)
            if (Mathf.Abs(v.y - y) < band) best = Mathf.Max(best, Vector3.Dot(v - c, face));
        return float.IsNegativeInfinity(best) ? fallback : best;
    }

    void Decorate(Transform body)
    {
        CollectVerts(body);
        var bb = GetBounds(body);
        float bodyH = bb.size.y;
        Vector3 c = new Vector3(bb.center.x, 0f, bb.center.z);
        float frontFallback = Mathf.Abs(Vector3.Dot(bb.extents, new Vector3(Mathf.Abs(face.x), 0f, Mathf.Abs(face.z))));

        // Kafa: en üstteki kesitler. Genişlik artıp sonra daralınca (boyun) kafanın en geniş yeri bulunmuş olur.
        float R = Mathf.Min(bodyH * 0.2f, Mathf.Min(bb.size.x, bb.size.z) * 0.42f);
        float headY = bb.max.y - R;
        if (bodyVerts.Count > 50)
        {
            const int slices = 30;
            float span = bodyH * 0.55f, prev = 0f, peak = 0f, peakY = headY;
            Vector3 top = Vector3.zero; int tn = 0;
            foreach (var v in bodyVerts) if (v.y > bb.max.y - bodyH * 0.06f) { top += v; tn++; }
            if (tn > 0) { top /= tn; c = new Vector3(top.x, 0f, top.z); }
            for (int s = 1; s <= slices; s++)
            {
                float y = bb.max.y - span * s / slices;
                float r = 0f;
                foreach (var v in bodyVerts)
                    if (Mathf.Abs(v.y - y) < span / slices)
                        r = Mathf.Max(r, new Vector2(v.x - c.x, v.z - c.z).magnitude);
                if (r > peak) { peak = r; peakY = y; }
                if (peak > 0f && r < peak * 0.85f && s > 3) break;   // boyun: daralma başladı
                prev = r;
            }
            if (peak > 0.01f) { R = peak; headY = peakY; }
        }

        Vector3 side = Vector3.Cross(Vector3.up, face).normalized;
        Vector3 headC = new Vector3(c.x, headY, c.z);
        float front = FrontAt(headY, c, R * 0.15f, R);

        var coal = Paint(new Color(0.06f, 0.06f, 0.08f), 0.65f);
        var carrot = Paint(new Color(1f, 0.45f, 0.08f), 0.35f, 0.25f);
        var scarfRed = Paint(new Color(0.85f, 0.08f, 0.12f), 0.3f);
        var scarfGreen = Paint(new Color(0.1f, 0.55f, 0.25f), 0.3f);
        var hatBlack = Paint(new Color(0.08f, 0.07f, 0.1f), 0.45f);
        var gold = Paint(new Color(1f, 0.78f, 0.25f), 0.7f, 0.4f);
        var cheek = Paint(new Color(1f, 0.55f, 0.6f), 0.2f);
        var holly = Paint(new Color(0.12f, 0.5f, 0.2f), 0.5f);

        var root = new GameObject("DayiRenkleri").transform;
        root.SetParent(body, true);

        Vector3 OnFace(float up, float across, float inset = 0.04f)
        {
            float y = headY + up * R;
            float f = FrontAt(y, c, R * 0.12f, front * Mathf.Sqrt(Mathf.Max(0.05f, 1f - up * up - across * across)));
            float a = across * R;
            float depth = Mathf.Sqrt(Mathf.Max(0f, f * f - a * a));
            return new Vector3(c.x, y, c.z) + face * (depth - inset * R) + side * a;
        }

        // Gözler (kömür) + parıltı
        foreach (float sx in new[] { -0.36f, 0.36f })
        {
            Vector3 p = OnFace(0.22f, sx);
            Part(root, PrimitiveType.Sphere, coal, p, Quaternion.LookRotation(face), new Vector3(0.24f, 0.28f, 0.14f) * R);
            Part(root, PrimitiveType.Sphere, Paint(Color.white, 0.9f, 0.6f),
                 p + face * 0.07f * R + Vector3.up * 0.06f * R + side * 0.04f * R, Quaternion.identity, Vector3.one * 0.07f * R);
            // Kaş: kızgın, içe doğru eğik
            Part(root, PrimitiveType.Cube, coal, p + Vector3.up * 0.2f * R,
                 Quaternion.LookRotation(face) * Quaternion.Euler(0f, 0f, sx > 0 ? 18f : -18f), new Vector3(0.3f, 0.06f, 0.08f) * R);
        }
        // Yanaklar
        foreach (float sx in new[] { -0.55f, 0.55f })
            Part(root, PrimitiveType.Sphere, cheek, OnFace(-0.08f, sx, 0.06f), Quaternion.LookRotation(face), new Vector3(0.22f, 0.14f, 0.05f) * R);

        // Havuç burun
        Vector3 noseBase = OnFace(0.0f, 0f, 0.1f);
        var nose = new GameObject("Burun");
        nose.transform.SetParent(root, false);
        nose.transform.position = noseBase;
        nose.transform.rotation = Quaternion.LookRotation(face + Vector3.down * 0.08f);
        nose.AddComponent<MeshFilter>().sharedMesh = Cone(0.15f * R, 1.0f * R, 10);
        nose.AddComponent<MeshRenderer>().sharedMaterial = carrot;

        // Gülümseme: kömür taneleri
        for (int k = 0; k < 7; k++)
        {
            float u = (k / 6f - 0.5f) * 1.1f;
            Part(root, PrimitiveType.Sphere, coal, OnFace(-0.32f + u * u * 0.32f, u * 0.75f), Quaternion.identity, Vector3.one * 0.1f * R);
        }

        // Şapka: geniş kenarlı silindir şapka, kırmızı bant, çoban püskülü
        float hatY = headY + R * 0.82f;
        Quaternion tilt = Quaternion.AngleAxis(-10f, face) * Quaternion.AngleAxis(-6f, side);
        Vector3 hatBase = headC + Vector3.up * (hatY - headY) - face * 0.05f * R;
        Part(root, PrimitiveType.Cylinder, hatBlack, hatBase, tilt, new Vector3(1.6f, 0.05f, 1.6f) * R);
        Part(root, PrimitiveType.Cylinder, hatBlack, hatBase + tilt * Vector3.up * 0.55f * R, tilt, new Vector3(1.05f, 0.55f, 1.05f) * R);
        Part(root, PrimitiveType.Cylinder, scarfRed, hatBase + tilt * Vector3.up * 0.2f * R, tilt, new Vector3(1.08f, 0.1f, 1.08f) * R);
        Vector3 hollyAt = hatBase + tilt * (Vector3.up * 0.22f * R + face * 0.52f * R + side * 0.25f * R);
        Part(root, PrimitiveType.Sphere, holly, hollyAt + side * 0.12f * R, tilt, new Vector3(0.24f, 0.06f, 0.12f) * R);
        Part(root, PrimitiveType.Sphere, holly, hollyAt - side * 0.12f * R, tilt, new Vector3(0.24f, 0.06f, 0.12f) * R);
        for (int k = 0; k < 3; k++)
            Part(root, PrimitiveType.Sphere, Paint(new Color(0.95f, 0.1f, 0.12f), 0.8f, 0.5f),
                 hollyAt + face * 0.05f * R + Quaternion.AngleAxis(k * 120f, face) * Vector3.up * 0.06f * R, Quaternion.identity, Vector3.one * 0.08f * R);

        // Atkı: boynun etrafında kırmızı-yeşil çizgili halka + sarkan uç
        float neckY = headY - R * 0.95f;
        float neckR = Mathf.Max(R * 0.75f, FrontAt(neckY, c, R * 0.12f, R * 0.85f));
        for (int k = 0; k < 3; k++)
            Part(root, PrimitiveType.Cylinder, k == 1 ? scarfGreen : scarfRed,
                 new Vector3(c.x, neckY + (k - 1) * 0.11f * R, c.z), Quaternion.identity, new Vector3(2.12f * neckR, 0.055f * R, 2.12f * neckR));
        Vector3 tail = new Vector3(c.x, neckY, c.z) + face * neckR * 0.95f + side * neckR * 0.45f;
        for (int k = 0; k < 4; k++)
            Part(root, PrimitiveType.Cube, k % 2 == 0 ? scarfRed : scarfGreen,
                 tail + Vector3.down * (0.2f + k * 0.26f) * R + face * 0.04f * k * R,
                 Quaternion.LookRotation(face) * Quaternion.Euler(-8f, 0f, 6f), new Vector3(0.38f, 0.26f, 0.08f) * R);
        // Atkı püskülü
        Part(root, PrimitiveType.Cube, Paint(new Color(1f, 0.9f, 0.4f), 0.3f),
             tail + Vector3.down * 1.18f * R + face * 0.14f * R, Quaternion.LookRotation(face), new Vector3(0.38f, 0.1f, 0.06f) * R);

        // Düğmeler: göğüste kömür (sarı parlak kenarlı)
        for (int k = 0; k < 3; k++)
        {
            float y = neckY - R * (0.7f + k * 0.65f);
            if (y < bb.min.y + bodyH * 0.12f) break;
            float f = FrontAt(y, c, R * 0.15f, frontFallback);
            Vector3 p = new Vector3(c.x, y, c.z) + face * (f - 0.02f * R);
            Part(root, PrimitiveType.Sphere, coal, p, Quaternion.LookRotation(face), new Vector3(0.24f, 0.24f, 0.12f) * R);
            Part(root, PrimitiveType.Cylinder, gold, p - face * 0.02f * R, Quaternion.LookRotation(face) * Quaternion.Euler(90f, 0f, 0f), new Vector3(0.3f, 0.02f, 0.3f) * R);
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

        skipHint = KisUI.Label(root, "Atla", "Boşluk: atla", 22, KisUI.A(Color.white, 0.7f), TextAnchor.MiddleRight);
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
        if (SkipPressed() && t > 0.4f) { Finish(); return; }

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
        return (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame)) ||
               (ms != null && ms.leftButton.wasPressedThisFrame);
#else
        return Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetMouseButtonDown(0);
#endif
    }

    void Finish()
    {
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
