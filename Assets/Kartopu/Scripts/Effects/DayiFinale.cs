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
