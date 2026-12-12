using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Yarış ekranı: sıra/süre, pist ilerlemesi, boyut, buff, kar atma, geri sayım, bildirimler, isim etiketleri.</summary>
public partial class GameUI
{
    static readonly string[] TierNames = { "Küçük", "Orta", "Büyük", "Dev" };
    static readonly Color[] TierColors = { KisUI.Hex("FF8A7A"), KisUI.Hex("7FB6FF"), KisUI.Hex("59D966"), KisUI.Hex("B58CFF") };
    static readonly Color[] TierText = { KisUI.Hex("5A1E17"), KisUI.Hex("163663"), KisUI.Hex("14361C"), KisUI.Hex("2E1A5C") };
    static readonly string[] BuffLetters = { "", "F", "S", "Z", "T", "G", "M", "Ç" };
    static readonly string[] BuffHints =
    {
        "", "3 sn boyunca 2 kat hızlı büyü", "5 sn sınırsız kar at", "bir sonraki darbeyi emer", "kısa süre çok hızlı",
        "öndekine kendiliğinden gider", "arkana kaygan mayın bırak", "birinciye çığ yolla"
    };

    // Sol üst
    Text rankBig, rankTotal, timeText;
    readonly Image[] standDots = new Image[4];
    readonly Text[] standText = new Text[4];
    // Üst orta
    RectTransform barRt;
    Image barFill;
    readonly Image[] barDots = new Image[4];
    Image deadlineBg;
    Text deadlineText;
    // Sağ üst
    Text sizeValue, sizePoints, tierChipText;
    Image tierChip;
    readonly Image[] tierFill = new Image[4];
    readonly Text[] tierLabels = new Text[4];
    // Alt
    Image buffIcon, buffRing;
    Text buffLetter, buffName, buffHint;
    RectTransform buffPill;
    Image throwFill;
    Text throwLabel, throwKey, hudPhone;
    Image hudPhoneBg;
    // Orta
    Text bigText, subText, villageText, spectateText, spectateHint;
    float bigSince = -10f, villageSince = -10f;
    string bigShown = "";
    int lastVillage, shownRank;
    float finishShownUntil;
    BuffType lastHeld;
    bool lastSlowed;
    bool deadlineToasted, lastConsumed;
    // İsim etiketleri
    readonly Text[] nameTags = new Text[4];

    void BuildHud()
    {
        // ---- Sol üst: sıra + süre + mini sıralama
        var tl = HudPanel("Sira", KisUI.TopLeft, 40f, 40f, 480f, 196f);
        rankBig = KisUI.Label(tl, "Sira", "1.", 112, KisUI.Berry, TextAnchor.MiddleRight);
        KisUI.Place(rankBig.rectTransform, KisUI.TopLeft, 10f, 26f, 150f, 120f);
        rankTotal = KisUI.Label(tl, "Toplam", "/4", 40, KisUI.Muted, TextAnchor.MiddleLeft);
        KisUI.Place(rankTotal.rectTransform, KisUI.TopLeft, 164f, 66f, 70f, 60f);
        timeText = KisUI.Label(tl, "Sure", "00:00.0", 40, KisUI.Navy, TextAnchor.MiddleLeft);
        KisUI.Place(timeText.rectTransform, KisUI.TopLeft, 250f, 18f, 220f, 50f);
        for (int i = 0; i < 4; i++)
        {
            standDots[i] = KisUI.Disc(tl, "Nokta" + i, Color.white);
            KisUI.Place(standDots[i].rectTransform, KisUI.TopLeft, 252f, 82f + i * 26f, 16f, 16f);
            standText[i] = KisUI.Label(tl, "Satir" + i, "", 20, KisUI.Navy, TextAnchor.MiddleLeft);
            KisUI.Place(standText[i].rectTransform, KisUI.TopLeft, 276f, 76f + i * 26f, 200f, 28f);
        }

        // ---- Üst orta: pist ilerlemesi
        var tc = HudPanel("Ilerleme", KisUI.TopCenter, 0f, 40f, 800f, 78f);
        var rail = KisUI.Panel(tc, "Ray", KisUI.IceLine, 4f);
        KisUI.Place(rail.rectTransform, KisUI.TopLeft, 34f, 34f, 690f, 10f);
        barRt = rail.rectTransform;
        barFill = KisUI.Panel(rail.transform, "Dolgu", KisUI.IceShadow, 4f);
        barFill.rectTransform.anchorMin = Vector2.zero;
        barFill.rectTransform.anchorMax = new Vector2(0.3f, 1f);
        barFill.rectTransform.offsetMin = barFill.rectTransform.offsetMax = Vector2.zero;
        var flag = KisUI.Panel(tc, "Bayrak", KisUI.Navy, 6f);
        KisUI.Place(flag.rectTransform, KisUI.TopLeft, 732f, 22f, 34f, 34f);
        var flagText = KisUI.Label(flag.transform, "B", "▶", 18, Color.white, TextAnchor.MiddleCenter);
        KisUI.Stretch(flagText.rectTransform);
        for (int i = 3; i >= 0; i--)
        {
            barDots[i] = KisUI.Disc(rail.transform, "Oyuncu" + i, KisUI.PlayerColor(i));
            barDots[i].rectTransform.anchorMin = barDots[i].rectTransform.anchorMax = new Vector2(0f, 0.5f);
            barDots[i].rectTransform.sizeDelta = new Vector2(30f, 30f);
            var ring = barDots[i].gameObject.AddComponent<Outline>();
            ring.effectColor = Color.white;
            ring.effectDistance = new Vector2(3f, -3f);
        }
        deadlineBg = KisUI.Panel(hudRoot, "SureDoluyor", KisUI.Berry, 26f);
        KisUI.Place(deadlineBg.rectTransform, KisUI.TopCenter, 0f, 132f, 420f, 56f);
        deadlineText = KisUI.Label(deadlineBg.transform, "Yazi", "", 28, Color.white, TextAnchor.MiddleCenter);
        KisUI.Stretch(deadlineText.rectTransform).offsetMin = new Vector2(0f, 2f);

        // ---- Sağ üst: boyut
        var tr = HudPanel("Boyut", KisUI.TopRight, 40f, 40f, 420f, 196f);
        var sizeTitle = KisUI.Label(tr, "Baslik", "BOYUT", 20, KisUI.Muted, TextAnchor.MiddleLeft);
        KisUI.Place(sizeTitle.rectTransform, KisUI.TopLeft, 28f, 18f, 200f, 34f);
        tierChip = KisUI.Chip(tr, "Kademe", "Orta", 24, TierColors[1], TierText[1], out tierChipText);
        KisUI.Place(tierChip.rectTransform, KisUI.TopRight, 26f, 16f, 120f, 38f);
        sizeValue = KisUI.Label(tr, "Deger", "1.00 m", 60, KisUI.Navy, TextAnchor.MiddleLeft);
        KisUI.Place(sizeValue.rectTransform, KisUI.TopLeft, 26f, 50f, 240f, 72f);
        sizePoints = KisUI.Label(tr, "Puan", "+100 puan", 20, KisUI.Pine, TextAnchor.MiddleRight);
        KisUI.Place(sizePoints.rectTransform, KisUI.TopRight, 28f, 74f, 150f, 34f);
        float segW = (364f - 18f) / 4f;
        for (int i = 0; i < 4; i++)
        {
            var seg = KisUI.Panel(tr, "Kademe" + i, KisUI.IceLine, 8f);
            KisUI.Place(seg.rectTransform, KisUI.TopLeft, 28f + i * (segW + 6f), 128f, segW, 16f);
            tierFill[i] = KisUI.Panel(seg.transform, "Dolgu", TierColors[i], 8f);
            tierFill[i].rectTransform.anchorMin = Vector2.zero;
            tierFill[i].rectTransform.anchorMax = new Vector2(1f, 1f);
            tierFill[i].rectTransform.offsetMin = tierFill[i].rectTransform.offsetMax = Vector2.zero;
            tierLabels[i] = KisUI.Label(tr, "Ad" + i, TierNames[i], 16, KisUI.Muted, TextAnchor.MiddleCenter);
            KisUI.Place(tierLabels[i].rectTransform, KisUI.TopLeft, 28f + i * (segW + 6f), 150f, segW, 26f);
        }

        // ---- Alt orta: buff yuvası
        var bp = HudPanel("Buff", KisUI.BottomCenter, 0f, 44f, 460f, 128f, 64f);
        buffPill = (RectTransform)bp;
        buffRing = KisUI.Disc(bp, "Halka", KisUI.Hex("F28C28"), true);
        KisUI.Place(buffRing.rectTransform, KisUI.TopLeft, 16f, 16f, 96f, 96f);
        buffIcon = KisUI.Disc(buffRing.transform, "Ic", KisUI.Hex("FFE3C7"));
        KisUI.Stretch(buffIcon.rectTransform, 6f);
        buffLetter = KisUI.Label(buffIcon.transform, "Harf", "", 48, KisUI.Navy, TextAnchor.MiddleCenter);
        KisUI.Stretch(buffLetter.rectTransform).offsetMin = new Vector2(0f, 4f);
        buffName = KisUI.Label(bp, "Ad", "", 38, KisUI.Navy, TextAnchor.MiddleLeft);
        KisUI.Place(buffName.rectTransform, KisUI.TopLeft, 134f, 18f, 310f, 56f);
        buffHint = KisUI.Label(bp, "Ipucu", "", 19, KisUI.Muted, TextAnchor.MiddleLeft);
        KisUI.Place(buffHint.rectTransform, KisUI.TopLeft, 136f, 70f, 310f, 34f);

        // ---- Sol alt: kar at + telefon
        var throwBg = KisUI.Disc(hudRoot, "KarAt", KisUI.A(KisUI.Snow, 0.92f), true);
        KisUI.Place(throwBg.rectTransform, KisUI.BottomLeft, 40f, 44f, 128f, 128f);
        var ringBg = KisUI.Node(throwBg.transform, "Halka");
        KisUI.Stretch(ringBg, 6f);
        var ringImg = ringBg.gameObject.AddComponent<Image>();
        ringImg.sprite = KisUI.Ring;
        ringImg.color = KisUI.IceLine;
        ringImg.raycastTarget = false;
        var fillRt = KisUI.Node(throwBg.transform, "Dolgu");
        KisUI.Stretch(fillRt, 6f);
        throwFill = fillRt.gameObject.AddComponent<Image>();
        throwFill.sprite = KisUI.Ring;
        throwFill.type = Image.Type.Filled;
        throwFill.fillMethod = Image.FillMethod.Radial360;
        throwFill.fillOrigin = (int)Image.Origin360.Top;
        throwFill.fillClockwise = true;
        throwFill.color = KisUI.Players[1];
        throwFill.raycastTarget = false;
        throwLabel = KisUI.Label(throwBg.transform, "Yazi", "Kar at", 26, KisUI.Navy, TextAnchor.MiddleCenter);
        KisUI.Place(throwLabel.rectTransform, KisUI.Center, 0f, -12f, 120f, 36f);
        throwKey = KisUI.Label(throwBg.transform, "Tus", "Space", 16, KisUI.Muted, TextAnchor.MiddleCenter);
        KisUI.Place(throwKey.rectTransform, KisUI.Center, 0f, 18f, 120f, 24f);

        hudPhoneBg = KisUI.Panel(hudRoot, "Telefon", KisUI.A(KisUI.Snow, 0.92f), 26f);
        KisUI.Place(hudPhoneBg.rectTransform, KisUI.BottomLeft, 186f, 80f, 220f, 52f);
        hudPhone = KisUI.Label(hudPhoneBg.transform, "Yazi", "Telefon bağlı", 20, KisUI.Navy, TextAnchor.MiddleCenter);
        KisUI.Stretch(hudPhone.rectTransform).offsetMin = new Vector2(0f, 2f);

        // ---- Orta yazılar
        bigText = KisUI.Label(hudRoot, "Buyuk", "", 220, Color.white, TextAnchor.MiddleCenter);
        KisUI.Place(bigText.rectTransform, KisUI.Center, 0f, -40f, 1200f, 260f);
        var ol = bigText.gameObject.AddComponent<Outline>();
        ol.effectColor = KisUI.Navy;
        ol.effectDistance = new Vector2(5f, -5f);
        KisUI.Drop(bigText, KisUI.A(KisUI.Navy, 0.5f), 0f, -12f);
        subText = KisUI.Label(hudRoot, "Alt", "", 48, Color.white, TextAnchor.MiddleCenter);
        KisUI.Place(subText.rectTransform, KisUI.Center, 0f, 110f, 1200f, 70f);
        var ol2 = subText.gameObject.AddComponent<Outline>();
        ol2.effectColor = KisUI.Navy;
        ol2.effectDistance = new Vector2(3f, -3f);

        villageText = KisUI.Label(hudRoot, "Koy", "", 54, KisUI.Gold, TextAnchor.MiddleCenter);
        KisUI.Place(villageText.rectTransform, KisUI.TopCenter, 0f, 230f, 900f, 70f);
        var ol3 = villageText.gameObject.AddComponent<Outline>();
        ol3.effectColor = KisUI.Navy;
        ol3.effectDistance = new Vector2(3f, -3f);

        spectateText = KisUI.Label(hudRoot, "Izle", "", 40, Color.white, TextAnchor.MiddleCenter);
        KisUI.Place(spectateText.rectTransform, KisUI.BottomCenter, 0f, 236f, 900f, 54f);
        var ol4 = spectateText.gameObject.AddComponent<Outline>();
        ol4.effectColor = KisUI.Navy;
        ol4.effectDistance = new Vector2(3f, -3f);
        spectateHint = KisUI.Label(hudRoot, "IzleIpucu", "", 22, Color.white, TextAnchor.MiddleCenter);
        KisUI.Place(spectateHint.rectTransform, KisUI.BottomCenter, 0f, 200f, 900f, 34f);
        KisUI.Drop(spectateHint, KisUI.A(KisUI.Navy, 0.8f), 2f, -2f);

        // ---- İsim etiketleri
        for (int i = 0; i < 4; i++)
        {
            nameTags[i] = KisUI.Label(hudRoot, "Etiket" + i, "P" + (i + 1), 30, KisUI.PlayerColor(i), TextAnchor.MiddleCenter);
            nameTags[i].rectTransform.anchorMin = nameTags[i].rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            nameTags[i].rectTransform.sizeDelta = new Vector2(320f, 40f);
            var o = nameTags[i].gameObject.AddComponent<Outline>();
            o.effectColor = KisUI.Navy;
            o.effectDistance = new Vector2(2f, -2f);
            nameTags[i].transform.SetAsFirstSibling();
        }
    }

    Transform HudPanel(string name, Vector2 anchor, float x, float y, float w, float h, float radius = 30f)
    {
        var p = KisUI.Panel(hudRoot, name, KisUI.A(KisUI.Snow, 0.92f), radius);
        KisUI.Place(p.rectTransform, anchor, x, y, w, h);
        KisUI.Lip(p, KisUI.A(KisUI.Navy, 0.18f), 6f);
        return p.transform;
    }

    void UpdateHud()
    {
        var ball = LocalBall();
        var race = RaceManager.Instance;
        bool raceOn = race && race.IsSpawned;
        var me = LocalNet();
        int mySlot = me ? me.Slot : 0;

        // ---- Sıra ve süre
        int total = 0, rank = 0;
        if (ball) rank = RaceProgress.Rank(ball, out total);
        if (raceOn && me && race.HasFinished(mySlot)) rank = Mathf.Max(1, race.GetRank(mySlot));
        rankBig.text = rank > 0 ? rank + "." : "-";
        rankTotal.text = "/" + Mathf.Max(1, total);
        timeText.text = RaceManager.FormatTime(raceOn ? race.Elapsed : Time.timeSinceLevelLoad);

        var standings = RaceProgress.Standings();
        for (int i = 0; i < 4; i++)
        {
            bool on = i < standings.Count;
            standDots[i].enabled = on;
            standText[i].enabled = on;
            if (!on) continue;
            var net = standings[i].GetComponent<SnowballNetwork>();
            int s = net ? net.Slot : 0;
            standDots[i].color = KisUI.PlayerColor(s);
            bool mine = standings[i] == ball;
            standText[i].text = (i + 1) + ". P" + (s + 1) + (mine ? " · sen" : "");
            standText[i].color = mine ? KisUI.Berry : KisUI.Navy;
        }

        // ---- İlerleme çubuğu
        float length = TrackPath.Instance ? Mathf.Max(1f, TrackPath.Instance.finishDistance) : 0f;
        float myT = 0f;
        for (int i = 0; i < 4; i++) barDots[i].enabled = false;
        foreach (var c in SnowballController.All)
        {
            if (!c) continue;
            var net = c.GetComponent<SnowballNetwork>();
            int s = net ? net.Slot : 0;
            if (s < 0 || s > 3) continue;
            float t = length > 0f ? Mathf.Clamp01(RaceProgress.Of(c.transform.position) / length) : 0f;
            if (c == ball) myT = t;
            barDots[s].enabled = true;
            barDots[s].rectTransform.anchoredPosition = new Vector2(t * barRt.rect.width, 0f);
            barDots[s].rectTransform.sizeDelta = c == ball ? new Vector2(34f, 34f) : new Vector2(26f, 26f);
        }
        barFill.rectTransform.anchorMax = new Vector2(myT, 1f);

        float left = raceOn ? race.FinishTimeLeft : -1f;
        deadlineBg.gameObject.SetActive(left >= 0f && race.State == RaceState.Yaris);
        if (left >= 0f)
        {
            deadlineText.text = "Bitişe kalan: " + Mathf.CeilToInt(left) + " sn";
            deadlineBg.color = left <= 10f && Mathf.Repeat(Time.time, 1f) < 0.5f ? KisUI.BerryDark : KisUI.Berry;
            if (!deadlineToasted) { deadlineToasted = true; Toast("İlk oyuncu bitirdi! Acele et", KisUI.Berry); }
        }
        else deadlineToasted = false;

        // ---- Boyut
        if (ball)
        {
            int tier = (int)ball.Tier;
            sizeValue.text = ball.CurrentSize.ToString("0.00") + " m";
            sizePoints.text = "+" + Mathf.RoundToInt(ball.CurrentSize * 100f) + " puan";
            tierChip.color = TierColors[tier];
            tierChipText.color = TierText[tier];
            tierChipText.text = TierNames[tier];
            float[] edges = { ball.minSize, ball.smallBelow, ball.largeFrom, ball.giantFrom, ball.maxSize };
            for (int i = 0; i < 4; i++)
            {
                float f = Mathf.Clamp01(Mathf.InverseLerp(edges[i], edges[i + 1], ball.CurrentSize));
                tierFill[i].rectTransform.anchorMax = new Vector2(f, 1f);
                tierFill[i].enabled = f > 0.01f;
                tierLabels[i].color = i == tier ? KisUI.Navy : KisUI.Muted;
            }
        }

        // ---- Buff
        var buffs = ball ? ball.GetComponent<SnowballBuffs>() : null;
        BuffType held = buffs ? buffs.Held : BuffType.Yok;
        BuffEffect fx = buffs ? buffs.Effects : BuffEffect.None;
        Color bc = held == BuffType.Yok ? KisUI.IceShadow : SnowballBuffs.Colors[(int)held];
        if (held == BuffType.KarFirtinasi) bc = KisUI.Hex("9DB6DC");
        buffRing.color = bc;
        buffIcon.color = held == BuffType.Yok ? KisUI.IceLight : Color.Lerp(Color.white, bc, 0.25f);
        buffLetter.text = held == BuffType.Yok ? "?" : BuffLetters[(int)held];
        buffLetter.color = held == BuffType.Yok ? KisUI.Muted : KisUI.Navy;
        buffName.text = held == BuffType.Yok ? "Buff yok" : SnowballBuffs.Names[(int)held];
        if (fx != BuffEffect.None) buffHint.text = "Aktif: " + EffectNames(fx);
        else buffHint.text = held == BuffType.Yok ? "Kutulardan buff topla" : "Q · telefonda BUFF  —  " + BuffHints[(int)held];
        if (held != lastHeld)
        {
            if (held != BuffType.Yok && lastHeld == BuffType.Yok) StartRoulette(); // yeni buff: rulet
            lastHeld = held;
        }
        if (held != BuffType.Yok) UpdateRoulette(held);
        buffPill.localScale = Vector3.Lerp(buffPill.localScale, Vector3.one, Time.deltaTime * 8f);

        // ---- Kar atma
        var thr = ball ? ball.GetComponent<SnowballThrower>() : null;
        bool canThrow = ball && ball.CanThrow;
        float fill = canThrow ? 1f : 0f;
        if (thr && ball && !ball.IsRemote && thr.cooldown > 0f) fill = canThrow ? 1f - thr.CooldownRemaining / thr.cooldown : 0f;
        throwFill.fillAmount = Mathf.Clamp01(fill);
        throwFill.color = canThrow ? (fill >= 0.999f ? KisUI.Players[1] : KisUI.IceShadow) : KisUI.Berry;
        throwLabel.text = canThrow ? "Kar at" : "Küçük!";
        throwKey.text = canThrow ? "Space · ATEŞ" : "önce büyü";

        var phone = PhoneLink.Instance;
        bool phoneOn = phone && phone.PhoneConnected;
        hudPhone.text = phoneOn ? "Telefon bağlı" : "Klavye";
        hudPhoneBg.color = phoneOn ? KisUI.A(KisUI.OkayBg, 0.95f) : KisUI.A(KisUI.Snow, 0.92f);

        bool slowed = ball && ball.IsSlowed;
        if (slowed && !lastSlowed) Toast("Çarptın! Yavaşladın", KisUI.Berry);
        lastSlowed = slowed;

        // ---- Orta yazılar: geri sayım / BAŞLA / bitirdin
        string big = "", sub = "";
        if (raceOn && race.State == RaceState.GeriSayim) big = race.Countdown > 0 ? race.Countdown.ToString() : "";
        else if (raceOn && race.ShowGo) big = "BAŞLA!";
        if (raceOn && me && race.State == RaceState.Yaris && race.HasFinished(mySlot))
        {
            int r = race.GetRank(mySlot);
            if (r != shownRank)
            {
                shownRank = r;
                finishShownUntil = Time.time + 3f;
                SoundBank.Play(SoundBank.Sfx.Fanfare, null, 0.7f, r == 1 ? 1.1f : 0.9f);
            }
            if (Time.time < finishShownUntil) { big = r + "."; sub = "SIRADA BİTİRDİN!"; }
        }
        else if (!raceOn || race.State != RaceState.Yaris) shownRank = 0;
        if (big != bigShown) { bigShown = big; bigSince = Time.time; }
        bigText.text = big;
        subText.text = sub;
        bigText.color = big == "BAŞLA!" ? KisUI.Gold : Color.white;
        bigText.rectTransform.localScale = Vector3.one * Pop(Time.time - bigSince, 0.45f);

        bool consumed = ball && ball.Consumed;
        if (consumed && !lastConsumed)
        {
            Toast("Kartopun köyde tamamen eridi!", KisUI.Gold);
            villageSince = Time.time;
        }
        lastConsumed = consumed;

        int village = me ? me.VillagePoints : 0;
        if (village != lastVillage)
        {
            if (village > lastVillage) villageSince = Time.time;
            lastVillage = village;
        }
        villageText.text = village > 0 ? (consumed ? "ERİDİN!  KÖY PUANI  +" + village : "KÖY YIKIMI  +" + village) : "";
        villageText.rectTransform.localScale = Vector3.one * Pop(Time.time - villageSince, 0.25f);

        // ---- İzleyici modu
        var spec = race ? race.GetComponent<RaceSpectator>() : null;
        var watching = spec ? spec.Watching : null;
        spectateText.text = watching ? "İZLENİYOR: P" + (watching.Slot + 1) : "";
        spectateText.color = watching ? KisUI.PlayerColor(watching.Slot) : Color.white;
        spectateHint.text = watching ? (spec.CandidateCount > 1 ? "A / D: oyuncu değiştir  •  telefonda ATEŞ: sonraki" : "Son oyuncu bekleniyor") : "";

        UpdateNameTags(ball);
        UpdateFeedback(ball);
    }

    static string EffectNames(BuffEffect fx)
    {
        var parts = new List<string>();
        if ((fx & BuffEffect.Firtina) != 0) parts.Add("Fırtına");
        if ((fx & BuffEffect.Sinirsiz) != 0) parts.Add("Sınırsız kar");
        if ((fx & BuffEffect.Zirh) != 0) parts.Add("Zırh");
        if ((fx & BuffEffect.Turbo) != 0) parts.Add("Turbo");
        if ((fx & BuffEffect.Kayma) != 0) parts.Add("Kayıyorsun!");
        return string.Join(", ", parts.ToArray());
    }

    void UpdateNameTags(SnowballController mine)
    {
        var cam = Camera.main;
        for (int i = 0; i < 4; i++) nameTags[i].enabled = false;
        if (!cam) return;
        foreach (var p in SnowballNetwork.All)
        {
            if (!p || p.IsOwner || p.Slot < 0 || p.Slot > 3) continue;
            Vector3 world = p.transform.position + Vector3.up * (p.Ball.Radius + 0.9f);
            Vector3 sp = cam.WorldToScreenPoint(world);
            if (sp.z <= 0f || sp.z > 90f) continue;
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(hudRoot, sp, null, out local)) continue;
            var tag = nameTags[p.Slot];
            tag.enabled = true;
            tag.text = p.DisplayName;
            tag.rectTransform.anchoredPosition = local;
            float s = Mathf.Clamp(14f / Mathf.Max(1f, sp.z), 0.55f, 1.1f);
            tag.rectTransform.localScale = Vector3.one * s;
        }
    }

    // ---------------- Bildirimler ----------------

    class ToastItem { public RectTransform rt; public float born; public CanvasGroup group; }
    readonly List<ToastItem> toasts = new List<ToastItem>();

    void BuildToasts() { }

    /// <summary>Sağ altta kısa bildirim ("Buff aldın: Turbo" gibi).</summary>
    public static void Toast(string text, Color dot)
    {
        if (Instance) Instance.AddToast(text, dot);
    }

    void AddToast(string text, Color dot)
    {
        var p = KisUI.Panel(toastRoot, "Bildirim", KisUI.A(KisUI.Snow, 0.95f), 28f);
        var label = KisUI.Label(p.transform, "Yazi", text, 24, KisUI.Navy, TextAnchor.MiddleLeft);
        float w = Mathf.Min(620f, label.preferredWidth + 84f);
        KisUI.Place(p.rectTransform, KisUI.BottomRight, 40f, 44f, w, 60f);
        KisUI.Place(label.rectTransform, KisUI.TopLeft, 56f, 0f, w - 64f, 60f);
        var d = KisUI.Disc(p.transform, "Nokta", dot);
        KisUI.Place(d.rectTransform, KisUI.TopLeft, 24f, 22f, 16f, 16f);
        var g = p.gameObject.AddComponent<CanvasGroup>();
        g.blocksRaycasts = false;
        toasts.Insert(0, new ToastItem { rt = p.rectTransform, born = Time.time, group = g });
        while (toasts.Count > 4)
        {
            Destroy(toasts[toasts.Count - 1].rt.gameObject);
            toasts.RemoveAt(toasts.Count - 1);
        }
    }

    void UpdateToasts()
    {
        bool visible = view != View.Menu;
        toastRoot.gameObject.SetActive(visible);
        float y = view == View.Hud || view == View.LobbyCompact ? 44f : view == View.Lobby ? 170f : 44f;
        for (int i = toasts.Count - 1; i >= 0; i--)
        {
            var t = toasts[i];
            float age = Time.time - t.born;
            if (age > 3.2f)
            {
                Destroy(t.rt.gameObject);
                toasts.RemoveAt(i);
                continue;
            }
            t.group.alpha = Mathf.Clamp01(age * 6f) * Mathf.Clamp01((3.2f - age) * 3f);
        }
        for (int i = 0; i < toasts.Count; i++)
        {
            var t = toasts[i];
            float targetY = y + i * 72f;
            var pos = t.rt.anchoredPosition;
            float age = Time.time - t.born;
            pos.x = -40f + Mathf.Max(0f, 1f - age * 5f) * 140f;
            pos.y = Mathf.Lerp(pos.y, targetY, Time.deltaTime * 12f);
            t.rt.anchoredPosition = pos;
        }
    }
}
