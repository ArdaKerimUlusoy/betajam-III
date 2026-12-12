using System.Collections.Generic;
using UnityEngine;

/// <summary>Yarıştaki ilerleme ve canlı sıralama (buff dağılımı, güdümlü kartopu, çığ, yakalama bonusu için).</summary>
public static class RaceProgress
{
    /// <summary>Pist boyunca kat edilen yol (m). Büyük = daha önde.</summary>
    public static float Of(Vector3 position)
    {
        if (TrackPath.Instance) return TrackPath.Instance.Progress(position);
        if (FinishLine.Instance) return FinishLine.Instance.Progress(position);
        return position.z;
    }

    static readonly List<SnowballController> sorted = new List<SnowballController>();

    /// <summary>Öndeki birinci 1 olmak üzere sıralı liste.</summary>
    public static List<SnowballController> Standings()
    {
        sorted.Clear();
        foreach (var b in SnowballController.All) if (b && b.isActiveAndEnabled) sorted.Add(b);
        sorted.Sort((a, b) => Of(b.transform.position).CompareTo(Of(a.transform.position)));
        return sorted;
    }

    /// <summary>Canlı sıra (1 = önde). Toplam oyuncu sayısını da verir.</summary>
    public static int Rank(SnowballController ball, out int total)
    {
        var list = Standings();
        total = list.Count;
        int i = list.IndexOf(ball);
        return i < 0 ? total : i + 1;
    }

    /// <summary>Hemen önümdeki oyuncu (yoksa null).</summary>
    public static SnowballController Ahead(SnowballController ball)
    {
        var list = Standings();
        int i = list.IndexOf(ball);
        return i > 0 ? list[i - 1] : null;
    }

    /// <summary>Birinci (ben birinciysem null).</summary>
    public static SnowballController Leader(SnowballController ball)
    {
        var list = Standings();
        if (list.Count == 0 || list[0] == ball) return null;
        return list[0];
    }
}
