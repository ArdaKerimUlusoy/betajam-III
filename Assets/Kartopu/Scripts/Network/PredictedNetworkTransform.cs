using Unity.Netcode.Components;

/// <summary>
/// NetworkTransform + istemci tahmini desteği. Host dışındaki oyuncu kendi topunu yerelde anında
/// hareket ettirirken (SnowballNetwork tahmini), ağdan gelen konumun bu makinede uygulanmasını durdurur.
/// Diğer oyuncuların topları ve host için normal NetworkTransform gibi çalışır.
/// </summary>
public class PredictedNetworkTransform : NetworkTransform
{
    /// <summary>true iken ağdan gelen konum/ölçek bu makinede uygulanmaz (yerel tahmin hareket ettirir).</summary>
    [System.NonSerialized] public bool SuspendApply;

    public override void OnUpdate()
    {
        if (SuspendApply) return;
        base.OnUpdate();
    }
}
