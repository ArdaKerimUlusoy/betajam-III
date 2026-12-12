using System;
using UnityEngine;

public enum TrackSurface : byte { Kar, Buz, Camur }

[Serializable]
public struct SurfaceZone
{
    public float from, to;        // pist boyunca (m)
    public float latMin, latMax;  // merkezden yana (m), sol negatif
    public TrackSurface surface;
}

/// <summary>
/// Parkur pistinin omurgası (kurulum menüsü doldurur): merkez çizgisi, genişlik, checkpoint'ler, zemin bölgeleri.
/// - İlerleme: sıralama, buff dağılımı, güdümlü kartopu, çığ, bitiş sıralaması
/// - Düşme: pistin altına düşen top son checkpoint'e döner (GDD: %20 küçülür)
/// - Zemin: buz (hızlı, kaygan), çamur (erir, yavaş)
/// </summary>
public class TrackPath : MonoBehaviour
{
    public static TrackPath Instance { get; private set; }

    public float step = 2f;
    public Vector3[] points = new Vector3[0];
    public Vector3[] rights = new Vector3[0];
    public float[] widths = new float[0];
    public float[] yaws = new float[0];
    public float[] checkpoints = new float[0];
    public SurfaceZone[] zones = new SurfaceZone[0];
    public float finishDistance;

    [Tooltip("Pistin bu kadar altına inen top düşmüş sayılır (m).")]
    public float fallDepth = 18f;

    int sharedHint;

    public float Length => points.Length > 1 ? (points.Length - 1) * step : 0f;

    float lowestY = float.NaN;
    /// <summary>Pistin en alçak noktası (m).</summary>
    public float LowestY
    {
        get
        {
            if (float.IsNaN(lowestY))
            {
                lowestY = points.Length > 0 ? float.MaxValue : 0f;
                foreach (var p in points) lowestY = Mathf.Min(lowestY, p.y);
            }
            return lowestY;
        }
    }

    void OnEnable() => Instance = this;
    void OnDisable() { if (Instance == this) Instance = null; }

    // ---------------- Sorgular ----------------

    static float SqrH(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x, dz = a.z - b.z;
        return dx * dx + dz * dz;
    }

    /// <summary>En yakın örnek (yatay mesafe; ipucu etrafında arar, uzaksa tümünü tarar).</summary>
    public int Nearest(Vector3 p, ref int hint)
    {
        int n = points.Length;
        if (n == 0) return 0;
        hint = Mathf.Clamp(hint, 0, n - 1);
        int best = hint;
        float bestD = SqrH(points[hint], p);
        int lo = Mathf.Max(0, hint - 40), hi = Mathf.Min(n - 1, hint + 40);
        for (int i = lo; i <= hi; i++)
        {
            float d = SqrH(points[i], p);
            if (d < bestD) { bestD = d; best = i; }
        }
        if (bestD > 40f * 40f)
            for (int i = 0; i < n; i++)
            {
                float d = SqrH(points[i], p);
                if (d < bestD) { bestD = d; best = i; }
            }
        hint = best;
        return best;
    }

    Vector3 ForwardAt(int i)
    {
        int a = Mathf.Clamp(i, 0, points.Length - 2);
        return (points[a + 1] - points[a]).normalized;
    }

    public float Progress(Vector3 p) => Progress(p, ref sharedHint);

    public float Progress(Vector3 p, ref int hint)
    {
        if (points.Length < 2) return 0f;
        int i = Nearest(p, ref hint);
        float along = Vector3.Dot(p - points[i], ForwardAt(i));
        return Mathf.Clamp(i * step + Mathf.Clamp(along, -step, step), 0f, Length);
    }

    public float Lateral(Vector3 p, ref int hint)
    {
        if (points.Length == 0) return 0f;
        int i = Nearest(p, ref hint);
        return Vector3.Dot(p - points[i], rights[i]);
    }

    /// <summary>Bu noktada pistin gidiş yönü (derece).</summary>
    public float YawAt(Vector3 p, ref int hint)
    {
        if (yaws.Length == 0) return 0f;
        return yaws[Nearest(p, ref hint)];
    }

    public bool IsFallen(Vector3 p, ref int hint)
    {
        if (points.Length == 0) return false;
        int i = Nearest(p, ref hint);
        float below = points[i].y - p.y;
        float lat = Mathf.Abs(Vector3.Dot(p - points[i], rights[i]));
        bool outside = lat > widths[i] * 0.5f + 1.5f;
        return below > fallDepth || (outside && below > 6f);
    }

    /// <summary>Pistin dışına (yandan) düşmüş mü? Pist kenarından margin kadar ötede ve pistin altında.</summary>
    public bool IsOutside(Vector3 p, ref int hint, float margin)
    {
        if (points.Length == 0) return false;
        int i = Nearest(p, ref hint);
        float below = points[i].y - p.y;
        float lat = Mathf.Abs(Vector3.Dot(p - points[i], rights[i]));
        return lat > widths[i] * 0.5f + margin && below > 2f;
    }

    public TrackSurface SurfaceAt(Vector3 p, ref int hint)
    {
        if (zones.Length == 0 || points.Length < 2) return TrackSurface.Kar;
        int i = Nearest(p, ref hint);
        float d = i * step;
        float lat = Vector3.Dot(p - points[i], rights[i]);
        foreach (var z in zones)
            if (d >= z.from && d <= z.to && lat >= z.latMin && lat <= z.latMax) return z.surface;
        return TrackSurface.Kar;
    }

    /// <summary>Bu ilerlemeden önceki son checkpoint (yoksa başlangıç).</summary>
    public bool RespawnPoint(float progress, out Vector3 position, out float yaw)
    {
        position = Vector3.zero;
        yaw = 0f;
        if (points.Length == 0) return false;
        float cp = 0f;
        foreach (float c in checkpoints) if (c <= progress && c > cp) cp = c;
        int i = Mathf.Clamp(Mathf.RoundToInt(cp / step), 0, points.Length - 1);
        position = points[i];
        yaw = yaws[i];
        return true;
    }

    public Vector3 PointAt(float distance)
    {
        if (points.Length == 0) return Vector3.zero;
        float f = Mathf.Clamp(distance / step, 0f, points.Length - 1.001f);
        int i = Mathf.FloorToInt(f);
        return Vector3.Lerp(points[i], points[Mathf.Min(i + 1, points.Length - 1)], f - i);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        for (int i = 1; i < points.Length; i += 2) Gizmos.DrawLine(points[i - 1], points[i]);
        Gizmos.color = Color.green;
        foreach (float c in checkpoints) Gizmos.DrawWireSphere(PointAt(c) + Vector3.up, 1.5f);
    }
}
