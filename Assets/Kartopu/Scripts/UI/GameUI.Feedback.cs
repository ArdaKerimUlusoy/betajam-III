using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Ekrandaki "his" katmanı (sadece kendi topun için):
/// - Buff kullanınca: ortada büyük renkli yazı + ne yaptığı, ekran kenarında renkli parlama, kamera vuruşu
/// - Etki sürerken: kenarda renkli çerçeve (Turbo turuncu, kayarken buzlu), Turbo'da hız çizgileri
/// - "İSABET!" işareti (attığın kar birine çarpınca), "ÇIĞ GELİYOR!", "KAYIYORSUN!", "ZIRH KORUDU!"
/// - Buff yuvası: alınca rulet gibi döner; etki sürerken geri sayım çubuğu
/// </summary>
public partial class GameUI
{
    // Kenar çerçevesi (vinyet)
    Image vignette;
    Color flashColor;
    float flashT;
    // Hız çizgileri
    RectTransform speedLines;
    Image[] lines;
    float[] linePhase;
    // Ortadaki büyük yazı
    Text bannerTitle, bannerSub;
    float bannerAt = -10f, bannerLife = 1.4f;
    // İsabet işareti
    Text hitMarker;
    float hitAt = -10f;
    // Buff yuvası: rulet + geri sayım
    float rouletteUntil;
    int rouletteIndex = -1;
    bool rouletteLanding;
    RectTransform timerBar;
    Image timerFill;
    // Süreli etkilerin başlangıcı (istemcide de çalışsın diye yerel tutulur)
    BuffEffect prevFx;
    float stormAt, unlimitedAt, turboAt, slipAt;
    // Köy: uçan "+N" yazıları ve kombo sayacı
    class Floater { public Text text; public Vector3 world; public float born; }
    readonly List<Floater> floaters = new List<Floater>();
    Text comboText, comboSub;
    int comboShown;
    float comboAt = -10f, lastComboSound;
    // Rakip okları
    class Pointer { public RectTransform root, arrow; public Image disc; public Text label, arrowText; }
    readonly Pointer[] pointers = new Pointer[4];
    // Olay aboneliği
    SnowballBuffs hookedBuffs;
    SnowballController hookedBall;

    void BuildFeedback()
    {
        // Kenar çerçevesi: HUD'un en altında (panellerin arkasında)
        var v = KisUI.Node(hudRoot, "KenarCercevesi");
        KisUI.Stretch(v);
        v.SetAsFirstSibling();
        vignette = v.gameObject.AddComponent<Image>();
        vignette.sprite = VignetteSprite();
        vignette.color = new Color(1f, 1f, 1f, 0f);
        vignette.raycastTarget = false;

        // Hız çizgileri
        speedLines = KisUI.Node(hudRoot, "HizCizgileri");
        KisUI.Stretch(speedLines);
        speedLines.SetSiblingIndex(1);
        const int n = 28;
        lines = new Image[n];
        linePhase = new float[n];
        for (int i = 0; i < n; i++)
        {
            var rt = KisUI.Node(speedLines, "Cizgi" + i);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.sizeDelta = new Vector2(5f, 160f);
            rt.localRotation = Quaternion.Euler(0f, 0f, i * 360f / n + Random.Range(-5f, 5f));
            var img = rt.gameObject.AddComponent<Image>();
            img.color = new Color(1f, 1f, 1f, 0f);
            img.raycastTarget = false;
            lines[i] = img;
            linePhase[i] = Random.value;
        }

        // Ortadaki büyük yazı
        bannerTitle = KisUI.Label(hudRoot, "BuffYazi", "", 104, Color.white, TextAnchor.MiddleCenter);
        KisUI.Place(bannerTitle.rectTransform, KisUI.Center, 0f, -270f, 1400f, 130f);
        var o1 = bannerTitle.gameObject.AddComponent<Outline>();
        o1.effectColor = KisUI.Navy;
        o1.effectDistance = new Vector2(5f, -5f);
        KisUI.Drop(bannerTitle, KisUI.A(KisUI.Navy, 0.45f), 0f, -9f);
        bannerSub = KisUI.Label(hudRoot, "BuffAlt", "", 36, Color.white, TextAnchor.MiddleCenter);
        KisUI.Place(bannerSub.rectTransform, KisUI.Center, 0f, -185f, 1400f, 50f);
        var o2 = bannerSub.gameObject.AddComponent<Outline>();
        o2.effectColor = KisUI.Navy;
        o2.effectDistance = new Vector2(3f, -3f);

        // İsabet işareti
        hitMarker = KisUI.Label(hudRoot, "Isabet", "İSABET!", 54, KisUI.Gold, TextAnchor.MiddleCenter);
        KisUI.Place(hitMarker.rectTransform, KisUI.Center, 0f, -110f, 600f, 70f);
        var o3 = hitMarker.gameObject.AddComponent<Outline>();
        o3.effectColor = KisUI.Navy;
        o3.effectDistance = new Vector2(3f, -3f);
        hitMarker.enabled = false;

        // Buff yuvasında geri sayım çubuğu
        if (buffPill)
        {
            var bar = KisUI.Panel(buffPill, "SureCubugu", KisUI.IceLine, 6f, false);
            timerBar = bar.rectTransform;
            KisUI.Place(timerBar, KisUI.TopLeft, 136f, 104f, 300f, 10f);
            timerFill = KisUI.Panel(timerBar, "Dolgu", KisUI.Gold, 6f, false);
            timerFill.rectTransform.anchorMin = Vector2.zero;
            timerFill.rectTransform.anchorMax = Vector2.one;
            timerFill.rectTransform.offsetMin = timerFill.rectTransform.offsetMax = Vector2.zero;
            timerBar.gameObject.SetActive(false);
        }

        for (int i = 0; i < 4; i++) pointers[i] = MakePointer(i);

        for (int i = 0; i < 14; i++)
        {
            var t = KisUI.Label(hudRoot, "ArtiPuan" + i, "", 40, KisUI.Gold, TextAnchor.MiddleCenter);
            t.rectTransform.anchorMin = t.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            t.rectTransform.sizeDelta = new Vector2(200f, 60f);
            var o = t.gameObject.AddComponent<Outline>();
            o.effectColor = KisUI.Navy;
            o.effectDistance = new Vector2(2f, -2f);
            t.enabled = false;
            floaters.Add(new Floater { text = t, born = -10f });
        }
        comboText = KisUI.Label(hudRoot, "Kombo", "", 88, Color.white, TextAnchor.MiddleRight);
        KisUI.Place(comboText.rectTransform, KisUI.Center, 760f, -120f, 900f, 110f);
        comboText.rectTransform.anchorMin = comboText.rectTransform.anchorMax = new Vector2(1f, 0.5f);
        comboText.rectTransform.pivot = new Vector2(1f, 0.5f);
        comboText.rectTransform.anchoredPosition = new Vector2(-60f, 40f);
        var co = comboText.gameObject.AddComponent<Outline>();
        co.effectColor = KisUI.Navy;
        co.effectDistance = new Vector2(5f, -5f);
        var co2 = comboText.gameObject.AddComponent<Shadow>();   // kalın gölge: her zeminde okunsun
        co2.effectColor = KisUI.A(Color.black, 0.55f);
        co2.effectDistance = new Vector2(8f, -9f);
        comboSub = KisUI.Label(hudRoot, "KomboAlt", "", 30, Color.white, TextAnchor.MiddleRight);
        comboSub.rectTransform.anchorMin = comboSub.rectTransform.anchorMax = new Vector2(1f, 0.5f);
        comboSub.rectTransform.pivot = new Vector2(1f, 0.5f);
        comboSub.rectTransform.sizeDelta = new Vector2(700f, 44f);
        comboSub.rectTransform.anchoredPosition = new Vector2(-64f, -20f);
        var cso = comboSub.gameObject.AddComponent<Outline>();
        cso.effectColor = KisUI.Navy;
        cso.effectDistance = new Vector2(2f, -2f);
        VillageField.Smashed += OnVillageSmashed;

        SnowballThrower.AnyEnded += OnAnyThrowEnded;
        AvalancheFX.Spawned += OnAvalancheSpawned;
        SnowStorm.Started += OnSnowStormStarted;
        BuildSwallowUi();
    }

    Pointer MakePointer(int slot)
    {
        var p = new Pointer();
        p.root = KisUI.Node(hudRoot, "RakipOku" + slot);
        p.root.anchorMin = p.root.anchorMax = new Vector2(0.5f, 0.5f);
        p.root.sizeDelta = new Vector2(84f, 84f);
        p.arrow = KisUI.Node(p.root, "Ok");
        p.arrow.anchorMin = p.arrow.anchorMax = new Vector2(0.5f, 0.5f);
        p.arrow.sizeDelta = new Vector2(84f, 84f);
        p.arrowText = KisUI.Label(p.arrow, "Uc", "▶", 40, KisUI.PlayerColor(slot), TextAnchor.MiddleCenter);
        KisUI.Place(p.arrowText.rectTransform, KisUI.Center, 46f, 0f, 50f, 50f);
        var o = p.arrowText.gameObject.AddComponent<Outline>();
        o.effectColor = KisUI.Navy;
        o.effectDistance = new Vector2(2f, -2f);
        p.disc = KisUI.Disc(p.root, "Daire", KisUI.PlayerColor(slot), true);
        KisUI.Place(p.disc.rectTransform, KisUI.Center, 0f, 0f, 64f, 64f);
        p.label = KisUI.Label(p.disc.transform, "Yazi", "P" + (slot + 1), 22, KisUI.Navy, TextAnchor.MiddleCenter);
        KisUI.Stretch(p.label.rectTransform).offsetMin = new Vector2(0f, 2f);
        p.root.gameObject.SetActive(false);
        return p;
    }

    /// <summary>Ekranda görünmeyen yakın rakipler: kenarda, onun renginde ok + mesafe.</summary>
    void UpdatePointers(SnowballController mine)
    {
        var cam = Camera.main;
        bool intro = SnowballCamera.Main && SnowballCamera.Main.IntroPlaying;
        Vector2 size = hudRoot.rect.size;
        for (int s = 0; s < 4; s++) if (pointers[s] != null) pointers[s].root.gameObject.SetActive(false);
        if (!cam || !mine || intro) return;
        foreach (var other in SnowballNetwork.All)
        {
            if (!other || other.IsOwner || other.Slot < 0 || other.Slot > 3 || !other.Ball || other.Ball.Consumed) continue;
            Vector3 wp = other.transform.position;
            float dist = Vector3.Distance(wp, mine.transform.position);
            if (dist > 90f) continue;
            Vector3 vp = cam.WorldToViewportPoint(wp);
            bool behind = vp.z < 0f;
            bool onScreen = !behind && vp.x > 0.03f && vp.x < 0.97f && vp.y > 0.05f && vp.y < 0.95f;
            if (onScreen) continue;
            Vector2 dir = new Vector2(vp.x - 0.5f, vp.y - 0.5f);
            if (behind) { dir = -dir; if (dir.y > -0.15f) dir.y = -0.15f - Mathf.Abs(dir.y); } // arkadakiler: alt kenar
            if (dir.sqrMagnitude < 0.0001f) dir = Vector2.down;
            // Ekran kenarındaki kutuya yansıt
            float mx = size.x * 0.5f - 70f, my = size.y * 0.5f - 90f;
            float scale = Mathf.Min(mx / Mathf.Max(0.0001f, Mathf.Abs(dir.x)), my / Mathf.Max(0.0001f, Mathf.Abs(dir.y)));
            Vector2 pos = dir * scale;
            var p = pointers[other.Slot];
            p.root.gameObject.SetActive(true);
            p.root.anchoredPosition = pos;
            float ang = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            p.arrow.localRotation = Quaternion.Euler(0f, 0f, ang);
            p.label.text = ShortName(other.DisplayName, 5) + "\n<size=15>" + Mathf.RoundToInt(dist) + "m</size>";
            p.label.lineSpacing = 0.75f;
            // Yaklaştıkça büyür ve atar
            float near = Mathf.InverseLerp(90f, 8f, dist);
            float pulse = 1f + 0.08f * near * Mathf.Sin(Time.time * 10f);
            p.root.localScale = Vector3.one * Mathf.Lerp(0.75f, 1.15f, near) * pulse;
        }
    }

    void OnVillageSmashed(SnowballController ball, Vector3 world, int points, int combo)
    {
        if (!hookedBall || ball != hookedBall) return;
        // En eski yazıyı yeniden kullan
        Floater f = floaters[0];
        foreach (var x in floaters) if (x.born < f.born) f = x;
        f.world = world + Random.insideUnitSphere * 0.4f;
        f.born = Time.time;
        f.text.text = "+" + points;
        f.text.enabled = true;
        comboShown = combo;
        comboAt = Time.time;
        if (combo >= 3 && Time.time - lastComboSound > 0.06f)
        {
            lastComboSound = Time.time;
            SoundBank.Play(SoundBank.Sfx.Beep, null, 0.25f, Mathf.Min(2.4f, 1f + combo * 0.05f));
        }
    }

    // Kombo renkleri: karlı/kırmızı sahnede kaybolmayan parlak neon tonlar; 20+ gökkuşağı gibi akar.
    static Color ComboColor(int combo)
    {
        if (combo >= 20) return Color.HSVToRGB(Mathf.Repeat(Time.time * 1.6f, 1f), 0.8f, 1f);
        if (combo >= 12) return KisUI.Hex("FF4FE0");   // pembe-mor neon
        if (combo >= 6) return KisUI.Hex("B6FF3B");    // limon yeşili
        return KisUI.Hex("4FF3FF");                    // buz mavisi
    }

    void UpdateVillageFeedback()
    {
        var cam = Camera.main;
        float now = Time.time;
        foreach (var f in floaters)
        {
            float age = now - f.born;
            if (age > 0.9f || !cam) { if (f.text.enabled) f.text.enabled = false; continue; }
            Vector3 sp = cam.WorldToScreenPoint(f.world + Vector3.up * age * 2.2f);
            if (sp.z <= 0f) { f.text.enabled = false; continue; }
            Vector2 local;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(hudRoot, sp, null, out local);
            f.text.rectTransform.anchoredPosition = local;
            f.text.rectTransform.localScale = Vector3.one * Pop(age, 0.5f) * Mathf.Lerp(1f, 0.8f, age);
            f.text.color = KisUI.A(ComboColor(comboShown), Mathf.Clamp01((0.9f - age) * 4f));
        }

        float cs = now - comboAt;
        bool show = comboShown >= 2 && cs < 1.4f;
        comboText.enabled = comboSub.enabled = show;
        if (show)
        {
            comboText.text = "x" + comboShown + " KOMBO!";
            Color c = ComboColor(comboShown);
            float fade = Mathf.Clamp01((1.4f - cs) * 3f);
            comboText.color = KisUI.A(c, fade);
            float mult = 1f + Mathf.Min(comboShown - 1, 20) * 0.1f;
            comboSub.text = "puan x" + mult.ToString("0.0");
            comboSub.color = KisUI.A(Color.white, fade);
            float big = Mathf.Lerp(1f, 1.35f, Mathf.InverseLerp(2f, 25f, comboShown));
            comboText.rectTransform.localScale = Vector3.one * big * Pop(cs, 0.25f);
            comboText.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(now * 30f) * Mathf.Clamp01(1f - cs * 4f) * 4f);
        }
    }

    void OnDisableFeedback()
    {
        VillageField.Smashed -= OnVillageSmashed;
        SnowballThrower.AnyEnded -= OnAnyThrowEnded;
        AvalancheFX.Spawned -= OnAvalancheSpawned;
        SnowStorm.Started -= OnSnowStormStarted;
        Hook(null);
    }

    static Sprite vignetteSprite;

    /// <summary>Ortası saydam, kenarları dolu yumuşak çerçeve.</summary>
    static Sprite VignetteSprite()
    {
        if (vignetteSprite) return vignetteSprite;
        const int w = 256, h = 144;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Vinyet" };
        var px = new Color32[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float dx = (x + 0.5f) / w * 2f - 1f, dy = (y + 0.5f) / h * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx * 0.85f + dy * dy * 1.15f);
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.62f, 1.25f, d));
                px[y * w + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        tex.SetPixels32(px);
        tex.Apply();
        vignetteSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
        return vignetteSprite;
    }

    // ---------------- Olaylar ----------------

    void Hook(SnowballController ball)
    {
        if (ball == hookedBall) return;
        if (hookedBuffs)
        {
            hookedBuffs.Used -= OnMyBuffUsed;
            hookedBuffs.Absorbed -= OnMyArmorAbsorbed;
        }
        hookedBall = ball;
        hookedBuffs = ball ? ball.GetComponent<SnowballBuffs>() : null;
        if (hookedBuffs)
        {
            hookedBuffs.Used += OnMyBuffUsed;
            hookedBuffs.Absorbed += OnMyArmorAbsorbed;
        }
        prevFx = hookedBuffs ? hookedBuffs.Effects : BuffEffect.None;
    }

    void OnMyBuffUsed(BuffType t)
    {
        Color c = t == BuffType.KarFirtinasi ? new Color(0.85f, 0.93f, 1f) : SnowballBuffs.Colors[(int)t];
        Banner(SnowballBuffs.Names[(int)t].ToUpperInvariant() + "!", BuffHints[(int)t], c);
        FlashEdge(c, 0.55f);
        var cam = SnowballCamera.Main;
        if (cam)
        {
            cam.AddShake(t == BuffType.Turbo || t == BuffType.CigDalgasi ? 0.35f : 0.18f);
            cam.FovKick(t == BuffType.Turbo ? 16f : 6f);
        }
        if (buffPill) buffPill.localScale = Vector3.one * 1.25f;
    }

    void OnMyArmorAbsorbed()
    {
        Color ice = SnowballBuffs.Colors[(int)BuffType.BuzZirhi];
        Banner("ZIRH KORUDU!", "Darbe buzda kaldı", ice);
        FlashEdge(ice, 0.5f);
    }

    void OnAnyThrowEnded(SnowballThrower thrower, Vector3 pos, bool hit)
    {
        if (!hit || !thrower || !hookedBall || thrower.gameObject != hookedBall.gameObject) return;
        hitAt = Time.time;
        SoundBank.Play(SoundBank.Sfx.Beep, null, 0.5f, 1.9f);
    }

    void OnAvalancheSpawned(Transform target)
    {
        if (!target || !hookedBall || target != hookedBall.transform) return;
        Color purple = SnowballBuffs.Colors[(int)BuffType.CigDalgasi];
        Banner("ÇIĞ GELİYOR!", "Arkana dikkat!", purple, 2f);
        FlashEdge(purple, 0.45f);
        if (SnowballCamera.Main) SnowballCamera.Main.AddShake(0.3f);
    }

    void OnSnowStormStarted()
    {
        Color frost = new Color(0.62f, 0.8f, 1f);
        Banner("KAR FIRTINASI!", "Rüzgâr sertleşiyor, görüş azalıyor", frost, 2.2f);
        FlashEdge(Color.white, 0.35f);
    }

    void Banner(string title, string sub, Color color, float life = 1.4f)
    {
        bannerTitle.text = title;
        bannerTitle.color = color;
        bannerSub.text = sub;
        bannerAt = Time.time;
        bannerLife = life;
    }

    void FlashEdge(Color c, float strength)
    {
        flashColor = c;
        flashT = strength;
    }

    // ---------------- Kare kare ----------------

    void UpdateFeedback(SnowballController ball)
    {
        Hook(ball);
        UpdatePointers(ball);
        UpdateVillageFeedback();
        UpdateSwallowUi(ball);
        var buffs = hookedBuffs;
        float now = Time.time;
        BuffEffect fx = buffs && ball && !ball.Consumed ? buffs.Effects : BuffEffect.None;

        // Etkilerin başladığı anı yakala (süre çubuğu + "KAYIYORSUN!")
        BuffEffect started = fx & ~prevFx;
        if ((started & BuffEffect.Firtina) != 0) stormAt = now;
        if ((started & BuffEffect.Sinirsiz) != 0) unlimitedAt = now;
        if ((started & BuffEffect.Turbo) != 0) turboAt = now;
        if ((started & BuffEffect.Kayma) != 0)
        {
            slipAt = now;
            Color frost = SnowballBuffs.Colors[(int)BuffType.BuzMayini];
            Banner("KAYIYORSUN!", "Buz mayınına bastın", frost);
            FlashEdge(frost, 0.45f);
        }
        prevFx = fx;

        // ---- Kenar çerçevesi: anlık parlama + süren etki rengi
        Color sustain = Color.clear;
        float pulse = 0.75f + 0.25f * Mathf.Sin(now * 9f);
        if ((fx & BuffEffect.Turbo) != 0) sustain = KisUI.A(SnowballBuffs.Colors[(int)BuffType.Turbo], 0.42f * pulse);
        else if ((fx & BuffEffect.Kayma) != 0) sustain = KisUI.A(new Color(0.75f, 0.93f, 1f), 0.5f);
        else if ((fx & BuffEffect.Firtina) != 0) sustain = KisUI.A(Color.white, 0.32f * pulse);
        else if ((fx & BuffEffect.Sinirsiz) != 0) sustain = KisUI.A(SnowballBuffs.Colors[(int)BuffType.SinirsizKar], 0.25f * pulse);
        else if ((fx & BuffEffect.Zirh) != 0) sustain = KisUI.A(SnowballBuffs.Colors[(int)BuffType.BuzZirhi], 0.16f);
        flashT = Mathf.MoveTowards(flashT, 0f, Time.deltaTime * 1.4f);
        Color vc = sustain.a >= flashT ? sustain : KisUI.A(flashColor, flashT);
        vignette.color = Color.Lerp(vignette.color, vc, 1f - Mathf.Exp(-14f * Time.deltaTime));

        // ---- Hız çizgileri (Turbo)
        bool turbo = (fx & BuffEffect.Turbo) != 0;
        float lineAlpha = turbo ? 0.55f : 0f;
        for (int i = 0; i < lines.Length; i++)
        {
            var img = lines[i];
            var c = img.color;
            c.a = Mathf.MoveTowards(c.a, lineAlpha * (0.5f + 0.5f * Mathf.Sin(now * 13f + i * 2.1f)), Time.deltaTime * 4f);
            img.color = c;
            if (c.a <= 0.001f) continue;
            float k = Mathf.Repeat(now * 2.6f + linePhase[i], 1f);
            var rt = img.rectTransform;
            float dist = Mathf.Lerp(380f, 980f, k);
            float ang = rt.localEulerAngles.z * Mathf.Deg2Rad;
            rt.anchoredPosition = new Vector2(-Mathf.Sin(ang), Mathf.Cos(ang)) * dist;
            rt.sizeDelta = new Vector2(5f, Mathf.Lerp(90f, 260f, k));
        }
        if (SnowballCamera.Main) SnowballCamera.Main.extraFov = turbo ? 9f : 0f;

        // ---- Ortadaki büyük yazı
        float bs = now - bannerAt;
        float bk = Mathf.Clamp01(bs / bannerLife);
        float alpha = bs < 0f ? 0f : Mathf.Clamp01((1f - bk) * 4f);
        bannerTitle.enabled = bannerSub.enabled = alpha > 0.01f;
        if (bannerTitle.enabled)
        {
            var tc = bannerTitle.color; tc.a = alpha; bannerTitle.color = tc;
            bannerSub.color = new Color(1f, 1f, 1f, alpha);
            float scale = Pop(bs, 0.5f) * Mathf.Lerp(1f, 1.06f, bk);
            bannerTitle.rectTransform.localScale = Vector3.one * scale;
        }

        // ---- İsabet işareti
        float hs = now - hitAt;
        hitMarker.enabled = hs < 0.8f;
        if (hitMarker.enabled)
        {
            hitMarker.rectTransform.localScale = Vector3.one * Pop(hs, 0.6f);
            hitMarker.color = KisUI.A(KisUI.Gold, Mathf.Clamp01((0.8f - hs) * 4f));
        }

        // ---- Buff yuvasında süre çubuğu
        if (timerBar)
        {
            float remain = 0f, total = 1f;
            string label = "";
            if (buffs)
            {
                if (turbo) { total = buffs.turboSeconds; remain = total - (now - turboAt); label = "Turbo"; }
                else if ((fx & BuffEffect.Firtina) != 0) { total = buffs.stormSeconds; remain = total - (now - stormAt); label = "Fırtına · 2x büyüme"; }
                else if ((fx & BuffEffect.Sinirsiz) != 0) { total = buffs.unlimitedSeconds; remain = total - (now - unlimitedAt); label = "Sınırsız kar"; }
                else if ((fx & BuffEffect.Kayma) != 0) { total = buffs.mineSlipSeconds; remain = total - (now - slipAt); label = "Kayıyorsun!"; }
            }
            bool on = label.Length > 0;
            timerBar.gameObject.SetActive(on);
            if (on)
            {
                float f = Mathf.Clamp01(remain / Mathf.Max(0.01f, total));
                timerFill.rectTransform.anchorMax = new Vector2(f, 1f);
                timerFill.color = SnowballBuffs.AuraColor(fx);
                if ((fx & BuffEffect.Firtina) != 0 && !turbo) timerFill.color = KisUI.IceShadow;
                buffHint.text = label + "  ·  " + Mathf.Max(0f, remain).ToString("0.0") + " sn";
            }
        }
    }

    /// <summary>Buff yuvası: yeni buff gelince kısa bir rulet (harfler ve renkler döner), sonra yerine oturur.</summary>
    bool UpdateRoulette(BuffType held)
    {
        float now = Time.time;
        if (now < rouletteUntil)
        {
            int k = 1 + (int)(now * 16f) % 7;
            if (k != rouletteIndex)
            {
                rouletteIndex = k;
                SoundBank.Play(SoundBank.Sfx.Beep, null, 0.22f, 1.4f + k * 0.06f);
            }
            Color c = k == (int)BuffType.KarFirtinasi ? KisUI.Hex("9DB6DC") : SnowballBuffs.Colors[k];
            buffRing.color = c;
            buffIcon.color = Color.Lerp(Color.white, c, 0.25f);
            buffLetter.text = BuffLetters[k];
            buffLetter.color = KisUI.Navy;
            buffName.text = "...";
            buffHint.text = "Buff seçiliyor";
            rouletteLanding = true;
            return true;
        }
        if (rouletteLanding)
        {
            rouletteLanding = false;
            buffPill.localScale = Vector3.one * 1.3f;
            SoundBank.Play(SoundBank.Sfx.Pickup, null, 0.9f, 1.15f);
            Color c = held == BuffType.KarFirtinasi ? new Color(0.85f, 0.93f, 1f) : SnowballBuffs.Colors[(int)held];
            if (held != BuffType.Yok) Banner(SnowballBuffs.Names[(int)held], "Kullanmak için Q / telefonda BUFF", c, 1.1f);
        }
        return false;
    }

    void StartRoulette() => rouletteUntil = Time.time + 0.7f;
}
