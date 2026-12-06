using UnityEngine;

/// <summary>
/// Animation du personnage vu par les autres : respiration, inclinaison en courant, accroupi,
/// clignement des yeux et main flottante (balancement, élan puis claque).
/// </summary>
public class RunnerVisual : MonoBehaviour
{
    public Transform body;   // corps + yeux + oreilles
    public Transform hand;   // la main flottante (enfant de la racine)
    public Transform[] eyes; // pivots des yeux, pour le clignement
    public GameObject sign;  // panneau à texte (optionnel)
    public GameObject bomb;  // bombe au-dessus de la tête (mode Bombe)
    public Renderer bombLight;

    float hitT = -1f;
    float bombBlink;

    /// <summary>Petit écrasement quand on reçoit une claque.</summary>
    public void Hit() { hitT = 0f; }

    /// <summary>Affiche la bombe ; fuse01 = temps restant (1 → 0), la lumière clignote de plus en plus vite.</summary>
    public void SetBomb(bool on, float fuse01)
    {
        if (bomb == null) return;
        if (bomb.activeSelf != on) bomb.SetActive(on);
        if (!on || bombLight == null) return;
        float rate = Mathf.Lerp(14f, 2.5f, Mathf.Clamp01(fuse01));
        bombBlink += Time.deltaTime * rate;
        bool lit = Mathf.Repeat(bombBlink, 1f) < 0.5f;
        bombLight.enabled = lit;
        bomb.transform.localScale = Vector3.one * (1f + (lit ? 0.08f : 0f) * (1.5f - fuse01));
    }

    public static readonly Vector3 HandRest = new Vector3(0.62f, 1.12f, 0.2f);
    /// <summary>Écart de la main pour les corps larges (1 = corps classique).</summary>
    public float handSpread = 1f;
    static readonly Vector3 HandWind = new Vector3(0.78f, 1.45f, -0.2f);
    static readonly Vector3 HandStrike = new Vector3(-0.3f, 1.3f, 0.75f);
    static readonly Quaternion RotWind = Quaternion.Euler(-20f, 40f, -25f);
    static readonly Quaternion RotStrike = Quaternion.Euler(10f, -75f, 15f);
    static readonly Vector3 Squash = new Vector3(1.25f, 0.8f, 1.15f);

    public const float SlapDuration = 0.32f;

    float slapT = -1f;
    Vector3 lastPos;
    float speed;
    float scaleY = 1f;
    float phase;
    float blinkAt, blinkT = -1f;
    Vector3[] eyeBase;

    public bool Crouched { get; private set; }

    public void TriggerSwing() { slapT = 0f; }
    public void SetCrouched(bool c) { Crouched = c; }

    void Start()
    {
        lastPos = transform.position;
        phase = Random.value * 10f;
        blinkAt = Time.time + Random.Range(1f, 4f);
        if (eyes != null)
        {
            eyeBase = new Vector3[eyes.Length];
            for (int i = 0; i < eyes.Length; i++) eyeBase[i] = eyes[i] ? eyes[i].localScale : Vector3.one;
        }
    }

    static float Ease(float t) => t * t * (3f - 2f * t);

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        Vector3 d = transform.position - lastPos;
        d.y = 0f;
        speed = Mathf.Lerp(speed, d.magnitude / dt, Mathf.Min(1f, 10f * dt));
        lastPos = transform.position;
        float run = Mathf.Clamp01(speed / 9f);

        // Corps : accroupi, respiration, inclinaison vers l'avant en courant
        if (body)
        {
            scaleY = Mathf.Lerp(scaleY, Crouched ? 0.55f : 1f, Mathf.Min(1f, 12f * dt));
            float breathe = 1f + Mathf.Sin(Time.time * 2.2f + phase) * 0.018f * (1f - run);
            if (hitT >= 0f)
            {
                hitT += dt / 0.3f;
                breathe *= 1f - Mathf.Sin(Mathf.Clamp01(hitT) * Mathf.PI) * 0.25f;
                if (hitT >= 1f) hitT = -1f;
            }
            body.localScale = new Vector3(1f / Mathf.Sqrt(breathe), scaleY * breathe, 1f / Mathf.Sqrt(breathe));
            body.localRotation = Quaternion.Euler(run * 10f, 0f, Mathf.Sin(Time.time * 10f) * 3f * run);
        }

        // Main flottante
        if (hand)
        {
            Vector3 rest = new Vector3(HandRest.x * handSpread, HandRest.y * scaleY, HandRest.z);
            Vector3 pos;
            Quaternion rot;
            Vector3 sc = Vector3.one;
            if (slapT >= 0f)
            {
                slapT += dt / SlapDuration;
                float t = Mathf.Clamp01(slapT);
                if (t < 0.3f)
                {
                    float k = Ease(t / 0.3f);
                    pos = Vector3.Lerp(rest, HandWind, k);
                    rot = Quaternion.Slerp(Quaternion.identity, RotWind, k);
                }
                else if (t < 0.55f)
                {
                    float k = (t - 0.3f) / 0.25f;
                    k *= k;
                    pos = Vector3.Lerp(HandWind, HandStrike, k);
                    rot = Quaternion.Slerp(RotWind, RotStrike, k);
                    sc = Vector3.Lerp(Vector3.one, Squash, k);
                }
                else
                {
                    float k = Ease((t - 0.55f) / 0.45f);
                    pos = Vector3.Lerp(HandStrike, rest, k);
                    rot = Quaternion.Slerp(RotStrike, Quaternion.identity, k);
                    sc = Vector3.Lerp(Squash, Vector3.one, k);
                }
                if (slapT >= 1f) slapT = -1f;
            }
            else
            {
                pos = rest + new Vector3(0f, Mathf.Sin(Time.time * 3f + phase) * 0.05f, Mathf.Sin(Time.time * 10f) * 0.16f * run);
                rot = Quaternion.Euler(Mathf.Sin(Time.time * 10f) * 18f * run, Mathf.Sin(Time.time * 1.7f + phase) * 8f, 0f);
            }
            hand.localPosition = pos;
            hand.localRotation = rot;
            hand.localScale = sc;
        }

        // Clignement des yeux
        if (eyes != null && eyeBase != null)
        {
            if (blinkT < 0f && Time.time >= blinkAt) blinkT = 0f;
            if (blinkT >= 0f)
            {
                blinkT += dt / 0.14f;
                float s = 1f - Mathf.Sin(Mathf.Clamp01(blinkT) * Mathf.PI) * 0.9f;
                for (int i = 0; i < eyes.Length; i++)
                    if (eyes[i]) eyes[i].localScale = new Vector3(eyeBase[i].x, eyeBase[i].y * s, eyeBase[i].z);
                if (blinkT >= 1f)
                {
                    blinkT = -1f;
                    blinkAt = Time.time + Random.Range(2f, 5f);
                }
            }
        }
    }
}
