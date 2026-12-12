using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Sonuç: TV stüdyosu (3B podyum arkada) + TV çerçevesi, CANLI, kazanan, sayarak artan puan tablosu.</summary>
public partial class GameUI
{
    class ResultRow
    {
        public RectTransform root;
        public Image dot, highlight;
        public Text player, arrival, size, village, total;
    }

    Text winnerText, liveText, resultsFooter, tableNote;
    Image liveDot;
    readonly ResultRow[] rows = new ResultRow[4];
    Button againButton, lobbyButton, quitButton;
    float resultsAt;
    readonly List<FinishEntry> shownResults = new List<FinishEntry>();

    void BuildResults()
    {
        // TV kasası
        var frame = KisUI.Node(resultsRoot, "TVKasasi");
        KisUI.Stretch(frame, 14f);
        var fImg = frame.gameObject.AddComponent<Image>();
        fImg.sprite = KisUI.Frame;
        fImg.type = Image.Type.Sliced;
        fImg.pixelsPerUnitMultiplier = 0.85f;
        fImg.color = KisUI.Hex("3A2E25");
        fImg.raycastTarget = false;
        var inner = KisUI.Node(resultsRoot, "TVIc");
        KisUI.Stretch(inner, 34f);
        var iImg = inner.gameObject.AddComponent<Image>();
        iImg.sprite = KisUI.Frame;
        iImg.type = Image.Type.Sliced;
        iImg.pixelsPerUnitMultiplier = 3.2f;
        iImg.color = KisUI.Hex("5A4636");
        iImg.raycastTarget = false;

        // CANLI
        var live = KisUI.Panel(resultsRoot, "Canli", KisUI.Berry, 24f);
        KisUI.Place(live.rectTransform, KisUI.TopLeft, 110f, 90f, 170f, 52f);
        liveDot = KisUI.Disc(live.transform, "Nokta", Color.white);
        KisUI.Place(liveDot.rectTransform, KisUI.TopLeft, 22f, 18f, 16f, 16f);
        liveText = KisUI.Label(live.transform, "Yazi", "CANLI", 26, Color.white, TextAnchor.MiddleLeft);
        KisUI.Place(liveText.rectTransform, KisUI.TopLeft, 50f, 2f, 110f, 50f);

        var sup = KisUI.Label(resultsRoot, "Ust", "KARTOPU YARIŞI  ·  FİNAL", 34, KisUI.Gold, TextAnchor.MiddleCenter);
        KisUI.Place(sup.rectTransform, KisUI.TopCenter, 0f, 76f, 1000f, 46f);
        KisUI.Drop(sup, KisUI.A(Color.black, 0.5f), 0f, -3f);
        winnerText = KisUI.Label(resultsRoot, "Kazanan", "Kazanan: P1!", 96, Color.white, TextAnchor.MiddleCenter);
        KisUI.Place(winnerText.rectTransform, KisUI.TopCenter, 0f, 118f, 1200f, 120f);
        var wo = winnerText.gameObject.AddComponent<Outline>();
        wo.effectColor = KisUI.Navy;
        wo.effectDistance = new Vector2(4f, -4f);
        KisUI.Drop(winnerText, KisUI.A(Color.black, 0.45f), 0f, -8f);

        // Puan tablosu
        var border = KisUI.Panel(resultsRoot, "TabloCerceve", KisUI.Gold, 40f);
        KisUI.Place(border.rectTransform, KisUI.TopRight, 106f, 246f, 628f, 470f);
        var table = KisUI.Panel(border.transform, "Tablo", KisUI.A(KisUI.NavyDark, 0.92f), 36f);
        KisUI.Stretch(table.rectTransform, 4f);
        var tt = KisUI.Label(table.transform, "Baslik", "Puan tablosu", 36, KisUI.Gold, TextAnchor.MiddleLeft);
        KisUI.Place(tt.rectTransform, KisUI.TopLeft, 34f, 20f, 400f, 50f);
        string[] heads = { "Oyuncu", "Varış", "Boyut", "Köy", "Toplam" };
        float[] cx = { 34f, 150f, 270f, 390f, 470f };
        float[] cw = { 110f, 120f, 120f, 80f, 116f };
        for (int i = 0; i < heads.Length; i++)
        {
            var h = KisUI.Label(table.transform, "Kolon" + i, heads[i], 18, KisUI.Hex("BFD0EE"),
                                i == 4 ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft);
            KisUI.Place(h.rectTransform, KisUI.TopLeft, cx[i], 78f, cw[i], 28f);
        }
        for (int r = 0; r < 4; r++)
        {
            var row = new ResultRow();
            row.root = KisUI.Node(table.transform, "Satir" + r);
            KisUI.Place(row.root, KisUI.TopLeft, 16f, 112f + r * 66f, 588f, 62f);
            row.highlight = KisUI.Panel(row.root, "Vurgu", KisUI.A(KisUI.Gold, 0.14f), 20f);
            KisUI.Stretch(row.highlight.rectTransform);
            var line = KisUI.Panel(row.root, "Cizgi", KisUI.Hex("2E3B63"), 1f);
            KisUI.Place(line.rectTransform, KisUI.TopLeft, 18f, 0f, 552f, 2f);
            row.dot = KisUI.Disc(row.root, "Nokta", Color.white);
            KisUI.Place(row.dot.rectTransform, KisUI.TopLeft, 18f, 22f, 18f, 18f);
            row.player = KisUI.Label(row.root, "Oyuncu", "", 24, Color.white, TextAnchor.MiddleLeft);
            KisUI.Place(row.player.rectTransform, KisUI.TopLeft, 44f, 0f, 88f, 62f);
            row.player.resizeTextForBestFit = true;   // uzun takma adlar sütuna sığsın
            row.player.resizeTextMinSize = 12;
            row.player.resizeTextMaxSize = 24;
            row.arrival = KisUI.Label(row.root, "Varis", "", 22, Color.white, TextAnchor.MiddleLeft);
            KisUI.Place(row.arrival.rectTransform, KisUI.TopLeft, 134f, 0f, 120f, 62f);
            row.size = KisUI.Label(row.root, "Boyut", "", 22, Color.white, TextAnchor.MiddleLeft);
            KisUI.Place(row.size.rectTransform, KisUI.TopLeft, 254f, 0f, 120f, 62f);
            row.village = KisUI.Label(row.root, "Koy", "", 22, Color.white, TextAnchor.MiddleLeft);
            KisUI.Place(row.village.rectTransform, KisUI.TopLeft, 374f, 0f, 80f, 62f);
            row.total = KisUI.Label(row.root, "Toplam", "", 32, KisUI.Gold, TextAnchor.MiddleRight);
            KisUI.Place(row.total.rectTransform, KisUI.TopLeft, 454f, 0f, 116f, 62f);
            rows[r] = row;
        }
        tableNote = KisUI.Paragraph(table.transform, "Not", "", 17, KisUI.Hex("BFD0EE"));
        KisUI.Place(tableNote.rectTransform, KisUI.TopLeft, 34f, 384f, 560f, 70f);

        // Butonlar
        againButton = KisUI.Button(resultsRoot, "Tekrar", "Tekrar oyna", 30, KisUI.Gold, KisUI.GoldDark, KisUI.Navy, () =>
        {
            var race = RaceManager.Instance;
            if (race && IsHost) race.ServerStartRace();
        }, 38f);
        KisUI.Place((RectTransform)againButton.transform, KisUI.BottomRight, 350f, 110f, 250f, 76f);
        KisUI.SnowCap(againButton, 48f);
        lobbyButton = KisUI.Button(resultsRoot, "Lobi", "Lobiye dön", 30, KisUI.Snow, KisUI.IceShadow, KisUI.Navy, () =>
        {
            var race = RaceManager.Instance;
            if (race && IsHost) race.ServerBackToLobby();
        }, 38f);
        KisUI.Place((RectTransform)lobbyButton.transform, KisUI.BottomRight, 106f, 110f, 228f, 76f);
        quitButton = KisUI.Button(resultsRoot, "Cik", "Odadan çık", 22, KisUI.A(KisUI.Snow, 0.25f), KisUI.A(Color.black, 0.2f), Color.white,
                                  OnLeaveClicked, 26f);
        KisUI.Place((RectTransform)quitButton.transform, KisUI.BottomLeft, 110f, 110f, 190f, 52f);
        resultsFooter = KisUI.Label(resultsRoot, "Bekle", "Host'un yeni yarışı başlatması bekleniyor", 26, Color.white, TextAnchor.MiddleRight);
        KisUI.Place(resultsFooter.rectTransform, KisUI.BottomRight, 106f, 120f, 800f, 56f);
        KisUI.Drop(resultsFooter, KisUI.A(Color.black, 0.5f), 0f, -2f);
    }

    void OnResultsShown()
    {
        resultsAt = Time.time;
        shownResults.Clear();
        var race = RaceManager.Instance;
        if (!race) return;
        for (int i = 0; i < race.ResultCount; i++) shownResults.Add(race.GetResult(i));
        var slots = new int[shownResults.Count];
        var sizes = new float[shownResults.Count];
        for (int i = 0; i < shownResults.Count; i++) { slots[i] = shownResults[i].slot; sizes[i] = shownResults[i].size; }
        var stage = ShowcaseStage.Ensure();
        stage.ShowPodium(slots, sizes);
        winnerText.text = shownResults.Count > 0 ? "Kazanan: " + SnowballNetwork.NameOf(shownResults[0].slot) + "!" : "Yarış bitti!";
        winnerText.color = shownResults.Count > 0 ? Color.Lerp(Color.white, KisUI.PlayerColor(shownResults[0].slot), 0.35f) : Color.white;
        tableNote.text = Summary();
    }

    string Summary()
    {
        if (shownResults.Count == 0) return "";
        var w = shownResults[0];
        string who = SnowballNetwork.NameOf(w.slot);
        if (w.arrival == 1) return who + " hem ilk geldi hem de en çok puanı topladı.";
        if (w.arrival == 0) return who + " yetişemedi ama topunun boyu ve köy yıkımıyla kazandı!";
        return who + " " + w.arrival + ". geldi ama topunu büyük tuttu ve köyü dağıttı.";
    }

    void UpdateResults()
    {
        var race = RaceManager.Instance;
        if (race && race.ResultCount != shownResults.Count) OnResultsShown();

        float since = Time.time - resultsAt;
        liveDot.enabled = Mathf.Repeat(Time.time, 1.2f) < 0.8f;
        winnerText.rectTransform.localScale = Vector3.one * Pop(since - 0.4f, 0.3f);
        int me = LocalNet() ? LocalNet().Slot : -1;

        for (int r = 0; r < 4; r++)
        {
            var row = rows[r];
            bool on = r < shownResults.Count;
            row.root.gameObject.SetActive(on);
            if (!on) continue;
            var e = shownResults[r];
            float appear = Mathf.Clamp01((since - 0.6f - r * 0.18f) * 4f);
            row.root.localScale = new Vector3(1f, appear, 1f);
            row.highlight.enabled = e.slot == me;
            row.dot.color = KisUI.PlayerColor(e.slot);
            row.player.text = ShortName(SnowballNetwork.NameOf(e.slot), 10);
            row.arrival.text = (e.Finished ? e.arrival + ". " : "— ") + "+" + e.ArrivalPoints;
            row.arrival.color = e.Finished ? Color.white : KisUI.Hex("BFD0EE");
            row.size.text = e.size.ToString("0.0") + "m +" + e.SizePoints;
            row.village.text = "+" + e.village;
            float count = Mathf.Clamp01((since - 1.0f - r * 0.25f) / 1.6f);
            count = 1f - (1f - count) * (1f - count);
            row.total.text = Mathf.RoundToInt(e.score * count).ToString();
        }

        bool host = IsHost;
        againButton.gameObject.SetActive(host);
        lobbyButton.gameObject.SetActive(host);
        resultsFooter.gameObject.SetActive(!host);
    }
}
