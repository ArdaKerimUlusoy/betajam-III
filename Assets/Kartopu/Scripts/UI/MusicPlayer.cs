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
        var clip = t == Track.Yok ? null : Resources.Load<AudioClip>("Muzik/" + t);
        if (clip && current.clip == clip && current.isPlaying) return; // aynı parça zaten çalıyor
        next.Stop();
        next.clip = clip;
        next.volume = 0f;
        if (clip) next.Play();
        current = next;
    }

    void Update()
    {
        float step = Time.unscaledDeltaTime / Mathf.Max(0.05f, fadeSeconds);
        float target = Volume * 0.6f;
        foreach (var s in new[] { a, b })
        {
            float goal = s == current ? target : 0f;
            s.volume = Mathf.MoveTowards(s.volume, goal, step * Mathf.Max(0.05f, target));
            if (s != current && s.isPlaying && s.volume <= 0.001f) s.Stop();
        }
    }
}
