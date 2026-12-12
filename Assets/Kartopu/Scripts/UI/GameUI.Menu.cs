using UnityEngine;
using UnityEngine.UI;

/// <summary>Ana menü + "Nasıl Oynanır" ve "Ayarlar" pencereleri.</summary>
public partial class GameUI
{
    InputField codeField, ipField, nickField;
    Text menuStatus, ipInfo, fullscreenText;
    Button hostButton, joinButton;
    RectTransform howToPanel, settingsPanel;

    void BuildMenu()
    {
        Backdrop(menuRoot, "UI/MenuArka", KisUI.Ice);
        var flakes = KisUI.Node(menuRoot, "KarTaneleri");
        KisUI.Stretch(flakes);
        flakes.gameObject.AddComponent<UIFlakes>().count = 130;

        // Sol altta RGB LED'li yılbaşı ağacı (butonların arkasında kalır)
        var led = LedTree.Create(menuRoot, 360f);
        if (led)
        {
            var lrtTree = (RectTransform)led.transform;
            KisUI.Place(lrtTree, KisUI.BottomLeft, 22f, -6f, lrtTree.sizeDelta.x, 360f);
        }

        var logoTex = Resources.Load<Texture2D>("UI/El/Logo");
        if (logoTex)
        {
            // El yazısı logo (Resources/UI/El/Logo.png)
            var lrt = KisUI.Node(menuRoot, "Logo");
            var logo = lrt.gameObject.AddComponent<Image>();
            logo.sprite = Sprite.Create(logoTex, new Rect(0, 0, logoTex.width, logoTex.height), new Vector2(0.5f, 0.5f), 100f);
            logo.preserveAspect = true;
            logo.raycastTarget = false;
            KisUI.Place(lrt, KisUI.TopLeft, 112f, 34f, 760f, 290f);
        }
        else
        {
            var t = KisUI.Label(menuRoot, "Baslik", "KARTOPU", 150, KisUI.Navy, TextAnchor.UpperLeft);
            KisUI.Place(t.rectTransform, KisUI.TopLeft, 150f, 70f, 900f, 170f);
            KisUI.Drop(t, KisUI.A(Color.white, 0.6f), 0f, -5f);
            var t2 = KisUI.Label(menuRoot, "Baslik2", "YARIŞI", 104, KisUI.Berry, TextAnchor.UpperLeft);
            KisUI.Place(t2.rectTransform, KisUI.TopLeft, 156f, 218f, 700f, 120f);
            KisUI.Drop(t2, KisUI.A(Color.white, 0.6f), 0f, -4f);
        }
        var tag = KisUI.Label(menuRoot, "Slogan", "Yuvarlan, büyü, kar at — sonunda köyü yık!", 32, KisUI.Hex("3F5582"), TextAnchor.UpperLeft, false);
        KisUI.Place(tag.rectTransform, KisUI.TopLeft, 156f, 345f, 760f, 44f);

        // Takma ad (kaydedilir; lobide, yarışta ve sonuçlarda "P1" yerine görünür)
        var nickTitle = KisUI.Label(menuRoot, "AdBaslik", "TAKMA ADIN", 20, KisUI.Hex("3F5582"), TextAnchor.MiddleLeft);
        KisUI.Place(nickTitle.rectTransform, KisUI.TopLeft, 160f, 405f, 300f, 26f);
        nickField = KisUI.Input(menuRoot, "TakmaAd", "Adını yaz", 32, SnowballNetwork.NickMax);
        KisUI.Place((RectTransform)nickField.transform, KisUI.TopLeft, 150f, 433f, 560f, 76f);
        nickField.text = SnowballNetwork.SavedNick;
        nickField.onValidateInput += (text, index, ch) => ch == '<' || ch == '>' || ch == '\n' ? '\0' : ch;
        nickField.onEndEdit.AddListener(SaveNick);
        var nickOutline = nickField.gameObject.AddComponent<Outline>();
        nickOutline.effectColor = KisUI.IceShadow;
        nickOutline.effectDistance = new Vector2(3f, -3f);
        const float shift = 108f; // aşağıdaki her şey takma ad kutusu kadar aşağı kaydı

        hostButton = KisUI.Button(menuRoot, "OdaKur", "+  Oda Kur", 36, KisUI.Berry, KisUI.BerryDark, Color.white, OnHostClicked);
        KisUI.Place((RectTransform)hostButton.transform, KisUI.TopLeft, 150f, 425f + shift, 560f, 88f);
        KisUI.SnowCap(hostButton, 58f);

        codeField = KisUI.Input(menuRoot, "OdaKodu", "ODA KODU", 34, 10);
        KisUI.Place((RectTransform)codeField.transform, KisUI.TopLeft, 150f, 533f + shift, 316f, 88f);
        codeField.onValidateInput += (text, index, ch) => char.IsLetterOrDigit(ch) ? char.ToUpperInvariant(ch) : '\0';
        var outline = codeField.gameObject.AddComponent<Outline>();
        outline.effectColor = KisUI.IceShadow;
        outline.effectDistance = new Vector2(3f, -3f);

        joinButton = KisUI.Button(menuRoot, "Katil", "Katıl", 36, KisUI.Navy, KisUI.Hex("121C35"), Color.white, OnJoinClicked);
        KisUI.Place((RectTransform)joinButton.transform, KisUI.TopLeft, 480f, 533f + shift, 230f, 88f);

        var how = KisUI.Button(menuRoot, "NasilOynanir", "Nasıl Oynanır", 28, KisUI.Snow, KisUI.IceShadow, KisUI.Navy,
                               () => OpenModal(howToPanel), 36f);
        KisUI.Place((RectTransform)how.transform, KisUI.TopLeft, 150f, 643f + shift, 273f, 72f);
        var set = KisUI.Button(menuRoot, "Ayarlar", "Ayarlar", 28, KisUI.Snow, KisUI.IceShadow, KisUI.Navy,
                               () => OpenModal(settingsPanel), 36f);
        KisUI.Place((RectTransform)set.transform, KisUI.TopLeft, 437f, 643f + shift, 273f, 72f);

        // AI VS: tek başına, 3 yapay zekâ rakibe karşı
        var ai = KisUI.Button(menuRoot, "AIVS", "AI VS", 36, KisUI.Pine, KisUI.Hex("1F4A36"), Color.white,
                              () => { if (launcher && !launcher.Busy) AiMode.Begin(launcher); });
        KisUI.Place((RectTransform)ai.transform, KisUI.TopLeft, 150f, 731f + shift, 560f, 80f);
        KisUI.SnowCap(ai, 52f);
        var aiSub = KisUI.Label(menuRoot, "AIVSAlt", "3 yapay zekâya karşı", 22, KisUI.Navy, TextAnchor.MiddleLeft);
        KisUI.Place(aiSub.rectTransform, KisUI.TopLeft, 724f, 755f + shift, 320f, 34f);

        menuStatus = KisUI.Paragraph(menuRoot, "Durum", "", 24, KisUI.BerryDark);
        KisUI.Place(menuStatus.rectTransform, KisUI.TopLeft, 156f, 826f + shift, 640f, 90f);

        var studio = KisUI.Label(menuRoot, "Studyo", "ZIRVE GAMES", 30, KisUI.Navy, TextAnchor.LowerRight);
        KisUI.Place(studio.rectTransform, KisUI.BottomRight, 40f, 26f, 400f, 40f);
        KisUI.Drop(studio, KisUI.A(Color.white, 0.7f), 0f, -3f);
    }

    void SaveNick(string value)
    {
        string n = SnowballNetwork.CleanNick(value);
        PlayerPrefs.SetString(SnowballNetwork.NickKey, n);
        PlayerPrefs.Save();
        var me = LocalNet();
        if (me) me.SetNick(n);
    }

    void UpdateMenu()
    {
        bool busy = launcher && launcher.Busy;
        hostButton.interactable = !busy;
        joinButton.interactable = !busy && codeField.text.Trim().Length > 0;
        menuStatus.text = launcher ? launcher.Status : "";
        if (settingsPanel.gameObject.activeSelf && launcher)
            ipInfo.text = "Bu bilgisayarın IP'si: " + (launcher.LocalIp.Length > 0 ? launcher.LocalIp : "bulunamadı") +
                          "   •   port " + launcher.PortText;
        if (fullscreenText) fullscreenText.text = Screen.fullScreen ? "Pencereye geç" : "Tam ekran";
        if (resolutionText && settingsPanel.gameObject.activeSelf)
            resolutionText.text = "Çözünürlük: " + Screen.width + " × " + Screen.height;
    }

    // ---------------- Çözünürlük ----------------
    Text resolutionText;
    const string ResKey = "kartopu_cozunurluk";

    /// <summary>Ekranın desteklediği çözünürlükler (yineleme yok, küçükten büyüğe).</summary>
    static System.Collections.Generic.List<Vector2Int> Resolutions()
    {
        var list = new System.Collections.Generic.List<Vector2Int>();
        foreach (var r in Screen.resolutions)
        {
            var v = new Vector2Int(r.width, r.height);
            if (v.x >= 800 && !list.Contains(v)) list.Add(v);
        }
        if (list.Count == 0) list.Add(new Vector2Int(Screen.width, Screen.height));
        list.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
        return list;
    }

    void StepResolution(int dir)
    {
        var list = Resolutions();
        int cur = list.IndexOf(new Vector2Int(Screen.width, Screen.height));
        if (cur < 0)
        {   // mevcut boyut listede yoksa en yakınından başla
            cur = 0;
            for (int i = 0; i < list.Count; i++) if (list[i].x <= Screen.width) cur = i;
        }
        var next = list[Mathf.Clamp(cur + dir, 0, list.Count - 1)];
        Screen.SetResolution(next.x, next.y, Screen.fullScreenMode);
        PlayerPrefs.SetString(ResKey, next.x + "x" + next.y);
        PlayerPrefs.Save();
        if (resolutionText) resolutionText.text = "Çözünürlük: " + next.x + " × " + next.y;
    }

    void LoadResolution()
    {
        string s = PlayerPrefs.GetString(ResKey, "");
        var parts = s.Split('x');
        if (parts.Length == 2 && int.TryParse(parts[0], out int w) && int.TryParse(parts[1], out int h) &&
            w >= 800 && h >= 600 && (w != Screen.width || h != Screen.height) && !Application.isEditor)
            Screen.SetResolution(w, h, Screen.fullScreenMode);
    }

    void OnHostClicked()
    {
        if (launcher) launcher.CreateCodeSession();
    }

    void OnJoinClicked()
    {
        string code = codeField.text.Trim();
        if (launcher && code.Length > 0) launcher.JoinCodeSession(code);
    }

    // ---------------- Pencereler ----------------

    void BuildModals()
    {
        var dim = modalRoot.gameObject.AddComponent<Image>();
        dim.color = KisUI.A(KisUI.Navy, 0.45f);
        dim.raycastTarget = true;

        // Nasıl oynanır
        howToPanel = ModalPanel("NasilOynanir", "Nasıl Oynanır", 1180f, 860f);
        var body = KisUI.Paragraph(howToPanel, "Metin",
            "<b>Amaç:</b> Yokuştan aşağı yuvarlan, kar toplayıp büyü, bitişten sonra köyü yık. " +
            "Puan = varış sırası + topun boyu + köyde yıktıkların.\n\n" +
            "<b>Telefonla:</b> lobide QR'ı okut. Sağa-sola eğ → dön, öne eğ → hızlan. " +
            "KAR AT: kar topu fırlat, BUFF: elindeki buff'ı kullan.\n" +
            "<b>Klavyeyle:</b> W/S gaz-fren, A/D dön, Space kar at, Q buff, R lobide sıfırla.\n\n" +
            "<b>Yutma:</b> Çok büyüksen küçük rakibe çarpıp onu yutarsın, karını emersin. " +
            "Yutulursan telefonu salla (ya da KAR AT'a art arda bas) ve kurtul!\n" +
            "<b>Tüneller:</b> Alçak tünele büyük top sığmaz; büyüyünce üst yoldan gitmek zorundasın.\n" +
            "<b>Buz duvarları:</b> Büyük top kırıp geçer, küçük top seker; aradaki boşluklardan dolan.\n\n" +
            "<b>İpuçları:</b> Kar yığınları seni hızla büyütür. Kar atmak topunu biraz küçültür. " +
            "Engellere çarpınca küçülür ve yavaşlarsın; büyükken küçük engelleri ezip geçersin. " +
            "Buz kaygandır, çamur küçültür.",
            28, KisUI.Navy);
        // Metin ne kadar uzarsa uzasın kutudan taşmasın: sığana kadar küçülür
        body.resizeTextForBestFit = true;
        body.resizeTextMinSize = 16;
        body.resizeTextMaxSize = 28;
        body.verticalOverflow = VerticalWrapMode.Truncate;
        KisUI.Place(body.rectTransform, KisUI.TopLeft, 60f, 125f, 1060f, 690f);

        // Ayarlar
        settingsPanel = ModalPanel("Ayarlar", "Ayarlar", 980f, 760f);
        // Kayıtlı efekt sesini kaydırıcıyı kurmadan ÖNCE yükle (yoksa kaydırıcı yanlış değerde başlıyordu)
        float savedSfx = PlayerPrefs.GetFloat("kartopu_ses", -1f);
        if (savedSfx >= 0f) SoundBank.MasterVolume = savedSfx;
        float y = 140f;
        SettingRow(settingsPanel, "Ses efektleri", y, SoundBank.MasterVolume, v =>
        {
            SoundBank.MasterVolume = v;
            PlayerPrefs.SetFloat("kartopu_ses", v);
        });
        y += 90f;
        SettingRow(settingsPanel, "Müzik", y, MusicPlayer.Volume, v => MusicPlayer.Volume = v);
        y += 100f;
        var fs = KisUI.Button(settingsPanel, "TamEkran", "Tam ekran", 28, KisUI.Snow, KisUI.IceShadow, KisUI.Navy,
                              () => Screen.fullScreen = !Screen.fullScreen, 34f);
        KisUI.Place((RectTransform)fs.transform, KisUI.TopLeft, 60f, y, 300f, 68f);
        fullscreenText = KisUI.ButtonText(fs);

        // Çözünürlük: ◀ 1920 × 1080 ▶
        var resPrev = KisUI.Button(settingsPanel, "CozunurlukGeri", "◀", 30, KisUI.Snow, KisUI.IceShadow, KisUI.Navy,
                                   () => StepResolution(-1), 30f);
        KisUI.Place((RectTransform)resPrev.transform, KisUI.TopLeft, 390f, y, 72f, 68f);
        var resBg = KisUI.Panel(settingsPanel, "Cozunurluk", KisUI.Hex("E3ECF8"), 30f);
        KisUI.Place(resBg.rectTransform, KisUI.TopLeft, 474f, y, 362f, 68f);
        resolutionText = KisUI.Label(resBg.transform, "Yazi", "", 28, KisUI.Navy, TextAnchor.MiddleCenter);
        KisUI.Stretch(resolutionText.rectTransform);
        var resNext = KisUI.Button(settingsPanel, "CozunurlukIleri", "▶", 30, KisUI.Snow, KisUI.IceShadow, KisUI.Navy,
                                   () => StepResolution(+1), 30f);
        KisUI.Place((RectTransform)resNext.transform, KisUI.TopLeft, 848f, y, 72f, 68f);
        LoadResolution();

        y += 120f;
        var ipTitle = KisUI.Label(settingsPanel, "IPBaslik", "Aynı ağda IP ile oyna (yedek yol)", 30, KisUI.Navy, TextAnchor.MiddleLeft);
        KisUI.Place(ipTitle.rectTransform, KisUI.TopLeft, 60f, y, 860f, 44f);
        y += 58f;
        ipField = KisUI.Input(settingsPanel, "IP", "Host'un IP adresi", 28, 40);
        KisUI.Place((RectTransform)ipField.transform, KisUI.TopLeft, 60f, y, 380f, 72f);
        ipField.text = launcher ? launcher.address : "127.0.0.1";
        var ipJoin = KisUI.Button(settingsPanel, "IPKatil", "IP ile katıl", 28, KisUI.Navy, KisUI.Hex("121C35"), Color.white, () =>
        {
            if (!launcher) return;
            CloseModals();
            launcher.StartClient(ipField.text);
        }, 36f);
        KisUI.Place((RectTransform)ipJoin.transform, KisUI.TopLeft, 456f, y, 220f, 72f);
        var ipHost = KisUI.Button(settingsPanel, "IPHost", "Host ol", 28, KisUI.Pine, KisUI.Hex("1F4A36"), Color.white, () =>
        {
            if (!launcher) return;
            CloseModals();
            launcher.StartHost();
        }, 36f);
        KisUI.Place((RectTransform)ipHost.transform, KisUI.TopLeft, 692f, y, 228f, 72f);
        y += 92f;
        ipInfo = KisUI.Label(settingsPanel, "IPBilgi", "", 22, KisUI.Muted, TextAnchor.MiddleLeft, false);
        KisUI.Place(ipInfo.rectTransform, KisUI.TopLeft, 60f, y, 860f, 34f);

        float saved = PlayerPrefs.GetFloat("kartopu_ses", -1f);
        if (saved >= 0f) SoundBank.MasterVolume = saved;
        BuildPause();
        howToPanel.gameObject.SetActive(false);
        settingsPanel.gameObject.SetActive(false);
    }

    // ---------------- Oyun içi ESC menüsü ----------------
    RectTransform pausePanel;
    Button pauseLobbyButton;
    Text pauseNote;

    void BuildPause()
    {
        pausePanel = ModalPanel("Duraklat", "Menü", 640f, 640f);
        float y = 140f;
        var resume = KisUI.Button(pausePanel, "Devam", "Devam et", 32, KisUI.Berry, KisUI.BerryDark, Color.white, CloseModals, 40f);
        KisUI.Place((RectTransform)resume.transform, KisUI.TopCenter, 0f, y, 480f, 80f);
        y += 100f;
        var set = KisUI.Button(pausePanel, "PAyarlar", "Ayarlar", 30, KisUI.Snow, KisUI.IceShadow, KisUI.Navy,
                               () => OpenModal(settingsPanel), 40f);
        KisUI.Place((RectTransform)set.transform, KisUI.TopCenter, 0f, y, 480f, 76f);
        y += 96f;
        pauseLobbyButton = KisUI.Button(pausePanel, "PLobi", "Herkesi lobiye döndür", 28, KisUI.Snow, KisUI.IceShadow, KisUI.Navy, () =>
        {
            var race = RaceManager.Instance;
            if (race && IsHost) race.ServerBackToLobby();
            CloseModals();
        }, 40f);
        KisUI.Place((RectTransform)pauseLobbyButton.transform, KisUI.TopCenter, 0f, y, 480f, 76f);
        y += 96f;
        var leave = KisUI.Button(pausePanel, "PCik", "Odadan çık (ana menü)", 28, KisUI.Navy, KisUI.Hex("121C35"), Color.white, () =>
        {
            CloseModals();
            OnLeaveClicked();
        }, 40f);
        KisUI.Place((RectTransform)leave.transform, KisUI.TopCenter, 0f, y, 480f, 76f);
        y += 92f;
        pauseNote = KisUI.Label(pausePanel, "Not", "", 22, KisUI.Muted, TextAnchor.MiddleCenter, false);
        KisUI.Place(pauseNote.rectTransform, KisUI.TopCenter, 0f, y, 560f, 60f);
        pausePanel.gameObject.SetActive(false);
    }

    void OpenPause()
    {
        bool host = IsHost && RaceManager.Instance && RaceManager.Instance.IsSpawned;
        pauseLobbyButton.gameObject.SetActive(host);
        pauseNote.text = host ? "Oyun arka planda devam ediyor."
                              : "Herkesi lobiye sadece host döndürebilir.\nOyun arka planda devam ediyor.";
        OpenModal(pausePanel);
    }

    RectTransform ModalPanel(string name, string title, float w, float h)
    {
        var p = KisUI.Panel(modalRoot, name, KisUI.Snow, 44f);
        p.raycastTarget = true;
        KisUI.Place(p.rectTransform, KisUI.Center, 0f, 0f, w, h);
        KisUI.Lip(p, KisUI.IceShadow, 10f);
        var t = KisUI.Label(p.transform, "Baslik", title, 64, KisUI.Navy, TextAnchor.MiddleLeft);
        KisUI.Place(t.rectTransform, KisUI.TopLeft, 60f, 30f, 700f, 80f);
        var close = KisUI.Button(p.transform, "Kapat", "×", 46, KisUI.Ice, KisUI.IceShadow, KisUI.Navy, CloseModals, 36f);
        KisUI.Place((RectTransform)close.transform, KisUI.TopRight, 36f, 36f, 72f, 72f);
        return p.rectTransform;
    }

    void SettingRow(RectTransform parent, string label, float y, float value, UnityEngine.Events.UnityAction<float> onChange)
    {
        var l = KisUI.Label(parent, label, label, 30, KisUI.Navy, TextAnchor.MiddleLeft);
        KisUI.Place(l.rectTransform, KisUI.TopLeft, 60f, y, 300f, 60f);
        var s = KisUI.Slider(parent, label + "_Ayar", value, onChange);
        KisUI.Place((RectTransform)s.transform, KisUI.TopLeft, 360f, y + 8f, 560f, 44f);
    }

    void OpenModal(RectTransform panel)
    {
        modalRoot.gameObject.SetActive(true);
        howToPanel.gameObject.SetActive(panel == howToPanel);
        settingsPanel.gameObject.SetActive(panel == settingsPanel);
        if (pausePanel) pausePanel.gameObject.SetActive(panel == pausePanel);
        // Oyundayken (ESC menüsünden) "IP ile katıl / Host ol" bölümünü gizle: oyun sırasında basılırsa bağlantı bozulur.
        var nm = Unity.Netcode.NetworkManager.Singleton;
        bool online = nm && (nm.IsClient || nm.IsServer);
        foreach (var n in new[] { "IPBaslik", "IP", "IPKatil", "IPHost", "IPBilgi" })
        {
            var t = settingsPanel.Find(n);
            if (t) t.gameObject.SetActive(!online);
        }
    }

    void CloseModals()
    {
        if (modalRoot) modalRoot.gameObject.SetActive(false);
    }
}
