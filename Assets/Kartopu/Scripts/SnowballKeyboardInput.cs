using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Oyuncu girdisi: telefon kumandası (PhoneLink) bağlıysa onu, değilse klavyeyi kullanır.
/// Kontrolcü girdinin nereden geldiğini bilmez.
/// Yeni Input System ve eski Input Manager ile çalışır.
/// </summary>
[RequireComponent(typeof(SnowballController))]
public class SnowballKeyboardInput : MonoBehaviour
{
    [Tooltip("R: sıfırla (online: sadece lobide), G: %15 büyüt, H: %15 küçült (test için).")]
    public bool debugKeys = true;

    SnowballController ball;
    SnowballNetwork net;   // online prefab'da var, çevrimdışı sahnede yok
    SnowballThrower thrower;
    SnowballBuffs buffs;
    SnowballSwallow swallow;

    void Awake()
    {
        ball = GetComponent<SnowballController>();
        net = GetComponent<SnowballNetwork>();
        thrower = GetComponent<SnowballThrower>();
        if (!thrower) thrower = gameObject.AddComponent<SnowballThrower>();
        buffs = GetComponent<SnowballBuffs>();
        if (!buffs) buffs = gameObject.AddComponent<SnowballBuffs>();
        if (!GetComponent<SnowballFX>()) gameObject.AddComponent<SnowballFX>();
        if (!GetComponent<BuffFX>()) gameObject.AddComponent<BuffFX>();
        if (!GetComponent<SnowballFace>()) gameObject.AddComponent<SnowballFace>();
        if (!GetComponent<GrowthFX>()) gameObject.AddComponent<GrowthFX>();
        if (!GetComponent<PhoneHaptics>()) gameObject.AddComponent<PhoneHaptics>();
        swallow = GetComponent<SnowballSwallow>();
        if (!swallow) swallow = gameObject.AddComponent<SnowballSwallow>();
        if (!GetComponent<SnowballCosmetics>()) gameObject.AddComponent<SnowballCosmetics>();
    }

    void Update()
    {
        bool online = net != null;
        if (online && (!net.IsSpawned || !net.IsOwner)) return; // sadece kendi topumu yönetirim

        bool left, right, up, down, reset, grow, shrink, fire, useBuff;
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        if (kb == null) return;
        left = kb.aKey.isPressed || kb.leftArrowKey.isPressed;
        right = kb.dKey.isPressed || kb.rightArrowKey.isPressed;
        up = kb.wKey.isPressed || kb.upArrowKey.isPressed;
        down = kb.sKey.isPressed || kb.downArrowKey.isPressed;
        reset = kb.rKey.wasPressedThisFrame;
        fire = kb.spaceKey.wasPressedThisFrame;
        useBuff = kb.qKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame;
        grow = kb.gKey.wasPressedThisFrame;
        shrink = kb.hKey.wasPressedThisFrame;
#else
        left = Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow);
        right = Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow);
        up = Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow);
        down = Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow);
        reset = Input.GetKeyDown(KeyCode.R);
        fire = Input.GetKeyDown(KeyCode.Space);
        useBuff = Input.GetKeyDown(KeyCode.Q) || Input.GetKeyDown(KeyCode.E);
        grow = Input.GetKeyDown(KeyCode.G);
        shrink = Input.GetKeyDown(KeyCode.H);
#endif
        float steer = (right ? 1f : 0f) - (left ? 1f : 0f);
        float throttle = (up ? 1f : 0f) - (down ? 1f : 0f);

        // Telefon bağlıysa onu kullan; bir tuşa basılırsa klavye öncelikli (GDD: klavye yedek).
        var phone = PhoneLink.Instance;
        bool keyHeld = left || right || up || down;
        if (phone != null && phone.IsActive && !keyHeld)
        {
            steer = phone.Steer;
            throttle = phone.Throttle;
        }
        // Host telefonumu doğrudan alıyorsa butonları o işler; ben de gönderirsem iki kez atılır.
        bool direct = online && net.PhoneDirect;
        if (phone != null && phone.FirePressed && !direct) fire = true;
        if (phone != null && phone.BuffPressed && !direct) useBuff = true;
        int shakes = phone != null && !direct ? phone.Shakes : 0;

        if (online)
        {
            net.SubmitInput(steer, throttle);
            if (fire) net.RequestThrowRpc();
            if (useBuff) net.RequestUseBuffRpc();
            if (shakes > 0) net.RequestStruggleRpc(shakes);
            if (!debugKeys) return;
            if (reset) net.RequestResetRpc();
            if (grow) net.RequestGrowRpc(0.15f);
            if (shrink) net.RequestGrowRpc(-0.15f);
            return;
        }

        ball.SetInput(steer, throttle);
        if (swallow.IsCaptive)
        {
            // Yutulmuşken: sallamak ve tuşlar kurtulmaya çalışmak demek
            int n = shakes + (fire ? 1 : 0) + (useBuff ? 1 : 0);
            if (n > 0) swallow.ServerStruggle(n);
            return;
        }
        if (fire) thrower.TryThrow();
        if (useBuff) buffs.Use();
        if (!debugKeys) return;
        if (reset) ball.ResetBall();
        if (grow) ball.Grow(0.15f);
        if (shrink) ball.Shrink(0.15f);
    }
}
