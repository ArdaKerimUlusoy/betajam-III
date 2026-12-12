using Unity.Netcode;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Parkurun yeni bölümleri (Parkur Pisti Kur menüsü çağırır):
/// - Yol ayrımı: ortada kaya duvar; bir şerit kapalı tünel, diğeri rampayla çıkılan üst yol (yığın + buff + kütük).
/// - Sarkaçlar: pistin enine sallanan dev kartopları (zamanlama gerekir).
/// - Slalom: kırmızı/mavi bayraklı kapılar; içinden geçen hızlanır.
/// </summary>
public static partial class PrototypeSceneBuilder
{
    /// <summary>Yol ayrımında duvarın bölümün başından/sonundan uzaklığı (m).</summary>
    const float SplitMargin = 24f;

    static int SecIndex(string name)
    {
        for (int k = 0; k < Sections.Length; k++) if (Sections[k].name == name) return k;
        throw new System.ArgumentException("Bölüm yok: " + name);
    }

    /// <summary>Bölümün başladığı mesafe (m).</summary>
    static float S(string name) => secStart[SecIndex(name)];
    /// <summary>Bölümün bittiği mesafe (m).</summary>
    static float End(string name) => secStart[SecIndex(name) + 1];

    static Material trackFxMat(string file, Color c, float smooth, Color? emission = null)
    {
        var m = GetOrCreateMaterial(FindLitShader(), ParkourFolder + "/" + file + ".mat", c, smooth);
        if (emission.HasValue)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission.Value);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(m);
        }
        return m;
    }

    // ======================================================================
    // Yol ayrımı
    // ======================================================================

    static void BuildSplit(Transform root, PkPrefabs p, Mats mats, Material wallMat, Material tunnelMat, Material rampMat,
                           string section, bool tunnelLeft, Transform obstacles, Transform piles, Transform boxes,
                           float maxBall = 0f)
    {
        var parent = new GameObject("YolAyrimi_" + section).transform;
        parent.SetParent(root, false);
        float a = S(section) + SplitMargin, b = End(section) - SplitMargin;
        const float chunk = 6f;
        const float divHalf = 1.6f;
        const float deckH = 4.5f;
        // Boy sınırı varsa tavan alt yüzü sınırın biraz üstünde (tavan 0.8 kalın, merkezi roofH'ta)
        float roofH = maxBall > 0f ? maxBall + 0.25f + 0.4f : 7f;
        int tunnelSide = tunnelLeft ? -1 : 1, deckSide = -tunnelSide;
        var rock = trackFxMat("AyrimKaya", new Color(0.42f, 0.45f, 0.55f), 0.1f);
        var glow = trackFxMat("TunelLamba", new Color(1f, 0.85f, 0.6f), 0.4f, new Color(1f, 0.72f, 0.4f) * 2.2f);
        var deckMat = trackFxMat("UstYolTahta", new Color(0.52f, 0.36f, 0.22f), 0.2f);

        for (float d0 = a; d0 < b - 0.01f; d0 += chunk)
        {
            float d1 = Mathf.Min(d0 + chunk, b), dm = (d0 + d1) * 0.5f, len = d1 - d0 + 0.4f;
            float hw = Width(dm) * 0.5f;
            // Ortadaki kaya duvar
            Box(parent, "AyrimDuvari", World(dm, 0f, 4.5f), Frame(dm), new Vector3(divHalf * 2f, 9f, len), rock, collider: true);
            Box(parent, "AyrimKar", World(dm, 0f, 9.1f), Frame(dm), new Vector3(divHalf * 2f + 0.6f, 0.4f, len), mats.snow, collider: false);

            // Tünel şeridi: tavan
            float tIn = divHalf, tOut = hw + 0.3f;
            float tc = tunnelSide * (tIn + tOut) * 0.5f, tw = tOut - tIn + 0.6f;
            Box(parent, "AyrimTavan", World(dm, tc, roofH), Frame(dm), new Vector3(tw, 0.8f, len), tunnelMat, collider: true);
            Box(parent, "AyrimTavanKar", World(dm, tc, roofH + 0.55f), Frame(dm), new Vector3(tw + 0.4f, 0.4f, len), mats.snow, collider: false);
            // Tünelin dış duvarı tavana kadar yükselsin
            Box(parent, "AyrimTunelDuvar", World(dm, tunnelSide * (hw + 0.3f), roofH * 0.5f), Frame(dm), new Vector3(0.6f, roofH, len), tunnelMat, collider: true);
            if (Mathf.Repeat(d0 - a, 18f) < chunk - 0.01f)
                Box(parent, "TunelLambasi", World(dm, tc, roofH - 0.45f), Frame(dm), new Vector3(tw * 0.6f, 0.08f, 0.6f), glow, collider: false);
            // Alçak tünelin içi: içerideki top tavana değecek kadar büyüyemez
            if (maxBall > 0f)
                Zone(parent, "TunelBoySiniri", World(dm, tc, roofH * 0.5f), Frame(dm), new Vector3(tw, roofH + 1f, len), maxBall, false, Vector3.zero);

        }
        // Üst yol: rampanın bittiği yerden (a+16) başlayan yükseltilmiş platform + dış korkuluk
        for (float d0 = a + 16f; d0 < b - 0.01f; d0 += chunk)
        {
            float d1 = Mathf.Min(d0 + chunk, b), dm = (d0 + d1) * 0.5f, len = d1 - d0 + 0.4f;
            float hw = Width(dm) * 0.5f;
            float dIn = divHalf, dOut = hw + 0.3f;
            float dc = deckSide * (dIn + dOut) * 0.5f, dw = dOut - dIn;
            Box(parent, "UstYol", World(dm, dc, deckH * 0.5f), Frame(dm), new Vector3(dw, deckH, len), deckMat, collider: true);
            Box(parent, "UstYolKar", World(dm, dc, deckH + 0.03f), Frame(dm), new Vector3(dw, 0.06f, len), mats.snow, collider: false);
            Box(parent, "UstYolKorkuluk", World(dm, deckSide * (hw + 0.1f), deckH + 1.4f), Frame(dm), new Vector3(0.5f, 2.8f, len), wallMat, collider: true);
        }
        // Üst yola çıkış rampası
        float hwA = Width(a) * 0.5f;
        float rampLat = deckSide * (divHalf + hwA + 0.3f) * 0.5f;
        BuildRamp(root, rampMat, a, rampLat, hwA - divHalf + 0.3f, 16f, deckH);

        // Ayrım burnu: kaya yığını + yön tabelaları
        var nose = (GameObject)PrefabUtility.InstantiatePrefab(p.kaya);
        nose.transform.SetParent(parent, true);
        nose.transform.SetPositionAndRotation(World(a - 2f, 0f), Frame(a));
        nose.transform.localScale = p.kaya.transform.localScale * 2.2f;
        Sign(parent, a - 6f, tunnelSide * 6f, tunnelLeft ? "← TÜNEL" : "TÜNEL →", new Color(0.3f, 0.55f, 1f));
        if (maxBall > 0f) BuildSizePortal(parent, a, tunnelSide, divHalf, roofH, maxBall, deckSide);
        Sign(parent, a - 6f, deckSide * 6f, tunnelLeft ? "ÜST YOL →" : "← ÜST YOL", new Color(1f, 0.55f, 0.2f));

        // İçerik: üst yolda ödül (yığın + buff) ve risk (kütük); tünel sade
        for (float d = a + 30f; d < b - 10f; d += 34f)
        {
            float hw = Width(d) * 0.5f;
            float laneMid = deckSide * (divHalf + hw) * 0.5f;
            var pile = Put(p.yigin, piles, d, laneMid + Mathf.Sin(d) * 3f, 1.1f);
            pile.transform.position += Up(d) * deckH;
            var log = Put(p.kutuk, obstacles, d + 15f, laneMid + (pkRng.NextDouble() < 0.5 ? -4f : 4f), 1f);
            log.transform.position += Up(d + 15f) * deckH;
            log.transform.rotation = Frame(d + 15f);
        }
        float boxD = (a + b) * 0.5f;
        float hwB = Width(boxD) * 0.5f;
        for (int k = 0; k < 3; k++)
        {
            float lat = deckSide * Mathf.Lerp(divHalf + 2.5f, hwB - 2.5f, k / 2f);
            var bx = Put(p.kutu, boxes, boxD, lat, 1f, alignToSurface: false);
            bx.transform.position += Up(boxD) * deckH;
        }
        // Tünelde birkaç küçük yığın ve taş
        for (float d = a + 25f; d < b - 10f; d += 45f)
        {
            float hw = Width(d) * 0.5f;
            Put(p.yigin, piles, d, tunnelSide * (divHalf + hw) * 0.5f, 0.8f);
            Put(p.tas, obstacles, d + 20f, tunnelSide * (divHalf + 2.5f + (float)pkRng.NextDouble() * (hw - divHalf - 5f)), 1f);
        }
    }

    /// <summary>Trigger kutusu (ışın testlerine görünmesin diye Ignore Raycast katmanında).</summary>
    static GameObject Zone(Transform parent, string name, Vector3 pos, Quaternion rot, Vector3 size, float maxBall, bool entrance, Vector3 redirect)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(pos, rot);
        go.layer = 2; // Ignore Raycast
        var bc = go.AddComponent<BoxCollider>();
        bc.isTrigger = true;
        bc.size = size;
        var g = go.AddComponent<SizeGate>();
        g.maxSize = maxBall;
        g.entrance = entrance;
        g.redirect = redirect;
        return go;
    }

    /// <summary>Tünel ağzı: sarı-siyah çizgili alın + "BÜYÜK TOP GİREMEZ" tabelası + ağızdan önce geri çeviren bölge.</summary>
    static void BuildSizePortal(Transform parent, float a, int tunnelSide, float divHalf, float roofH, float maxBall, int deckSide)
    {
        float hw = Width(a) * 0.5f;
        float tIn = divHalf, tOut = hw + 0.3f, tc = tunnelSide * (tIn + tOut) * 0.5f, tw = tOut - tIn + 0.6f;
        var yellow = trackFxMat("UyariSari", new Color(1f, 0.78f, 0.15f), 0.4f, new Color(1f, 0.7f, 0.1f) * 0.5f);
        var dark = trackFxMat("UyariSiyah", new Color(0.12f, 0.12f, 0.15f), 0.3f);
        const int stripes = 10;
        for (int i = 0; i < stripes; i++)
        {
            float lat = tc - tw * 0.5f + (i + 0.5f) * tw / stripes;
            Box(parent, "UyariSerit", World(a - 0.45f, lat, roofH + 0.05f), Frame(a), new Vector3(tw / stripes + 0.02f, 0.9f, 0.12f),
                i % 2 == 0 ? yellow : dark, collider: false);
        }
        string text = maxBall <= 1.7f ? "BÜYÜK TOP GİREMEZ" : "DEV TOP GİREMEZ";
        Board(parent, a - 0.5f, tc, roofH + 1.5f, Mathf.Min(tw, 12f), 1.5f, text, new Color(0.85f, 0.2f, 0.2f));

        // Ağızdan önce: sınırı geçen top burada seker, üst yola doğru savrulur
        Vector3 redirect = Right(a) * deckSide;
        Zone(parent, "TunelGirisKontrol", World(a - 6f, tc, 3f), Frame(a - 6f), new Vector3(tw, 6f, 6f), maxBall, true, redirect);
    }

    /// <summary>Asılı (direksiz) tabela: yazı yukarıdan gelen oyuncuya dönük.</summary>
    static void Board(Transform parent, float d, float lat, float h, float width, float height, string text, Color color)
    {
        var mat = trackFxMat("Tabela_Kirmizi", color, 0.3f, color * 0.6f);
        var board = Box(parent, "UyariTabela", World(d, lat, h), Frame(d), new Vector3(width, height, 0.2f), mat, collider: false);
        var label = new GameObject("TabelaYazi");
        label.transform.SetParent(board.transform, false);
        label.transform.localPosition = new Vector3(0f, 0f, -0.6f);
        label.transform.localScale = new Vector3(1f / width, 1f / height, 1f) * 0.9f;
        var tm = label.AddComponent<TextMesh>();
        var font = AssetDatabase.LoadAssetAtPath<Font>("Assets/Kartopu/Resources/UI/Baloo2-ExtraBold.ttf");
        if (font) { tm.font = font; label.GetComponent<MeshRenderer>().sharedMaterial = font.material; }
        tm.text = text;
        tm.fontSize = 90;
        tm.characterSize = 0.06f;
        tm.anchor = TextAnchor.MiddleCenter;
        tm.alignment = TextAlignment.Center;
        tm.color = Color.white;
    }

    // ======================================================================
    // Buz Kalesi: sıra sıra buz duvarları
    // ======================================================================

    static void BuildIceCastle(Transform root, Mats mats, string section, Transform obstacles, Transform piles, PkPrefabs p)
    {
        var ice = trackFxMat("BuzDuvar", new Color(0.62f, 0.84f, 1f), 0.95f, new Color(0.25f, 0.55f, 0.9f) * 0.6f);
        float s0 = S(section), s1 = End(section);
        // Her sıra: iki boşluk (top sığar), boşluklar sıradan sıraya yer değiştirir → küçük top zikzak, büyük top dümdüz kırar
        float[][] gaps =
        {
            new[] { -0.55f, 0.35f },
            new[] { -0.15f, 0.65f },
            new[] { -0.65f, 0.1f },
            new[] { -0.3f, 0.55f },
        };
        const float gapW = 6.5f, wallH = 3.4f, wallT = 1.1f;
        for (int row = 0; row < gaps.Length; row++)
        {
            float d = s0 + 24f + row * ((s1 - s0 - 40f) / (gaps.Length - 1));
            float hw = Width(d) * 0.5f - 0.4f;
            // Boşlukların arasında kalan aralıkları duvarla doldur
            var edges = new System.Collections.Generic.List<float> { -hw };
            foreach (float g in gaps[row]) { edges.Add(g * hw - gapW * 0.5f); edges.Add(g * hw + gapW * 0.5f); }
            edges.Add(hw);
            for (int k = 0; k + 1 < edges.Count; k += 2)
            {
                float l0 = edges[k], l1 = edges[k + 1];
                if (l1 - l0 < 1f) continue;
                IceWall(obstacles, ice, mats.snow, d, (l0 + l1) * 0.5f, l1 - l0, wallH, wallT);
            }
            // Duvar arkasında ödül: dümdüz kıran büyük top bunları da toplar
            Put(p.yigin, piles, d + 9f, gaps[row][0] * hw * -0.4f, 1f);
        }
        // Girişte uyarı tabelası
        Sign(root, s0 + 6f, 0f, "BUZ KALESİ", new Color(0.3f, 0.55f, 1f));
    }

    static void IceWall(Transform parent, Material ice, Material snow, float d, float lat, float width, float h, float t)
    {
        var go = new GameObject("BuzDuvar");
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(World(d, lat), Frame(d));
        var body = Box(go.transform, "Buz", World(d, lat, h * 0.5f), Frame(d), new Vector3(width, h, t), ice, collider: true);
        var cap = Box(go.transform, "BuzKar", World(d, lat, h + 0.12f), Frame(d), new Vector3(width + 0.2f, 0.25f, t + 0.25f), snow, collider: false);
        // Saçak buzlar (görsel)
        for (float x = -width * 0.5f + 0.5f; x < width * 0.5f - 0.3f; x += 0.9f)
        {
            float len = 0.4f + Mathf.PerlinNoise(d * 0.3f, x) * 0.7f;
            Box(go.transform, "Sacak", World(d, lat + x, h - len * 0.5f) - Fwd(d) * (t * 0.5f + 0.06f), Frame(d),
                new Vector3(0.14f, len, 0.14f), ice, collider: false).isStatic = false;
        }
        body.isStatic = false;
        cap.isStatic = false;
        go.AddComponent<NetworkObject>();
        go.AddComponent<Obstacle>().ApplyPreset(ObstacleType.BuzDuvar);
        go.AddComponent<ObstacleNetSync>();
    }

    static void Sign(Transform parent, float d, float lat, string text, Color color)
    {
        var mat = trackFxMat("Tabela_" + (color.r > 0.6f ? "Turuncu" : "Mavi"), color, 0.3f, color * 0.6f);
        var post = Box(parent, "TabelaDirek", World(d, lat, 1.5f), Frame(d), new Vector3(0.25f, 3f, 0.25f), mats_wood(), collider: false);
        post.isStatic = true;
        var board = Box(parent, "Tabela", World(d, lat, 3.2f), Frame(d), new Vector3(5.2f, 1.3f, 0.2f), mat, collider: false);
        var label = new GameObject("TabelaYazi");
        label.transform.SetParent(board.transform, false);
        label.transform.localPosition = new Vector3(0f, 0f, -0.6f);
        label.transform.localScale = new Vector3(1f / 5.2f, 1f / 1.3f, 1f) * 0.9f;
        var tm = label.AddComponent<TextMesh>();
        var font = AssetDatabase.LoadAssetAtPath<Font>("Assets/Kartopu/Resources/UI/Baloo2-ExtraBold.ttf");
        if (font) { tm.font = font; label.GetComponent<MeshRenderer>().sharedMaterial = font.material; }
        tm.text = text;
        tm.fontSize = 90;
        tm.characterSize = 0.06f;
        tm.anchor = TextAnchor.MiddleCenter;
        tm.alignment = TextAlignment.Center;
        tm.color = Color.white;
        // Yazı pistin yukarısına (gelen oyuncuya) dönük
        label.transform.localRotation = Quaternion.identity;
    }

    static Material mats_wood() => trackFxMat("TabelaAhsap", new Color(0.38f, 0.25f, 0.15f), 0.15f);

    // ======================================================================
    // Sarkaçlar
    // ======================================================================

    static void BuildPendulums(Transform root, Mats mats, string section)
    {
        var parent = new GameObject("Sarkaclar").transform;
        parent.SetParent(root, false);
        var frameMat = trackFxMat("SarkacDirek", new Color(0.45f, 0.3f, 0.18f), 0.2f);
        var chainMat = trackFxMat("SarkacZincir", new Color(0.25f, 0.27f, 0.32f), 0.6f);
        var ballMat = trackFxMat("SarkacTop", new Color(0.97f, 0.98f, 1f), 0.3f);
        var stripeMat = trackFxMat("SarkacSerit", new Color(0.86f, 0.2f, 0.22f), 0.4f);
        float a = S(section);
        float[] at = { 35f, 80f, 125f };
        float[] phases = { 0f, 0.33f, 0.66f };
        const float pivotH = 14.5f, arm = 12f, radius = 2.3f;
        for (int i = 0; i < at.Length; i++)
        {
            float d = a + at[i];
            float hw = Width(d) * 0.5f;
            // Çerçeve: iki direk + üst kiriş (duvarların dışında)
            foreach (int side in new[] { -1, 1 })
                Box(parent, "SarkacDirek", World(d, side * (hw + 1.4f), pivotH * 0.5f), Frame(d), new Vector3(1f, pivotH + 1f, 1f), frameMat, collider: true);
            Box(parent, "SarkacKiris", World(d, 0f, pivotH + 0.4f), Frame(d), new Vector3(hw * 2f + 3.8f, 1f, 1f), frameMat, collider: false);
            Box(parent, "SarkacKirisKar", World(d, 0f, pivotH + 1.05f), Frame(d), new Vector3(hw * 2f + 4f, 0.3f, 1.2f), mats.snow, collider: false);

            // Dönen kısım: kök = dönme noktası
            var pivot = new GameObject("Sarkac");
            pivot.transform.SetParent(parent, false);
            pivot.transform.SetPositionAndRotation(World(d, 0f, pivotH), Quaternion.LookRotation(Fwd(d), Vector3.up));
            var rb = pivot.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            var pend = pivot.AddComponent<Pendulum>();
            pend.axis = Fwd(d);
            pend.phase = phases[i];
            pend.period = 3.0f + i * 0.35f;

            var chain = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.DestroyImmediate(chain.GetComponent<Collider>());
            chain.name = "Zincir";
            chain.transform.SetParent(pivot.transform, false);
            chain.transform.localPosition = new Vector3(0f, -arm * 0.5f, 0f);
            chain.transform.localScale = new Vector3(0.25f, arm * 0.5f, 0.25f);
            chain.GetComponent<Renderer>().sharedMaterial = chainMat;

            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.name = "DevKartopu";
            ball.transform.SetParent(pivot.transform, false);
            ball.transform.localPosition = new Vector3(0f, -arm, 0f);
            ball.transform.localScale = Vector3.one * radius * 2f;
            ball.GetComponent<Renderer>().sharedMaterial = ballMat;
            var stripe = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.DestroyImmediate(stripe.GetComponent<Collider>());
            stripe.transform.SetParent(ball.transform, false);
            stripe.transform.localScale = new Vector3(1.02f, 0.06f, 1.02f);
            stripe.GetComponent<Renderer>().sharedMaterial = stripeMat;
        }
    }

    // ======================================================================
    // Slalom
    // ======================================================================

    static void BuildSlalom(Transform root, Mats mats, string section)
    {
        var parent = new GameObject("Slalom").transform;
        parent.SetParent(root, false);
        var red = trackFxMat("SlalomKirmizi", new Color(0.9f, 0.2f, 0.22f), 0.4f, new Color(0.35f, 0.05f, 0.05f));
        var blue = trackFxMat("SlalomMavi", new Color(0.22f, 0.45f, 0.95f), 0.4f, new Color(0.05f, 0.1f, 0.35f));
        var pole = trackFxMat("SlalomDirek", new Color(0.95f, 0.95f, 0.95f), 0.4f);
        float a = S(section) + 20f, b = End(section) - 15f;
        int k = 0;
        for (float d = a; d < b; d += 25f, k++)
        {
            float hw = Width(d) * 0.5f;
            float center = (k % 2 == 0 ? -1f : 1f) * hw * 0.38f;
            const float gate = 8f;
            bool isRed = k % 2 == 0;
            var flag = isRed ? red : blue;
            var g = new GameObject("SlalomKapisi");
            g.transform.SetParent(parent, false);
            g.transform.SetPositionAndRotation(World(d, center, 2f), Frame(d));
            var trig = g.AddComponent<BoxCollider>();
            trig.isTrigger = true;
            trig.size = new Vector3(gate - 0.6f, 4.5f, 2f);
            var sg = g.AddComponent<SlalomGate>();
            sg.color = isRed ? new Color(1f, 0.4f, 0.35f) : new Color(0.4f, 0.65f, 1f);
            foreach (int side in new[] { -1, 1 })
            {
                float lat = center + side * gate * 0.5f;
                var po = Box(parent, "SlalomDirek", World(d, lat, 1.6f), Frame(d), new Vector3(0.18f, 3.2f, 0.18f), pole, collider: true);
                po.isStatic = true;
                // Bayrak: direğin iç tarafına
                Box(parent, "SlalomBayrak", World(d, lat - side * 0.6f, 2.7f), Frame(d), new Vector3(1.1f, 0.8f, 0.05f), flag, collider: false);
            }
            // Kapı arasında yerde renkli şerit (nereden geçileceği belli olsun)
            Box(parent, "SlalomSerit", World(d, center, 0.03f), Frame(d), new Vector3(gate - 0.8f, 0.02f, 0.5f), flag, collider: false);
        }
    }
}
