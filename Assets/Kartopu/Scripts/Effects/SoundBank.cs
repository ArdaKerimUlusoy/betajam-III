using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Ses efektleri: hiçbir ses dosyası gerekmez, hepsi oyun açılınca kodla üretilir (gürültü + sinüs).
/// Jam sonunda gerçek seslerle değiştirmek isterseniz: Clip() içindeki ilgili case'e bir AudioClip döndürün.
/// </summary>
public static class SoundBank
{
    public enum Sfx { Roll, Hit, Throw, SnowPile, Pickup, BuffUse, Break, Mine, Avalanche, Beep, BeepHigh, Fanfare, Land, Splat }

    const int Rate = 22050;
    static readonly Dictionary<Sfx, AudioClip> cache = new Dictionary<Sfx, AudioClip>();
    static System.Random rng = new System.Random(1234);

    static float masterVolume = 0.8f;
    // Çalmakta olan sesler: ayar değişince sesleri de hemen güncellensin.
    static readonly List<(AudioSource src, float baseVolume)> live = new List<(AudioSource, float)>();

    /// <summary>0-1 efekt sesi. Değişince çalmakta olan sesler de ANINDA kısılır/açılır.</summary>
    public static float MasterVolume
    {
        get => masterVolume;
        set
        {
            masterVolume = Mathf.Clamp01(value);
            for (int i = live.Count - 1; i >= 0; i--)
            {
                var e = live[i];
                if (!e.src) { live.RemoveAt(i); continue; }
                e.src.volume = e.baseVolume * masterVolume;
            }
        }
    }

    /// <summary>Konumlu ses (3B). position == null ise 2B (kulakta).</summary>
    public static void Play(Sfx sfx, Vector3? position, float volume = 1f, float pitch = 1f)
    {
        var clip = Clip(sfx);
        if (!clip) return;
        var go = new GameObject("Ses_" + sfx);
        var src = go.AddComponent<AudioSource>();
        src.clip = clip;
        src.volume = volume * MasterVolume;
        src.pitch = pitch;
        if (position.HasValue)
        {
            go.transform.position = position.Value;
            src.spatialBlend = 1f;
            src.minDistance = 6f;
            src.maxDistance = 80f;
            src.rolloffMode = AudioRolloffMode.Linear;
        }
        else src.spatialBlend = 0f;
        src.Play();
        Object.Destroy(go, clip.length / Mathf.Max(0.1f, pitch) + 0.1f);
        for (int i = live.Count - 1; i >= 0; i--) if (!live[i].src) live.RemoveAt(i);
        live.Add((src, volume));
    }

    public static AudioClip Clip(Sfx sfx)
    {
        if (cache.TryGetValue(sfx, out var c) && c) return c;
        c = Generate(sfx);
        cache[sfx] = c;
        return c;
    }

    // ---------------- Üretim ----------------

    static float Noise() => (float)(rng.NextDouble() * 2.0 - 1.0);

    static AudioClip Make(string name, float[] data, bool loop = false)
    {
        var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    static AudioClip Generate(Sfx sfx)
    {
        switch (sfx)
        {
            case Sfx.Roll: return Roll();
            case Sfx.Hit: return Thump(0.35f, 70f, 0.8f, 0.5f);
            case Sfx.Land: return Thump(0.25f, 90f, 0.5f, 0.6f);
            case Sfx.Throw: return Whoosh(0.28f);
            case Sfx.SnowPile: return Crunch(0.45f, 0.35f);
            case Sfx.Splat: return Crunch(0.25f, 0.6f);
            case Sfx.Break: return Crunch(0.6f, 0.9f);
            case Sfx.Pickup: return Arpeggio(new[] { 660f, 880f, 1320f }, 0.07f);
            case Sfx.BuffUse: return Sweep(300f, 1000f, 0.3f);
            case Sfx.Mine: return Ping(1500f, 0.5f);
            case Sfx.Avalanche: return Rumble(1.6f);
            case Sfx.Beep: return Tone(520f, 0.15f);
            case Sfx.BeepHigh: return Tone(1040f, 0.35f);
            case Sfx.Fanfare: return Arpeggio(new[] { 523f, 659f, 784f, 1046f, 784f, 1046f }, 0.11f);
        }
        return null;
    }

    /// <summary>Yuvarlanma: döngülü, alçak geçiren filtreli kahverengi gürültü (uçları yumuşak birleşir).</summary>
    static AudioClip Roll()
    {
        int n = Rate * 2;
        var d = new float[n];
        float b = 0f;
        for (int i = 0; i < n; i++)
        {
            b = Mathf.Clamp(b + Noise() * 0.06f, -1f, 1f) * 0.995f;
            d[i] = b;
        }
        // Döngü dikişi: son 0.2 sn başa karışsın
        int fade = Rate / 5;
        for (int i = 0; i < fade; i++)
        {
            float t = i / (float)fade;
            d[i] = d[i] * t + d[n - fade + i] * (1f - t);
        }
        var trimmed = new float[n - fade];
        System.Array.Copy(d, trimmed, trimmed.Length);
        Normalize(trimmed, 0.6f);
        return Make("Roll", trimmed, true);
    }

    static AudioClip Thump(float len, float freq, float noiseAmt, float vol)
    {
        int n = (int)(Rate * len);
        var d = new float[n];
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            float env = Mathf.Exp(-t * 14f);
            lp += (Noise() - lp) * 0.25f;
            d[i] = (Mathf.Sin(2f * Mathf.PI * freq * t * (1f - t)) * 0.9f + lp * noiseAmt) * env;
        }
        Normalize(d, vol);
        return Make("Thump", d);
    }

    static AudioClip Whoosh(float len)
    {
        int n = (int)(Rate * len);
        var d = new float[n];
        float lp = 0f, prev = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n;
            float env = Mathf.Sin(Mathf.PI * t);
            float x = Noise();
            lp += (x - lp) * Mathf.Lerp(0.05f, 0.4f, t);  // gittikçe tizleşen
            float hp = lp - prev; prev = lp;
            d[i] = (lp * 0.6f + hp * 2f) * env;
        }
        Normalize(d, 0.5f);
        return Make("Whoosh", d);
    }

    /// <summary>Kar çıtırtısı: kısa gürültü taneleri.</summary>
    static AudioClip Crunch(float len, float vol)
    {
        int n = (int)(Rate * len);
        var d = new float[n];
        float lp = 0f;
        int grain = 0;
        float grainAmp = 0f;
        for (int i = 0; i < n; i++)
        {
            if (grain-- <= 0)
            {
                grain = rng.Next(80, 600);
                grainAmp = (float)rng.NextDouble();
            }
            float t = i / (float)n;
            lp += (Noise() - lp) * 0.35f;
            d[i] = lp * grainAmp * (1f - t) * (1f - t);
        }
        Normalize(d, vol);
        return Make("Crunch", d);
    }

    static AudioClip Arpeggio(float[] notes, float noteLen)
    {
        int per = (int)(Rate * noteLen);
        var d = new float[per * notes.Length + Rate / 5];
        for (int k = 0; k < notes.Length; k++)
            for (int i = 0; i < per + Rate / 5 && k * per + i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Min(1f, t * 200f) * Mathf.Exp(-t * 9f);
                d[k * per + i] += (Mathf.Sin(2f * Mathf.PI * notes[k] * t) + 0.3f * Mathf.Sin(4f * Mathf.PI * notes[k] * t)) * env;
            }
        Normalize(d, 0.45f);
        return Make("Arp", d);
    }

    static AudioClip Sweep(float f0, float f1, float len)
    {
        int n = (int)(Rate * len);
        var d = new float[n];
        float phase = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n;
            phase += 2f * Mathf.PI * Mathf.Lerp(f0, f1, t * t) / Rate;
            d[i] = Mathf.Sin(phase) * Mathf.Sin(Mathf.PI * t);
        }
        Normalize(d, 0.4f);
        return Make("Sweep", d);
    }

    static AudioClip Ping(float freq, float len)
    {
        int n = (int)(Rate * len);
        var d = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            d[i] = (Mathf.Sin(2f * Mathf.PI * freq * t) + 0.5f * Mathf.Sin(2f * Mathf.PI * freq * 2.7f * t)) * Mathf.Exp(-t * 8f);
        }
        Normalize(d, 0.35f);
        return Make("Ping", d);
    }

    static AudioClip Rumble(float len)
    {
        int n = (int)(Rate * len);
        var d = new float[n];
        float lp = 0f, lp2 = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n;
            lp += (Noise() - lp) * 0.04f;
            lp2 += (lp - lp2) * 0.1f;
            d[i] = lp2 * Mathf.Sin(Mathf.PI * Mathf.Min(1f, t * 1.6f));
        }
        Normalize(d, 0.9f);
        return Make("Rumble", d);
    }

    static AudioClip Tone(float freq, float len)
    {
        int n = (int)(Rate * len);
        var d = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            float env = Mathf.Min(1f, t * 300f) * Mathf.Min(1f, (len - t) * 30f);
            d[i] = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * freq * t)) * 0.3f * env; // retro kare dalga
        }
        return Make("Tone", d);
    }

    static void Normalize(float[] d, float peak)
    {
        float max = 0.0001f;
        foreach (float v in d) max = Mathf.Max(max, Mathf.Abs(v));
        float k = peak / max;
        for (int i = 0; i < d.Length; i++) d[i] *= k;
    }
}
