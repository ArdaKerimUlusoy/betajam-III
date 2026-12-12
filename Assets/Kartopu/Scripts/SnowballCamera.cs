using UnityEngine;

/// <summary>
/// 3. şahıs kamera: topun yönünün (heading) arkasından takip eder.
/// Top büyüdükçe uzaklaşır, hızlandıkça FOV hafifçe açılır.
/// </summary>
[RequireComponent(typeof(Camera))]
public class SnowballCamera : MonoBehaviour
{
    public SnowballController target;

    [Header("Konum")]
    public float distance = 5.5f;
    public float height = 2.2f;
    public float lookHeight = 0.6f;
    public float lookAhead = 2f;
    [Range(0f, 1f), Tooltip("Top büyüyünce kameranın ne kadar uzaklaşacağı (0 = hiç, 1 = boyutla orantılı).")]
    public float sizeInfluence = 0.45f;

    [Header("Yumuşatma")]
    public float positionSharpness = 14f;
    public float rotationSharpness = 12f;

    [Header("Hız hissi")]
    public float baseFov = 60f;
    public float maxFovBoost = 14f;
    [Tooltip("Top büyüdükçe eklenen görüş açısı (büyük top da hızlı hissettirsin).")]
    public float sizeFovBoost = 8f;

    [Header("Sarsıntı")]
    public float maxShake = 0.6f;

    public static SnowballCamera Main { get; private set; }

    Camera cam;
    Vector3 smoothedForward = Vector3.forward;
    Vector3 smoothPosition;
    float shake;

    void Awake() => Main = this;

    /// <summary>Kamerayı salla (0.1 hafif, 1 sert). Sadece takip edilen top için çağrılmalı.</summary>
    public void AddShake(float amount) => shake = Mathf.Min(1f, shake + amount);

    void Start()
    {
        cam = GetComponent<Camera>();
        if (!target) return;
        smoothedForward = target.Forward;
        transform.position = smoothPosition = DesiredPosition();
        LookAtTarget();
    }

    /// <summary>Online'da kendi topum doğunca çağrılır.</summary>
    public void SetTarget(SnowballController newTarget)
    {
        target = newTarget;
        if (!target) return;
        if (!cam) cam = GetComponent<Camera>();
        smoothedForward = target.Forward;
        transform.position = smoothPosition = DesiredPosition();
        LookAtTarget();
    }

    void LateUpdate()
    {
        if (!target) return;
        float dt = Time.deltaTime;

        smoothedForward = Vector3.Slerp(smoothedForward, target.Forward, 1f - Mathf.Exp(-rotationSharpness * dt));
        smoothPosition = Vector3.Lerp(smoothPosition, DesiredPosition(), 1f - Mathf.Exp(-positionSharpness * dt));
        transform.position = smoothPosition;
        LookAtTarget();

        if (shake > 0f)
        {
            float a = shake * shake * maxShake;
            float nt = Time.time * 25f;
            transform.position += transform.right * (Mathf.PerlinNoise(nt, 0f) - 0.5f) * 2f * a
                                + transform.up * (Mathf.PerlinNoise(0f, nt) - 0.5f) * 2f * a;
            shake = Mathf.Max(0f, shake - dt * 2.5f);
        }

        float t = Mathf.Clamp01(target.Speed / Mathf.Max(0.01f, target.baseMaxSpeed));
        float sizeT = Mathf.InverseLerp(1f, 3f, target.CurrentSize);
        cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, baseFov + maxFovBoost * t + sizeFovBoost * sizeT, 1f - Mathf.Exp(-3f * dt));
    }

    float SizeScale => Mathf.Lerp(1f, target.CurrentSize, sizeInfluence);

    Vector3 DesiredPosition()
    {
        float s = SizeScale;
        return target.transform.position - smoothedForward * distance * s + Vector3.up * height * s;
    }

    void LookAtTarget()
    {
        Vector3 look = target.transform.position + Vector3.up * lookHeight * SizeScale + smoothedForward * lookAhead;
        transform.rotation = Quaternion.LookRotation(look - transform.position, Vector3.up);
    }
}
