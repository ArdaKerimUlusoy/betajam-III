using Unity.Netcode;

/// <summary>Engelin kırılma durumunu online'da herkese dağıtır (çevrimdışı sahnede etkisizdir).</summary>
public class ObstacleNetSync : NetworkBehaviour
{
    readonly NetworkVariable<bool> broken = new NetworkVariable<bool>(false);
    Obstacle obstacle;

    void Awake() => obstacle = GetComponent<Obstacle>();

    public override void OnNetworkSpawn()
    {
        broken.OnValueChanged += OnBrokenChanged;
        obstacle.SetBrokenLocal(broken.Value);
    }

    public override void OnNetworkDespawn() => broken.OnValueChanged -= OnBrokenChanged;

    void OnBrokenChanged(bool previous, bool current) => obstacle.SetBrokenLocal(current);

    public void ServerSetBroken(bool value)
    {
        if (!IsServer) return;
        broken.Value = value;
        obstacle.SetBrokenLocal(value);
    }
}
