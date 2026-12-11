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
    public float sizeInfluence = 0.8f;

    [Header("Yumuşatma")]
    public float positionSharpness = 10f;
    public float rotationSharpness = 4f;

    [Header("Hız hissi")]
    public float baseFov = 60f;
    public float maxFovBoost = 12f;

    Camera cam;
    Vector3 smoothedForward = Vector3.forward;

    void Start()
    {
        cam = GetComponent<Camera>();
        if (!target) return;
        smoothedForward = target.Forward;
        transform.position = DesiredPosition();
        LookAtTarget();
    }

    /// <summary>Online'da kendi topum doğunca çağrılır.</summary>
    public void SetTarget(SnowballController newTarget)
    {
        target = newTarget;
        if (!target) return;
        if (!cam) cam = GetComponent<Camera>();
        smoothedForward = target.Forward;
        transform.position = DesiredPosition();
        LookAtTarget();
    }

    void LateUpdate()
    {
        if (!target) return;
        float dt = Time.deltaTime;

        smoothedForward = Vector3.Slerp(smoothedForward, target.Forward, 1f - Mathf.Exp(-rotationSharpness * dt));
        transform.position = Vector3.Lerp(transform.position, DesiredPosition(), 1f - Mathf.Exp(-positionSharpness * dt));
        LookAtTarget();

        float t = Mathf.Clamp01(target.Speed / Mathf.Max(0.01f, target.baseMaxSpeed));
        cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, baseFov + maxFovBoost * t, 1f - Mathf.Exp(-3f * dt));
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
