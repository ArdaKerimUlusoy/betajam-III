using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Kış temalı arayüzün ortak parçaları: renk paleti, Baloo 2 yazı tipi, kodla üretilen yuvarlak köşeli
/// sprite'lar ve panel/buton/yazı fabrikaları. Hiçbir görsel dosyası gerekmez (yazı tipi hariç:
/// Resources/UI/Baloo2-*.ttf). Tasarım 1920×1080'e göre yapıldı; CanvasScaler ekrana uydurur.
/// </summary>
public static class KisUI
{
    // ---------------- Palet (tasarımla aynı) ----------------
    public static readonly Color Snow = Hex("F7FAFF");
    public static readonly Color Ice = Hex("CFE0F5");
    public static readonly Color IceLight = Hex("DCE8F8");
    public static readonly Color IceLine = Hex("DCE6F4");
    public static readonly Color IceShadow = Hex("9DB6DC");
    public static readonly Color Navy = Hex("23345C");
    public static readonly Color NavyDark = Hex("141C33");
    public static readonly Color Muted = Hex("5D6F96");
    public static readonly Color Berry = Hex("D94A4A");
    public static readonly Color BerryDark = Hex("A8343A");
    public static readonly Color Pine = Hex("2F6B4F");
    public static readonly Color Gold = Hex("F2B950");
    public static readonly Color GoldDark = Hex("B8862F");
    public static readonly Color Okay = Hex("59D966");
    public static readonly Color OkayBg = Hex("D8F5DD");
    /// <summary>El çizimi kenar çizgilerinin "keçeli kalem" mürekkebi.</summary>
    public static readonly Color Ink = Hex("1B2340");

    /// <summary>Oyuncu renkleri (P1 kırmızı, P2 mavi, P3 yeşil, P4 sarı).</summary>
    public static readonly Color[] Players = { Hex("FF5959"), Hex("4D99FF"), Hex("59D966"), Hex("FFCC40") };

    public static Color PlayerColor(int slot) => slot >= 0 && slot < Players.Length ? Players[slot] : Color.white;

    public static Color Hex(string hex)
    {
        Color c;
        ColorUtility.TryParseHtmlString("#" + hex, out c);
        return c;
    }

    public static Color A(Color c, float alpha) { c.a = alpha; return c; }

    // ---------------- Yazı tipi ----------------
    static Font bold, semi;

    public static Font Bold
    {
        get
        {
            if (!bold) bold = Resources.Load<Font>("UI/Baloo2-ExtraBold");
            if (!bold) bold = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return bold;
        }
    }

    public static Font Semi
    {
        get
        {
            if (!semi) semi = Resources.Load<Font>("UI/Baloo2-SemiBold");
            if (!semi) semi = Bold;
            return semi;
        }
    }

    // ---------------- El çizimi görünüm (Resources/UI/El) ----------------
    // Dosyalar varsa paneller/butonlar kalem çizgili, kesik kâğıt görünümünde çizilir.
    // Yoksa aşağıdaki kodla üretilen düz yuvarlak sprite'lara geri dönülür.

    const float HandRef = 64f; // el çizimi panel dokusunun dilim kenarı (px) = 1 birim yarıçap
    static bool handTried;
    static Sprite handFill, handInk, handGloss, handDiscFill, handDiscInk, snowCap;

    static void LoadHand()
    {
        if (handTried) return;
        handTried = true;
        handFill = SpriteFrom("UI/El/PanelDolgu", 64f);
        handInk = SpriteFrom("UI/El/PanelMurekkep", 64f);
        handGloss = SpriteFrom("UI/El/PanelParlak", 64f);
        handDiscFill = SpriteFrom("UI/El/DaireDolgu", 0f);
        handDiscInk = SpriteFrom("UI/El/DaireMurekkep", 0f);
        var cap = Resources.Load<Texture2D>("UI/El/KarKapak");
        if (cap)
            snowCap = Sprite.Create(cap, new Rect(0, 0, cap.width, cap.height), new Vector2(0.5f, 0f), 100f, 0,
                                    SpriteMeshType.FullRect, new Vector4(120f, 0f, 120f, 0f));
    }

    static Sprite SpriteFrom(string resource, float border)
    {
        var t = Resources.Load<Texture2D>(resource);
        if (!t) return null;
        return Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100f, 0,
                             SpriteMeshType.FullRect, new Vector4(border, border, border, border));
    }

    /// <summary>El çizimi doku dosyaları bulundu mu?</summary>
    public static bool HandDrawn { get { LoadHand(); return handFill != null && handInk != null; } }

    static float RefRadius => HandDrawn ? HandRef : 32f;

    /// <summary>Bir panelin köşe yarıçapı (Panel'e verilen değer).</summary>
    public static float RadiusOf(Image img) => RefRadius / Mathf.Max(0.01f, img.pixelsPerUnitMultiplier);

    /// <summary>Taban gölgesi: el çizimi görünümde mürekkebe yakın, sert "çıkartma" gölgesi.</summary>
    public static Color InkLip(Color c)
    {
        if (!HandDrawn) return c;
        var l = Color.Lerp(c, Ink, 0.7f);
        l.a = Mathf.Max(c.a, 0.85f);
        return l;
    }

    /// <summary>İsimden sabit, küçük bir eğim (°): butonlar elle yapıştırılmış gibi dursun.</summary>
    static float Tilt(string name)
    {
        int h = 0;
        foreach (char ch in name) h = h * 31 + ch;
        return ((h & 0x7fffffff) % 5 - 2) * 0.55f;
    }

    /// <summary>Sahibinin üstüne gerilmiş katman (mürekkep çizgisi / parlaklık).</summary>
    static Image Overlay(Image owner, string name, Sprite sprite, Color color, Image.Type type)
    {
        var rt = Node(owner.transform, name);
        Stretch(rt);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.type = type;
        img.pixelsPerUnitMultiplier = owner.pixelsPerUnitMultiplier;
        img.color = color;
        img.raycastTarget = false;
        rt.gameObject.AddComponent<InkSync>().source = owner;
        return img;
    }

    /// <summary>
    /// Öne çıkan butonun/panelin üstüne el çizimi kar kümesi oturtur (sarkan saçaklarıyla).
    /// height: kar kümesinin yüksekliği (px).
    /// </summary>
    public static Image SnowCap(Component target, float height = 56f)
    {
        LoadHand();
        if (!snowCap || !target) return null;
        var host = (RectTransform)target.transform;
        var hostImg = host.GetComponent<Image>();
        float inset = hostImg ? RadiusOf(hostImg) * 0.3f : 10f;
        var rt = Node(host, "KarKapak");
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.sizeDelta = new Vector2(-2f * inset, height);
        // Dokuda panelin üst kenarı alttan 46/150 yükseklikte; birkaç px içeri otursun.
        rt.anchoredPosition = new Vector2(0f, -height * (46f / 150f) - 3f);
        var cap = rt.gameObject.AddComponent<Image>();
        cap.sprite = snowCap;
        cap.type = Image.Type.Tiled;
        cap.pixelsPerUnitMultiplier = 150f / height;
        cap.raycastTarget = false;
        return cap;
    }

    // ---------------- Sprite'lar ----------------
    static Sprite rounded, circle, ring, frame, hGradient, vGradient;

    /// <summary>9 dilimli yuvarlak köşe (köşe yarıçapı 32 px). Yarıçapı Image.pixelsPerUnitMultiplier ile ayarla.</summary>
    public static Sprite Rounded => rounded ? rounded : rounded = MakeRounded(64, 32f, 0f);

    /// <summary>Daire (radial dolgu için de kullanılır).</summary>
    public static Sprite Circle => circle ? circle : circle = MakeRounded(128, 64f, 0f, false);

    /// <summary>Halka (ince daire çizgisi).</summary>
    public static Sprite Ring => ring ? ring : ring = MakeRounded(128, 64f, 12f, false);

    /// <summary>Kalın yuvarlak çerçeve (TV kasası). 9 dilimli.</summary>
    public static Sprite Frame => frame ? frame : frame = MakeRounded(160, 64f, 22f);

    /// <summary>Soldan sağa beyazdan saydama geçiş.</summary>
    public static Sprite HGradient => hGradient ? hGradient : hGradient = MakeGradient(true);

    /// <summary>Yukarıdan aşağı saydamdan beyaza geçiş.</summary>
    public static Sprite VGradient => vGradient ? vGradient : vGradient = MakeGradient(false);

    static Sprite MakeRounded(int size, float radius, float stroke, bool sliced = true)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "KisUI_Yuvarlak", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
        };
        var px = new Color32[size * size];
        float half = size * 0.5f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = RoundedDistance(x + 0.5f, y + 0.5f, half, half, radius);
                float a = Mathf.Clamp01(0.5f - d);
                if (stroke > 0f) a = Mathf.Min(a, Mathf.Clamp01(d + stroke + 0.5f));
                px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        tex.SetPixels32(px);
        tex.Apply();
        float b = sliced ? radius + stroke * 0.5f : 0f;
        b = Mathf.Min(b, half - 1f);
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                             SpriteMeshType.FullRect, new Vector4(b, b, b, b));
    }

    /// <summary>Yuvarlak köşeli karenin kenarına işaretli uzaklık (içeride negatif).</summary>
    static float RoundedDistance(float x, float y, float hw, float hh, float r)
    {
        float qx = Mathf.Abs(x - hw) - (hw - r);
        float qy = Mathf.Abs(y - hh) - (hh - r);
        float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
        return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
    }

    static Sprite MakeGradient(bool horizontal)
    {
        const int n = 128;
        var tex = new Texture2D(horizontal ? n : 1, horizontal ? 1 : n, TextureFormat.RGBA32, false)
        {
            name = "KisUI_Gecis", wrapMode = TextureWrapMode.Clamp
        };
        for (int i = 0; i < n; i++)
        {
            float t = i / (n - 1f);
            float a = horizontal ? Mathf.SmoothStep(1f, 0f, t) : Mathf.SmoothStep(0f, 1f, t);
            if (horizontal) tex.SetPixel(i, 0, new Color(1f, 1f, 1f, a));
            else tex.SetPixel(0, i, new Color(1f, 1f, 1f, 1f - a));
        }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
    }

    // ---------------- Yerleşim ----------------

    public static RectTransform Node(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = 5; // UI
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        return rt;
    }

    /// <summary>Ebeveyni tamamen kapla (kenar boşluğuyla).</summary>
    public static RectTransform Stretch(RectTransform rt, float inset = 0f)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(inset, inset);
        rt.offsetMax = new Vector2(-inset, -inset);
        return rt;
    }

    /// <summary>
    /// Tasarımdaki gibi yerleştir. anchor: ebeveyndeki tutunma noktası (0,1 = sol üst; 1,0 = sağ alt...).
    /// pos: o noktadan içeri doğru px (x sağa, y aşağı; sağ/alt tutunmada içeri doğru ters çevrilir).
    /// </summary>
    public static RectTransform Place(RectTransform rt, Vector2 anchor, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = anchor;
        float px = anchor.x >= 0.99f ? -x : anchor.x <= 0.01f ? x : x;
        float py = anchor.y <= 0.01f ? y : anchor.y >= 0.99f ? -y : -y;
        rt.anchoredPosition = new Vector2(px, py);
        rt.sizeDelta = new Vector2(w, h);
        return rt;
    }

    public static readonly Vector2 TopLeft = new Vector2(0f, 1f);
    public static readonly Vector2 TopRight = new Vector2(1f, 1f);
    public static readonly Vector2 TopCenter = new Vector2(0.5f, 1f);
    public static readonly Vector2 BottomLeft = new Vector2(0f, 0f);
    public static readonly Vector2 BottomRight = new Vector2(1f, 0f);
    public static readonly Vector2 BottomCenter = new Vector2(0.5f, 0f);
    public static readonly Vector2 Center = new Vector2(0.5f, 0.5f);

    // ---------------- Parçalar ----------------

    /// <summary>
    /// Yuvarlak köşeli panel. radius px cinsinden. El çizimi görünümde kenarına kalem çizgisi eklenir
    /// (ink: false ile kapatılır; çok küçük yarıçaplı ya da yarı saydam panellerde zaten çizilmez).
    /// </summary>
    public static Image Panel(Transform parent, string name, Color color, float radius = 30f, bool ink = true)
    {
        var rt = Node(parent, name);
        var img = rt.gameObject.AddComponent<Image>();
        bool hand = HandDrawn;
        img.sprite = hand ? handFill : Rounded;
        img.type = Image.Type.Sliced;
        img.pixelsPerUnitMultiplier = RefRadius / Mathf.Max(1f, radius);
        img.color = color;
        img.raycastTarget = false;
        if (hand && ink && radius >= 10f && color.a >= 0.6f)
            Overlay(img, "Murekkep", handInk, Ink, Image.Type.Sliced);
        return img;
    }

    /// <summary>Panelin altına "taban gölgesi" (tasarımdaki 0 6px 0 gölge).</summary>
    public static Image Lip(Image panel, Color color, float depth = 6f)
    {
        var lip = Panel(panel.transform.parent, panel.name + "_Golge", InkLip(color), RadiusOf(panel), false);
        lip.transform.SetSiblingIndex(panel.transform.GetSiblingIndex());
        var follow = lip.gameObject.AddComponent<FollowRect>();
        follow.target = panel.rectTransform;
        follow.offset = new Vector2(0f, -depth);
        return lip;
    }

    /// <summary>Daire. ink: true ise kenarına kalem çizgisi (büyük, öne çıkan daireler için).</summary>
    public static Image Disc(Transform parent, string name, Color color, bool ink = false)
    {
        var rt = Node(parent, name);
        var img = rt.gameObject.AddComponent<Image>();
        bool hand = HandDrawn && handDiscFill;
        img.sprite = hand ? handDiscFill : Circle;
        img.color = color;
        img.raycastTarget = false;
        if (hand && ink && handDiscInk) Overlay(img, "Murekkep", handDiscInk, Ink, Image.Type.Simple);
        return img;
    }

    public static Text Label(Transform parent, string name, string text, int size, Color color,
                             TextAnchor align = TextAnchor.MiddleLeft, bool bold = true)
    {
        var rt = Node(parent, name);
        var t = rt.gameObject.AddComponent<Text>();
        t.font = bold ? Bold : Semi;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.text = text;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.supportRichText = true;
        t.raycastTarget = false;
        t.lineSpacing = 0.9f;
        return t;
    }

    /// <summary>Çok satırlı paragraf (sarmalı).</summary>
    public static Text Paragraph(Transform parent, string name, string text, int size, Color color)
    {
        var t = Label(parent, name, text, size, color, TextAnchor.UpperLeft, false);
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.lineSpacing = 1.05f;
        return t;
    }

    public static Shadow Drop(Graphic g, Color color, float x = 0f, float y = -4f)
    {
        var s = g.gameObject.AddComponent<Shadow>();
        s.effectColor = color;
        s.effectDistance = new Vector2(x, y);
        return s;
    }

    /// <summary>Yuvarlak buton: dolgu rengi + taban gölgesi + yazı. Basınca hafifçe çöker.</summary>
    public static Button Button(Transform parent, string name, string label, int fontSize, Color fill, Color lip,
                                Color textColor, UnityAction onClick, float radius = 42f)
    {
        var bg = Panel(parent, name, fill, radius);
        bg.raycastTarget = true;
        var b = bg.gameObject.AddComponent<Button>();
        var colors = b.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1f, 1f, 1f, 1f);
        colors.pressedColor = new Color(0.9f, 0.9f, 0.9f, 1f);
        colors.disabledColor = new Color(0.75f, 0.75f, 0.75f, 0.6f);
        colors.fadeDuration = 0.08f;
        b.colors = colors;
        b.targetGraphic = bg;
        if (onClick != null) b.onClick.AddListener(onClick);
        b.onClick.AddListener(ClickSound);
        if (HandDrawn)
        {
            if (handGloss) Overlay(bg, "Parlak", handGloss, new Color(1f, 1f, 1f, 0.55f), Image.Type.Sliced);
            bg.rectTransform.localEulerAngles = new Vector3(0f, 0f, Tilt(name));
        }
        var t = Label(bg.transform, "Yazi", label, fontSize, textColor, TextAnchor.MiddleCenter);
        Stretch(t.rectTransform);
        t.rectTransform.offsetMin = new Vector2(10f, 4f);
        bg.gameObject.AddComponent<UIPop>().lipColor = InkLip(lip);
        return b;
    }

    static AudioClip clickClip;
    static AudioSource uiAudio;

    /// <summary>Buton sesi: yumuşak "pop" (Resources/UI/Tik). Her basışta perdesi biraz değişir, kulağı yormaz.</summary>
    public static void ClickSound()
    {
        if (!clickClip) clickClip = Resources.Load<AudioClip>("UI/Tik");
        if (!clickClip) return;
        if (!uiAudio)
        {
            var go = new GameObject("ArayuzSesi");
            UnityEngine.Object.DontDestroyOnLoad(go);
            uiAudio = go.AddComponent<AudioSource>();
            uiAudio.playOnAwake = false;
            uiAudio.spatialBlend = 0f;
        }
        uiAudio.pitch = UnityEngine.Random.Range(0.96f, 1.06f);
        uiAudio.PlayOneShot(clickClip, 0.55f * SoundBank.MasterVolume);
    }

    public static Text ButtonText(Button b) => b.GetComponentInChildren<Text>();

    public static InputField Input(Transform parent, string name, string placeholder, int fontSize, int limit)
    {
        var bg = Panel(parent, name, Snow, 42f);
        bg.raycastTarget = true;
        var field = bg.gameObject.AddComponent<InputField>();
        var text = Label(bg.transform, "Yazi", "", fontSize, Navy, TextAnchor.MiddleCenter);
        Stretch(text.rectTransform).offsetMin = new Vector2(20f, 4f);
        text.rectTransform.offsetMax = new Vector2(-20f, 0f);
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        var ph = Label(bg.transform, "Ipucu", placeholder, fontSize - 4, A(Muted, 0.8f), TextAnchor.MiddleCenter, false);
        Stretch(ph.rectTransform).offsetMin = new Vector2(20f, 4f);
        ph.rectTransform.offsetMax = new Vector2(-20f, 0f);
        field.textComponent = text;
        field.placeholder = ph;
        field.characterLimit = limit;
        field.targetGraphic = bg;
        field.caretColor = Navy;
        field.selectionColor = A(Gold, 0.45f);
        field.customCaretColor = true;
        field.caretWidth = 3;
        bg.gameObject.AddComponent<UIPop>().lipColor = InkLip(IceShadow);
        return field;
    }

    public static Slider Slider(Transform parent, string name, float value, UnityAction<float> onChange)
    {
        var root = Node(parent, name);
        var s = root.gameObject.AddComponent<Slider>();
        var track = Panel(root, "Ray", IceLine, 10f);
        Stretch(track.rectTransform);
        track.rectTransform.offsetMin = new Vector2(0f, 14f);
        track.rectTransform.offsetMax = new Vector2(0f, -14f);
        var fillArea = Node(root, "DolguAlani");
        Stretch(fillArea);
        fillArea.offsetMin = new Vector2(0f, 14f);
        fillArea.offsetMax = new Vector2(0f, -14f);
        var fill = Panel(fillArea, "Dolgu", Berry, 10f);
        fill.rectTransform.anchorMin = Vector2.zero;
        fill.rectTransform.anchorMax = new Vector2(0f, 1f);
        fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
        var handleArea = Node(root, "TutamakAlani");
        Stretch(handleArea);
        var handle = Disc(handleArea, "Tutamak", Snow);
        handle.raycastTarget = true;
        handle.rectTransform.sizeDelta = new Vector2(40f, 0f);
        handle.rectTransform.anchorMin = Vector2.zero;
        handle.rectTransform.anchorMax = new Vector2(0f, 1f);
        Drop(handle, A(Navy, 0.35f), 0f, -3f);
        s.fillRect = fill.rectTransform;
        s.handleRect = handle.rectTransform;
        s.targetGraphic = handle;
        s.minValue = 0f;
        s.maxValue = 1f;
        s.value = value;
        if (onChange != null) s.onValueChanged.AddListener(onChange);
        return s;
    }

    /// <summary>"P1" gibi oyuncu rozeti.</summary>
    public static Image Chip(Transform parent, string name, string text, int size, Color fill, Color textColor, out Text label)
    {
        var bg = Panel(parent, name, fill, 18f);
        label = Label(bg.transform, "Yazi", text, size, textColor, TextAnchor.MiddleCenter);
        Stretch(label.rectTransform).offsetMin = new Vector2(0f, 2f);
        return bg;
    }
}
