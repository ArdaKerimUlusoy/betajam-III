using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Karda oluk: top yuvarlandığı yerde karı silip süpürmüş gibi kalıcı bir çukur bırakır.
/// Kar tamamen kalkmaz: ortası hafif gölgeli/mavimsi (bastırılmış kar), iki yanında kabarmış kar setleri.
/// Gerçek bir çukur kazmak yerine ışık + renk ile derinlik hissi verilir (pist zemini değişmez, fizik etkilenmez).
/// Her makinede yerel çizilir, ağ trafiği yok. Yarış başında RaceManager hepsini temizler.
/// </summary>
public class SnowGroove
{
    static readonly List<SnowGroove> all = new List<SnowGroove>();
    static Material material;

    const int SectionsPerChunk = 300;
    const float MinStep = 0.35f;

    // Kesit: dış kenar, set tepesi, iç duvar, taban, iç duvar, set tepesi, dış kenar
    static readonly float[] Lat = { -1.30f, -1.0f, -0.6f, 0f, 0.6f, 1.0f, 1.30f };
    static readonly float[] Lift = { 0.0f, 1.0f, 0.15f, 0.05f, 0.15f, 1.0f, 0.0f };
    static readonly float[] NormalTilt = { -0.6f, 0f, 0.9f, 0f, -0.9f, 0f, 0.6f };
    static readonly Color[] Shade =
    {
        new Color(1f, 1f, 1f), new Color(1f, 1f, 1f), new Color(0.82f, 0.87f, 0.95f),
        new Color(0.74f, 0.80f, 0.91f), new Color(0.82f, 0.87f, 0.95f), new Color(1f, 1f, 1f), new Color(1f, 1f, 1f)
    };

    class Chunk
    {
        public GameObject go;
        public Mesh mesh;
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector3> n = new List<Vector3>();
        public readonly List<Color> c = new List<Color>();
        public readonly List<int> t = new List<int>();
        public int sections;
    }

    readonly List<Chunk> chunks = new List<Chunk>();
    Chunk current;
    bool connected;
    Vector3 lastPoint;

    public SnowGroove() => all.Add(this);

    /// <summary>Herkesin olukları silinir (yeni yarış).</summary>
    public static void ClearAll()
    {
        foreach (var g in all) g.Clear();
    }

    public void Dispose()
    {
        Clear();
        all.Remove(this);
    }

    public void Clear()
    {
        foreach (var ch in chunks)
        {
            if (ch.mesh) Object.Destroy(ch.mesh);
            if (ch.go) Object.Destroy(ch.go);
        }
        chunks.Clear();
        current = null;
        connected = false;
    }

    /// <summary>İz kopsun (top havalandı ya da ışınlandı).</summary>
    public void Break() => connected = false;

    /// <summary>Top yerdeyken her kare çağrılır: yeterince ilerlediyse yeni kesit ekler.</summary>
    public void Add(Vector3 groundPoint, Vector3 groundNormal, Vector3 moveDir, float width)
    {
        if (connected && (groundPoint - lastPoint).sqrMagnitude < MinStep * MinStep) return;
        Vector3 right = Vector3.Cross(groundNormal, moveDir);
        if (right.sqrMagnitude < 0.0001f) return;
        right.Normalize();

        if (current == null || current.sections >= SectionsPerChunk) NewChunk();
        float half = width * 0.5f;
        float rimH = width * 0.07f;
        Vector3 basePoint = groundPoint + groundNormal * 0.015f;

        int start = current.v.Count;
        for (int k = 0; k < Lat.Length; k++)
        {
            current.v.Add(basePoint + right * (Lat[k] * half) + groundNormal * (Lift[k] * rimH));
            current.n.Add((groundNormal + right * NormalTilt[k]).normalized);
            current.c.Add(Shade[k]);
        }
        if (connected && current.sections > 0)
        {
            int prev = start - Lat.Length;
            for (int k = 0; k < Lat.Length - 1; k++)
            {
                int a = prev + k, b = prev + k + 1, c = start + k, d = start + k + 1;
                current.t.Add(a); current.t.Add(c); current.t.Add(b);
                current.t.Add(b); current.t.Add(c); current.t.Add(d);
            }
        }
        current.sections++;
        connected = true;
        lastPoint = groundPoint;

        current.mesh.SetVertices(current.v);
        current.mesh.SetNormals(current.n);
        current.mesh.SetColors(current.c);
        current.mesh.SetTriangles(current.t, 0);
        current.mesh.RecalculateBounds();
    }

    void NewChunk()
    {
        // Yeni parça öncekinin son kesitinden devam etsin (boşluk kalmasın)
        var prev = current;
        current = new Chunk();
        current.go = new GameObject("KarOlugu");
        current.mesh = new Mesh { name = "KarOlugu" };
        current.mesh.MarkDynamic();
        current.go.AddComponent<MeshFilter>().sharedMesh = current.mesh;
        var r = current.go.AddComponent<MeshRenderer>();
        r.sharedMaterial = Material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        chunks.Add(current);

        if (prev != null && connected && prev.v.Count >= Lat.Length)
        {
            int s = prev.v.Count - Lat.Length;
            for (int k = 0; k < Lat.Length; k++)
            {
                current.v.Add(prev.v[s + k]); current.n.Add(prev.n[s + k]); current.c.Add(prev.c[s + k]);
            }
            current.sections = 1;
        }
    }

    static Material Material => material ? material : material = FxMaterials.Groove;
}
