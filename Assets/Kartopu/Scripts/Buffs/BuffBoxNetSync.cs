using Unity.Netcode;

/// <summary>Buff kutusunun durumunu online'da dağıtır.</summary>
public class BuffBoxNetSync : NetworkBehaviour
{
    readonly NetworkVariable<bool> available = new NetworkVariable<bool>(true);
    BuffBox box;

    void Awake() => box = GetComponent<BuffBox>();

    public override void OnNetworkSpawn()
    {
        available.OnValueChanged += OnChanged;
        box.ApplyAvailable(available.Value);
    }

    public override void OnNetworkDespawn() => available.OnValueChanged -= OnChanged;

    void OnChanged(bool previous, bool current) => box.ApplyAvailable(current);

    public void ServerSetAvailable(bool value)
    {
        if (!IsServer) return;
        available.Value = value;
        box.ApplyAvailable(value);
    }
}
