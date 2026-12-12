using UnityEngine;

/// <summary>
/// Prototip için basit ekran bilgisi: sağ üstte boyut göstergesi (GDD'deki yer), hız, mesafe.
/// Gerçek arayüz gelince silinebilir.
/// </summary>
public class SnowballDebugHUD : MonoBehaviour
{
    public SnowballController ball;

    SnowballNetwork net;
    GUIStyle big, small;

    static readonly Color[] TierColors =
    {
        new Color(0.95f, 0.45f, 0.35f), // Küçük
        new Color(0.45f, 0.8f, 1f),     // Orta
        new Color(0.4f, 0.9f, 0.5f),    // Büyük
        new Color(0.75f, 0.5f, 1f),     // Dev
    };
    static readonly string[] TierNames = { "Küçük", "Orta", "Büyük", "Dev" };

    void Awake()
    {
        if (!ball) ball = GetComponent<SnowballController>();
        net = GetComponent<SnowballNetwork>();
    }

    void OnGUI()
    {
        if (!ball) return;
        if (GameUI.Active && !GameUI.ShowDebug) return; // F1: test bilgileri
        if (net != null && (!net.IsSpawned || !net.IsOwner)) return; // online: sadece kendi topumun göstergesi
        if (big == null)
        {
            big = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold };
            small = new GUIStyle(GUI.skin.label) { fontSize = 16 };
        }

        int tier = (int)ball.Tier;
        float w = 340f, x = Screen.width - w - 24f, y = 20f;

        GUI.Box(new Rect(x - 12, y - 10, w + 24, 150), GUIContent.none);
        GUI.Label(new Rect(x, y, w, 30), $"Boyut: {ball.CurrentSize:0.00} m   {TierNames[tier]}", big);

        // Boyut çubuğu + kademe eşikleri
        Rect bar = new Rect(x, y + 36, w, 20);
        Fill(bar, new Color(0f, 0f, 0f, 0.5f));
        float t = Mathf.InverseLerp(ball.minSize, ball.maxSize, ball.CurrentSize);
        Fill(new Rect(bar.x, bar.y, bar.width * t, bar.height), TierColors[tier]);
        foreach (float th in new[] { ball.smallBelow, ball.largeFrom, ball.giantFrom })
        {
            float tx = bar.x + bar.width * Mathf.InverseLerp(ball.minSize, ball.maxSize, th);
            Fill(new Rect(tx - 1, bar.y - 4, 2, bar.height + 8), Color.white);
        }

        GUI.Label(new Rect(x, y + 64, w, 24), $"Hız: {ball.Speed * 3.6f:0} km/s    Yol: {ball.DistanceRolled:0} m", small);
        if (!ball.IsRemote)
        {
            string state = ball.IsGrounded ? "Yerde" : "Havada";
            if (ball.InSnowPile) state += "  •  KAR YIĞINI (hızlı büyüme)";
            GUI.Label(new Rect(x, y + 88, w, 24), state, small);
        }
        var thr = ball.GetComponent<SnowballThrower>();
        string throwText = !ball.CanThrow ? "Kar ATAMAZ (çok küçük)"
            : thr && !ball.IsRemote && thr.CooldownRemaining > 0f ? $"Kar at: {thr.CooldownRemaining:0.0} sn"
            : "Kar at: hazır (Space)";
        if (ball.IsSlowed) throwText += "   •   YAVAŞLADIN!";
        GUI.Label(new Rect(x, y + 112, w, 24), throwText, small);

        GUI.Label(new Rect(20, Screen.height - 34, 700, 24),
            "W/S: gaz/fren   A/D: dön   Space: kar at   Q: buff   R: sıfırla   G/H: büyüt/küçült (test)", small);
    }

    static void Fill(Rect r, Color c)
    {
        var old = GUI.color;
        GUI.color = c;
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = old;
    }
}
