using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Bitirince izleyici modu (sadece bu makinede, ağ trafiği yok):
/// kendi topum bitişi geçip durduktan sonra kamera henüz bitirmemiş oyunculara geçer.
/// Varsayılan: bitişe en yakın olan. A/D (ya da ok tuşları) veya telefondaki ATEŞ ile oyuncu değiştirilir.
/// Herkes bitirince ya da sonuç ekranı açılınca kamera kendi topuma döner.
/// RaceManager bu bileşeni kendi objesine otomatik ekler.
/// </summary>
public class RaceSpectator : MonoBehaviour
{
    [Tooltip("Bitirdikten kaç saniye sonra izlemeye geçilsin (topun durmasını ve 'BİTİRDİN' yazısını görmek için).")]
    public float delayAfterFinish = 3f;

    SnowballCamera cam;
    SnowballNetwork watching;
    bool spectating;
    float spectateFrom = -1f;
    readonly List<SnowballNetwork> candidates = new List<SnowballNetwork>();
    GUIStyle titleStyle, hintStyle;

    /// <summary>Şu an izlenen oyuncu (izlemiyorsam null).</summary>
    public SnowballNetwork Watching => spectating ? watching : null;
    public int CandidateCount => candidates.Count;

    void Update()
    {
        var race = RaceManager.Instance;
        var me = Local();
        if (!cam) cam = FindFirstObjectByType<SnowballCamera>();
        if (!race || !me || !cam) return;

        bool finished = race.State == RaceState.Yaris && race.HasFinished(me.Slot);
        if (!finished)
        {
            spectateFrom = -1f;
            StopSpectating(me);
            return;
        }

        // Köyde hâlâ yuvarlanıyorsam kendi topumu izlemeye devam et.
        if (me.Ball.Speed > 1.5f && !spectating) spectateFrom = Time.time + delayAfterFinish;
        if (spectateFrom < 0f) spectateFrom = Time.time + delayAfterFinish;
        if (Time.time < spectateFrom) return;

        BuildCandidates(race);
        if (candidates.Count == 0)
        {
            StopSpectating(me);
            return;
        }

        int index = watching ? candidates.IndexOf(watching) : -1;
        if (index < 0) index = 0; // izlediğim bitirdiyse/çıktıysa: bitişe en yakın olana geç
        int step = ReadCycleInput();
        if (step != 0) index = (index + step + candidates.Count) % candidates.Count;
        Watch(candidates[index]);
    }

    void Watch(SnowballNetwork target)
    {
        if (spectating && watching == target) return;
        watching = target;
        spectating = true;
        cam.SetTarget(target.Ball);
    }

    void StopSpectating(SnowballNetwork me)
    {
        if (!spectating) return;
        spectating = false;
        watching = null;
        cam.SetTarget(me.Ball);
    }

    void BuildCandidates(RaceManager race)
    {
        candidates.Clear();
        foreach (var p in SnowballNetwork.All)
        {
            if (p.IsOwner || p.Slot < 0 || race.HasFinished(p.Slot)) continue;
            candidates.Add(p);
        }
        var line = FinishLine.Instance;
        if (line)
            candidates.Sort((a, b) => line.Progress(b.transform.position).CompareTo(line.Progress(a.transform.position)));
        else
            candidates.Sort((a, b) => a.Slot.CompareTo(b.Slot));
    }

    static SnowballNetwork Local()
    {
        foreach (var p in SnowballNetwork.All)
            if (p.IsOwner) return p;
        return null;
    }

    /// <summary>-1 önceki, +1 sonraki, 0 değişiklik yok.</summary>
    static int ReadCycleInput()
    {
        int step = 0;
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.aKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame) step = -1;
            if (kb.dKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame) step = 1;
        }
#else
        if (Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.LeftArrow)) step = -1;
        if (Input.GetKeyDown(KeyCode.D) || Input.GetKeyDown(KeyCode.RightArrow)) step = 1;
#endif
        var phone = PhoneLink.Instance;
        if (phone != null && phone.FirePressed) step = 1;
        return step;
    }

    void OnGUI()
    {
        if (!spectating || !watching || GameUI.Active) return;
        if (titleStyle == null)
        {
            titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 30, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            hintStyle = new GUIStyle(GUI.skin.label) { fontSize = 17, alignment = TextAnchor.MiddleCenter };
            hintStyle.normal.textColor = Color.white;
        }

        int s = watching.Slot;
        titleStyle.normal.textColor = s >= 0 && s < PlayerSlots.Colors.Length ? PlayerSlots.Colors[s] : Color.white;
        float y = Screen.height - 120f;
        GUI.Label(new Rect(0, y, Screen.width, 40), "İZLENİYOR: P" + (s + 1), titleStyle);
        string hint = candidates.Count > 1 ? "A / D: oyuncu değiştir   •   telefonda ATEŞ: sonraki" : "Son oyuncu bekleniyor";
        GUI.Label(new Rect(0, y + 38, Screen.width, 26), hint, hintStyle);
    }
}
