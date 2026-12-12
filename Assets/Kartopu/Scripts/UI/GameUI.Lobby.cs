using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Lobi: oda kodu, dört oyuncu kartı (3B kartopu portresi, telefon/QR, hazır), başlat.</summary>
public partial class GameUI
{
    class Card
    {
        public RectTransform root, full, empty, qrBox;
        public Image strip;
        public RawImage portrait, qr;
        public Image tagBg, phoneBg, readyBg;
        public Text tag, name, accessory, phone, ready, qrCode;
    }

    readonly Card[] cards = new Card[4];
    Text lobbyCount, lobbyCode, lobbyCodeTitle, lobbyStatus, startHint;
    Button copyButton, readyButton, startButton, roamButton;
    Text readyButtonText;
    RectTransform codePill;

    void BuildLobby()
    {
        Backdrop(lobbyRoot, "UI/LobiArka", KisUI.Ice);
        var flakes = KisUI.Node(lobbyRoot, "KarTaneleri");
        KisUI.Stretch(flakes);
        flakes.gameObject.AddComponent<UIFlakes>().count = 26;

        // Arka plan tüm ekranı kaplar; geri kalan her şey 1920x1080'lik sabit bir çerçevede durur ve
        // ekrana orantılı sığar. Böylece 16:9, 16:10, 1366x768 vb. her ekranda düğmeler aynı yerde olur.
        var fullRoot = lobbyRoot;
        lobbyRoot = UIFitFrame.Create(fullRoot);

        // Üst şerit
        var back = KisUI.Button(lobbyRoot, "Geri", "←", 40, KisUI.Snow, KisUI.IceShadow, KisUI.Navy, OnLeaveClicked, 36f);
        KisUI.Place((RectTransform)back.transform, KisUI.TopLeft, 100f, 64f, 72f, 72f);
        var title = KisUI.Label(lobbyRoot, "Baslik", "Lobi", 84, KisUI.Navy, TextAnchor.MiddleLeft);
        KisUI.Place(title.rectTransform, KisUI.TopLeft, 200f, 46f, 260f, 110f);
        lobbyCount = KisUI.Label(lobbyRoot, "Sayi", "0 / 4 oyuncu", 28, KisUI.Hex("3F5582"), TextAnchor.MiddleLeft);
        KisUI.Place(lobbyCount.rectTransform, KisUI.TopLeft, 400f, 72f, 300f, 60f);

        var pill = KisUI.Panel(lobbyRoot, "KodKutusu", KisUI.Snow, 50f);
        codePill = pill.rectTransform;
        KisUI.Place(codePill, KisUI.TopRight, 100f, 50f, 560f, 100f);
        KisUI.Lip(pill, KisUI.IceShadow, 6f);
        lobbyCodeTitle = KisUI.Label(pill.transform, "KodBaslik", "ODA KODU", 18, KisUI.Muted, TextAnchor.MiddleLeft);
        KisUI.Place(lobbyCodeTitle.rectTransform, KisUI.TopLeft, 40f, 12f, 300f, 26f);
        lobbyCode = KisUI.Label(pill.transform, "Kod", "------", 46, KisUI.Navy, TextAnchor.MiddleLeft);
        KisUI.Place(lobbyCode.rectTransform, KisUI.TopLeft, 38f, 36f, 330f, 56f);
        copyButton = KisUI.Button(pill.transform, "Kopyala", "Kopyala", 26, KisUI.Navy, KisUI.Hex("121C35"), Color.white, () =>
        {
            if (!launcher) return;
            GUIUtility.systemCopyBuffer = launcher.SessionCode.Length > 0 ? launcher.SessionCode : launcher.LocalIp;
            Toast("Kopyalandı! Arkadaşlarına gönder.", KisUI.Pine);
        }, 32f);
        KisUI.Place((RectTransform)copyButton.transform, KisUI.TopRight, 18f, 18f, 170f, 64f);

        // Kartlar
        float w = (1720f - 3 * 36f) / 4f;
        for (int i = 0; i < 4; i++) cards[i] = BuildCard(i, 100f + i * (w + 36f), w);

        // Alt şerit
        var tip = KisUI.Panel(lobbyRoot, "Ipucu", KisUI.Snow, 32f);
        KisUI.Place(tip.rectTransform, KisUI.BottomLeft, 100f, 62f, 760f, 72f);
        KisUI.Lip(tip, KisUI.Hex("C3D5EE"), 5f);
        var tipText = KisUI.Label(tip.transform, "Yazi",
            "İpucu: telefonu sağa-sola eğ, dön. Öne eğ, hızlan. Kar atmak topunu küçültür!", 22, KisUI.Navy, TextAnchor.MiddleCenter, false);
        KisUI.Stretch(tipText.rectTransform).offsetMin = new Vector2(16f, 2f);

        roamButton = KisUI.Button(lobbyRoot, "PistteGez", "Pistte gez", 28, KisUI.Snow, KisUI.IceShadow, KisUI.Navy,
                                  () => lobbyCollapsed = true, 40f);
        KisUI.Place((RectTransform)roamButton.transform, KisUI.BottomRight, 760f, 60f, 230f, 84f);
        readyButton = KisUI.Button(lobbyRoot, "Hazirim", "Hazırım", 32, KisUI.Snow, KisUI.IceShadow, KisUI.Navy, () =>
        {
            var me = LocalNet();
            if (me) me.SetReady(!me.Ready);
        }, 42f);
        KisUI.Place((RectTransform)readyButton.transform, KisUI.BottomRight, 500f, 60f, 240f, 84f);
        readyButtonText = KisUI.ButtonText(readyButton);
        startButton = KisUI.Button(lobbyRoot, "Baslat", "▶  Yarışı Başlat", 34, KisUI.Berry, KisUI.BerryDark, Color.white, () =>
        {
            var race = RaceManager.Instance;
            if (!race || !IsHost) return;
            if (!EveryoneReady(out int r, out int n))
            {
                lobbyStatus.text = $"Herkes hazır olmadan yarış başlamaz ({r}/{n} hazır)";
                return;
            }
            race.ServerStartRace();
        }, 42f);
        KisUI.Place((RectTransform)startButton.transform, KisUI.BottomRight, 100f, 60f, 380f, 84f);
        KisUI.SnowCap(startButton, 54f);
        startHint = KisUI.Label(lobbyRoot, "BaslatIpucu", "Host yarışı başlatacak", 26, KisUI.Hex("3F5582"), TextAnchor.MiddleCenter);
        KisUI.Place(startHint.rectTransform, KisUI.BottomRight, 100f, 60f, 380f, 84f);

        lobbyStatus = KisUI.Label(lobbyRoot, "Durum", "", 30, KisUI.Navy, TextAnchor.MiddleCenter);
        KisUI.Place(lobbyStatus.rectTransform, KisUI.TopCenter, 0f, 160f, 1400f, 44f);

        startButtonText = KisUI.ButtonText(startButton);
        lobbyRoot = fullRoot;
    }

    Text startButtonText;

    /// <summary>Lobideki herkes "Hazırım" dedi mi? (host dahil; en az 1 oyuncu)</summary>
    static bool EveryoneReady(out int ready, out int count)
    {
        ready = 0; count = 0;
        foreach (var p in SnowballNetwork.All)
            if (p && p.Slot >= 0) { count++; if (p.Ready) ready++; }
        return count > 0 && ready == count;
    }

    Card BuildCard(int slot, float x, float w)
    {
        var c = new Card();
        var bg = KisUI.Panel(lobbyRoot, "Kart_P" + (slot + 1), KisUI.Snow, 40f);
        c.root = bg.rectTransform;
        KisUI.Place(c.root, KisUI.TopLeft, x, 214f, w, 560f);
        KisUI.Lip(bg, KisUI.Hex("B5C9E6"), 10f);
        c.strip = KisUI.Panel(c.root, "Serit", KisUI.PlayerColor(slot), 8f);
        KisUI.Place(c.strip.rectTransform, KisUI.TopCenter, 0f, 0f, w - 60f, 14f);

        // Dolu kart
        c.full = KisUI.Node(c.root, "Dolu");
        KisUI.Stretch(c.full);
        var pr = KisUI.Node(c.full, "Portre");
        KisUI.Place(pr, KisUI.TopCenter, 0f, 22f, 300f, 338f);
        c.portrait = pr.gameObject.AddComponent<RawImage>();
        c.portrait.raycastTarget = false;

        c.qrBox = KisUI.Node(c.full, "QR");
        KisUI.Place(c.qrBox, KisUI.TopCenter, 0f, 30f, 290f, 320f);
        var qrBg = KisUI.Panel(c.qrBox, "Zemin", Color.white, 24f);
        KisUI.Place(qrBg.rectTransform, KisUI.TopCenter, 0f, 0f, 250f, 250f);
        var qrImg = KisUI.Node(qrBg.transform, "Kod");
        KisUI.Stretch(qrImg, 14f);
        c.qr = qrImg.gameObject.AddComponent<RawImage>();
        c.qr.raycastTarget = false;
        c.qrCode = KisUI.Label(c.qrBox, "Yazi", "Telefonla okut", 24, KisUI.Navy, TextAnchor.MiddleCenter);
        KisUI.Place(c.qrCode.rectTransform, KisUI.TopCenter, 0f, 262f, 290f, 50f);

        c.tagBg = KisUI.Chip(c.full, "Rozet", "P" + (slot + 1), 26, KisUI.PlayerColor(slot), KisUI.Navy, out c.tag);
        c.name = KisUI.Label(c.full, "Ad", "Oyuncu", 32, KisUI.Navy, TextAnchor.MiddleLeft);
        c.accessory = KisUI.Label(c.full, "Aksesuar", AccessoryName(slot), 21, KisUI.Muted, TextAnchor.MiddleCenter);
        KisUI.Place(c.accessory.rectTransform, KisUI.TopCenter, 0f, 404f, w - 40f, 30f);

        c.phoneBg = KisUI.Panel(c.full, "Telefon", KisUI.OkayBg, 24f);
        KisUI.Place(c.phoneBg.rectTransform, KisUI.BottomCenter, 0f, 86f, w - 52f, 48f);
        c.phone = KisUI.Label(c.phoneBg.transform, "Yazi", "Telefon bağlı", 21, KisUI.Navy, TextAnchor.MiddleCenter);
        KisUI.Stretch(c.phone.rectTransform).offsetMin = new Vector2(0f, 2f);

        c.readyBg = KisUI.Panel(c.full, "Hazir", KisUI.Okay, 28f);
        KisUI.Place(c.readyBg.rectTransform, KisUI.BottomCenter, 0f, 22f, w - 52f, 56f);
        c.ready = KisUI.Label(c.readyBg.transform, "Yazi", "Hazır", 28, KisUI.Hex("14361C"), TextAnchor.MiddleCenter);
        KisUI.Stretch(c.ready.rectTransform).offsetMin = new Vector2(0f, 2f);

        // Boş kart
        c.empty = KisUI.Node(c.root, "Bos");
        KisUI.Stretch(c.empty, 26f);
        var dash = KisUI.Panel(c.empty, "Cerceve", KisUI.A(KisUI.Ice, 0.55f), 30f);
        KisUI.Stretch(dash.rectTransform);
        var plus = KisUI.Disc(c.empty, "Arti", KisUI.A(KisUI.IceShadow, 0.5f));
        KisUI.Place(plus.rectTransform, KisUI.Center, 0f, -60f, 96f, 96f);
        var plusText = KisUI.Label(plus.transform, "Yazi", "+", 64, KisUI.Snow, TextAnchor.MiddleCenter);
        KisUI.Stretch(plusText.rectTransform).offsetMin = new Vector2(0f, 4f);
        var wait = KisUI.Label(c.empty, "Bekleniyor", "Oyuncu bekleniyor", 30, KisUI.Muted, TextAnchor.MiddleCenter);
        KisUI.Place(wait.rectTransform, KisUI.Center, 0f, 30f, w - 60f, 44f);
        var hint = KisUI.Paragraph(c.empty, "Ipucu", "Oda kodunu arkadaşına gönder", 21, KisUI.Muted);
        hint.alignment = TextAnchor.UpperCenter;
        KisUI.Place(hint.rectTransform, KisUI.Center, 0f, 92f, w - 90f, 60f);
        return c;
    }

    void UpdateLobby()
    {
        var nm = NetworkManager.Singleton;
        bool connected = nm && (nm.IsServer || nm.IsConnectedClient);
        int count = 0;
        int readyCount = 0;
        foreach (var p in SnowballNetwork.All)
            if (p && p.Slot >= 0) { count++; if (p.Ready) readyCount++; }
        lobbyCount.text = count + " / " + PlayerSlots.Max + " oyuncu";

        string code = launcher ? launcher.SessionCode : "";
        if (code.Length > 0)
        {
            lobbyCodeTitle.text = "ODA KODU";
            lobbyCode.text = code;
        }
        else
        {
            lobbyCodeTitle.text = "IP ADRESİ";
            lobbyCode.text = IsHost && launcher ? launcher.LocalIp : "—";
        }
        copyButton.gameObject.SetActive(lobbyCode.text.Length > 1);

        lobbyStatus.text = connected ? "" : launcher && launcher.Status.Length > 0 ? launcher.Status : "Bağlanılıyor...";

        var stage = ShowcaseStage.Instance;
        var phone = PhoneLink.Instance;
        for (int s = 0; s < 4; s++)
        {
            var c = cards[s];
            var p = PlayerInSlot(s);
            bool has = p != null;
            c.full.gameObject.SetActive(has);
            c.empty.gameObject.SetActive(!has);
            c.strip.color = has ? KisUI.PlayerColor(s) : KisUI.A(KisUI.PlayerColor(s), 0.35f);
            if (!has) continue;

            bool mine = p.IsMine;
            bool host = p.OwnerClientId == NetworkManager.ServerClientId && !p.IsBot;
            string pName = ShortName(p.DisplayName, 12);
            c.name.text = mine ? pName + " (Sen)" : (host ? pName + " · Host" : pName);
            // rozet + ad ortalı satır
            float nameW = c.name.preferredWidth;
            float total = 70f + 12f + nameW;
            KisUI.Place(c.tagBg.rectTransform, KisUI.TopCenter, -total * 0.5f + 35f, 352f, 70f, 42f);
            KisUI.Place(c.name.rectTransform, KisUI.TopCenter, -total * 0.5f + 82f + nameW * 0.5f, 348f, nameW + 4f, 50f);
            c.accessory.text = AccessoryName(s);

            bool showQr = mine && phone && !phone.PhoneConnected && phone.QrTexture;
            c.qrBox.gameObject.SetActive(showQr);
            c.portrait.gameObject.SetActive(!showQr);
            if (showQr)
            {
                c.qr.texture = phone.QrTexture;
                c.qrCode.text = "Telefonla okut  •  " + phone.Code;
            }
            else if (stage) c.portrait.texture = stage.Portrait(s);

            bool phoneOn = mine ? phone && phone.PhoneConnected : p.PhoneOn;
            if (p.IsBot)
            {
                c.phoneBg.color = KisUI.OkayBg;
                c.phone.text = "Yapay zekâ";
            }
            else if (phoneOn)
            {
                c.phoneBg.color = KisUI.OkayBg;
                c.phone.text = "Telefon bağlı";
            }
            else if (mine && phone && !phone.PhoneConnected && !phone.QrTexture)
            {
                c.phoneBg.color = KisUI.IceLight;
                string line = phone.StatusLine;
                c.phone.text = line.Length > 0 && line.Length < 34 ? line : "Kumanda hazırlanıyor...";
            }
            else
            {
                c.phoneBg.color = KisUI.IceLight;
                c.phone.text = mine && showQr ? "QR'ı okut ya da klavye" : "Klavye";
            }

            c.readyBg.color = p.Ready ? KisUI.Okay : KisUI.Hex("E3ECF8");
            c.ready.color = p.Ready ? KisUI.Hex("14361C") : KisUI.Hex("3F5582");
            c.ready.text = p.Ready ? "Hazır" : "Bekliyor";
        }

        var me = LocalNet();
        readyButton.gameObject.SetActive(me);
        roamButton.gameObject.SetActive(me);
        if (me)
        {
            readyButtonText.text = me.Ready ? "Hazırım!" : "Hazırım";
            readyButton.GetComponent<Image>().color = me.Ready ? KisUI.Okay : KisUI.Snow;
        }
        bool host2 = IsHost && RaceManager.Instance && RaceManager.Instance.IsSpawned;
        startButton.gameObject.SetActive(host2);
        bool allReady = count > 0 && readyCount == count;
        if (host2)
        {
            startButton.interactable = allReady;
            if (startButtonText) startButtonText.text = allReady ? "▶  Yarışı Başlat" : $"Hazır bekleniyor {readyCount}/{count}";
        }
        startHint.gameObject.SetActive(!host2 && connected);
        startHint.text = allReady ? "Herkes hazır! Host başlatacak" : $"Herkes hazır olunca başlar ({readyCount}/{count})";
    }

    void OnLeaveClicked()
    {
        if (launcher) launcher.Leave();
        else if (NetworkManager.Singleton) NetworkManager.Singleton.Shutdown();
    }

    // ---------------- Pistte gezerken küçük lobi şeridi ----------------

    Text compactText;

    void BuildCompact()
    {
        var bar = KisUI.Panel(compactRoot, "Serit", KisUI.A(KisUI.Snow, 0.94f), 36f);
        KisUI.Place(bar.rectTransform, KisUI.TopCenter, 0f, 150f, 860f, 72f);
        KisUI.Lip(bar, KisUI.A(KisUI.Navy, 0.18f), 6f);
        compactText = KisUI.Label(bar.transform, "Yazi", "LOBİ", 26, KisUI.Navy, TextAnchor.MiddleLeft);
        KisUI.Place(compactText.rectTransform, KisUI.TopLeft, 30f, 0f, 520f, 72f);
        var open = KisUI.Button(bar.transform, "Ac", "Lobiyi aç", 26, KisUI.Navy, KisUI.Hex("121C35"), Color.white,
                                () => lobbyCollapsed = false, 28f);
        KisUI.Place((RectTransform)open.transform, KisUI.TopRight, 12f, 10f, 200f, 52f);
    }

    void UpdateCompact()
    {
        int count = 0;
        foreach (var p in SnowballNetwork.All) if (p && p.Slot >= 0) count++;
        string code = launcher ? launcher.SessionCode : "";
        compactText.text = "LOBİ  •  " + count + "/4" + (code.Length > 0 ? "  •  Kod: " + code : "") + "  •  R: başa dön";
    }
}
