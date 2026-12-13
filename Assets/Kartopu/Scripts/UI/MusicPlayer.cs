using UnityEngine;

/// <summary>
/// Arka plan müziği: Resources/Muzik/Menu, Yaris, Podyum (OGG). Ekran değişince yumuşakça geçiş yapar.
/// Melodiler public domain (We Wish You a Merry Christmas, Jingle Bells, Deck the Halls); düzenleme bizim.
/// Kendi müziğinizi koymak için aynı adla Resources/Muzik içine atmanız yeterli.
/// </summary>
public class MusicPlayer : MonoBehaviour
{
    public enum Track { Yok, Menu, Yaris, Podyum }

    public static MusicPlayer Instance { get; private set; }

    static float volume = -1f;

    /// <summary>0-1 müzik sesi (kaydedilir).</summary>
    public static float Volume
    {
        get
        {
            if (volume < 0f) volume = PlayerPrefs.GetFloat("kartopu_muzik", 0.55f);
            return volume;
        }
        set
        {
            volume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat("kartopu_muzik", volume);
        }
    }

    public float fadeSeconds = 1.2f;

    AudioSource a, b;
    AudioSource current;
    // Geçiş (fade) oranı ayrı tutulur; ses ayarı bununla çarpılır. Böylece ayar değişince
    // müzik ANINDA kısılır/açılır, sadece parça değişirken yumuşak geçiş olur.
    float fadeA, fadeB;
    Track playing = Track.Yok;

    void Awake()
    {
        Instance = this;
        a = MakeSource();
        b = MakeSource();
        current = a;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    AudioSource MakeSource()
    {
        var s = gameObject.AddComponent<AudioSource>();
        s.loop = true;
        s.playOnAwake = false;
        s.spatialBlend = 0f;
        s.volume = 0f;
        s.priority = 0;
        return s;
    }

    public void Play(Track t)
    {
        if (t == playing) return;
        playing = t;
        var next = current == a ? b : a;
        AudioClip clip = null;
        // Kazanma ekranı (podyum/liderlik): varsa Muzik/Kazanma (mp3) çalar, yoksa eski Podyum müziği.
        if (t == Track.Podyum) clip = Resources.Load<AudioClip>("Muzik/Kazanma");
        if (!clip && t != Track.Yok) clip = Resources.Load<AudioClip>("Muzik/" + t);
        if (clip && current.clip == clip && current.isPlaying) return; // aynı parça zaten çalıyor
        next.Stop();
        next.clip = clip;
        next.volume = 0f;
        if (next == a) fadeA = 0f; else fadeB = 0f;
        if (clip) next.Play();
        current = next;
    }

    void Update()
    {
        float step = Time.unscaledDeltaTime / Mathf.Max(0.05f, fadeSeconds);
        float level = Volume * 0.6f;
        fadeA = Mathf.MoveTowards(fadeA, current == a ? 1f : 0f, step);
        fadeB = Mathf.MoveTowards(fadeB, current == b ? 1f : 0f, step);
        a.volume = fadeA * level;
        b.volume = fadeB * level;
        if (a != current && a.isPlaying && fadeA <= 0.001f) a.Stop();
        if (b != current && b.isPlaying && fadeB <= 0.001f) b.Stop();
    }
}
