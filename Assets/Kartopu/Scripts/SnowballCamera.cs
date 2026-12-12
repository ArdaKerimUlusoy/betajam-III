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

    float fovKick;
    /// <summary>Anlık görüş açısı vuruşu (derece), kendiliğinden söner. Buff kullanınca "fırlama" hissi.</summary>
    public void FovKick(float degrees) => fovKick = Mathf.Max(fovKick, degrees);
    /// <summary>Süren ek görüş açısı (Turbo boyunca).</summary>
    [System.NonSerialized] public float extraFov;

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

    // ---------------- Yarış başı kamera turu ----------------

    float introT, introDur;
    bool introActive;
    Vector3 introEndOffset;
    public bool IntroPlaying => introActive;

    /// <summary>
    /// Geri sayımdan önce: kamera pistin ilerisinden yüksekten başlar, pistin üstünden süzülerek oyunculara iner,
    /// sonra topun etrafında dönüp arkasına yerleşir.
    /// </summary>
    public void PlayIntro(float seconds)
    {
        if (!target || !TrackPath.Instance || seconds < 0.5f) return;
        introDur = seconds;
        introT = 0f;
        introActive = true;
    }

    public void StopIntro()
    {
        if (!introActive) return;
        introActive = false;
        if (!target) return;
        smoothedForward = target.Forward;
        smoothPosition = transform.position;
    }

    void UpdateIntro(float dt)
    {
        var path = TrackPath.Instance;
        introT += dt;
        float k = introT / introDur;
        if (k >= 1f || !path) { StopIntro(); return; }

        Vector3 ball = target.transform.position;
        Vector3 focus = ball + Vector3.up * 1f;
        float d0 = path.Progress(ball);
        const float split = 0.72f;
        if (k < split)
        {
            float a = Mathf.SmoothStep(0f, 1f, k / split);
            float d = Mathf.Lerp(d0 + 260f, d0 + 14f, a);
            Vector3 p = path.PointAt(d);
            Vector3 ahead = path.PointAt(d + 2f) - p;
            Vector3 right = Vector3.Cross(Vector3.up, ahead.sqrMagnitude > 0.0001f ? ahead.normalized : Vector3.forward);
            Vector3 pos = p + Vector3.up * Mathf.Lerp(40f, 7f, a) + right * Mathf.Sin(a * Mathf.PI) * 16f;
            transform.position = pos;
            // Önce pistin aşağısına (gelecek yola), sonra oyunculara bak
            Vector3 lookDown = path.PointAt(d + 40f);
            transform.rotation = Quaternion.LookRotation(Vector3.Lerp(lookDown, focus, Mathf.SmoothStep(0f, 1f, a * 1.3f)) - pos, Vector3.up);
            introEndOffset = pos - ball;
            cam.fieldOfView = baseFov + 6f;
        }
        else
        {
            // Topun etrafında dönerek normal takip konumuna in
            float b = Mathf.SmoothStep(0f, 1f, (k - split) / (1f - split));
            smoothedForward = target.Forward;
            Vector3 endOffset = DesiredPosition() - ball;
            Vector3 off = Vector3.Slerp(introEndOffset, endOffset, b);
            transform.position = ball + off;
            Quaternion from = Quaternion.LookRotation(focus - transform.position, Vector3.up);
            Vector3 normalLook = ball + Vector3.up * lookHeight * SizeScale + smoothedForward * lookAhead;
            Quaternion to = Quaternion.LookRotation(normalLook - transform.position, Vector3.up);
            transform.rotation = Quaternion.Slerp(from, to, b);
            cam.fieldOfView = Mathf.Lerp(baseFov + 6f, baseFov, b);
        }
    }

    [Tooltip("Kamera topun baktığı yön ile gerçekten gittiği yön arasında bu oranda gidiş yönünü izler (1 = sadece gidiş). " +
             "Direksiyon (özellikle telefon eğimi) kamerayı değil topu döndürsün diye.")]
    [Range(0f, 1f)] public float velocityFollow = 0.6f;

    /// <summary>Kameranın arkasına geçtiği yön: topun gidişi ağırlıklı (direksiyon kamerayı savurmaz).</summary>
    Vector3 CamForward()
    {
        Vector3 f = target.Forward;
        Vector3 v = target.CurrentVelocity;
        v.y = 0f;
        float sp = v.magnitude;
        if (sp < 2f) return f;
        float w = velocityFollow * Mathf.InverseLerp(2f, 6f, sp);
        return Vector3.Slerp(f, v / sp, w);
    }

    void LateUpdate()
    {
        if (!target) return;
        float dt = Time.deltaTime;
        if (introActive) { UpdateIntro(dt); return; }

        smoothedForward = Vector3.Slerp(smoothedForward, CamForward(), 1f - Mathf.Exp(-rotationSharpness * dt));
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
        fovKick = Mathf.MoveTowards(fovKick, 0f, dt * 18f);
        float goal = baseFov + maxFovBoost * t + sizeFovBoost * sizeT + extraFov + fovKick;
        float rate = fovKick > 0.01f ? 14f : 3f; // vuruşta hızlı aç, sonra yumuşak dön
        cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, goal, 1f - Mathf.Exp(-rate * dt));
    }

    float SizeScale => Mathf.Lerp(1f, target.CurrentSize, sizeInfluence);

    Vector3 DesiredPosition()
    {
        float s = SizeScale;
        Vector3 p = target.transform.position;
        float h = height * s;
        // Alçak tavanlı tünel: kamera tavanın üstüne çıkmasın, topun hemen arkasına insin
        if (Physics.Raycast(p, Vector3.up, out RaycastHit hit, h + target.Radius + 0.6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            float room = Mathf.Max(0.15f, hit.distance - 0.35f);
            if (room < h) { s *= Mathf.Lerp(0.8f, 1f, room / h); h = room; }
        }
        return p - smoothedForward * distance * s + Vector3.up * h;
    }

    void LookAtTarget()
    {
        Vector3 look = target.transform.position + Vector3.up * lookHeight * SizeScale + smoothedForward * lookAhead;
        transform.rotation = Quaternion.LookRotation(look - transform.position, Vector3.up);
    }
}
