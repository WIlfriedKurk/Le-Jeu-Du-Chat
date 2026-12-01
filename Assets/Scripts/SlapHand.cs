using UnityEngine;

/// <summary>
/// La main du joueur à l'écran : balancement en courant, puis pour une claque
/// élan vers l'arrière, frappe rapide en travers de l'écran (écrasée à l'impact) et retour.
/// </summary>
[RequireComponent(typeof(TagRunner))]
public class SlapHand : MonoBehaviour
{
    public Transform hand;
    public Camera cam;
    public PlayerInputSource input;
    public float cooldown = 0.5f;
    public float swingDuration = 0.28f;

    public static readonly Vector3 RestPos = new Vector3(0.36f, -0.3f, 0.6f);
    public static readonly Quaternion RestRot = Quaternion.Euler(8f, -12f, 0f);
    static readonly Vector3 WindPos = new Vector3(0.52f, -0.14f, 0.4f);
    static readonly Quaternion WindRot = Quaternion.Euler(-15f, 35f, -25f);
    static readonly Vector3 StrikePos = new Vector3(-0.14f, -0.12f, 0.88f);
    static readonly Quaternion StrikeRot = Quaternion.Euler(5f, -75f, 18f);
    static readonly Vector3 Squash = new Vector3(1.3f, 0.75f, 1.15f);
    const float HitWindowStart = 0.3f;
    const float HitWindowEnd = 0.65f;

    /// <summary>Moment de la dernière claque réussie (marqueur de touche dans l'interface).</summary>
    public float LastHitTime { get; private set; } = -10f;

    TagRunner runner;
    PlayerParkour parkour;
    AudioSource audioSrc;
    float swingT = -1f;
    float nextSlap;
    bool hitDone, hitLanded;

    void Awake()
    {
        runner = GetComponent<TagRunner>();
        parkour = GetComponent<PlayerParkour>();
        audioSrc = GetComponent<AudioSource>();
        if (audioSrc == null) audioSrc = gameObject.AddComponent<AudioSource>();
        audioSrc.playOnAwake = false;
        if (cam == null) cam = GetComponentInChildren<Camera>();
    }

    static float Ease(float t) => t * t * (3f - 2f * t);

    void Update()
    {
        var gm = TagGameManager.Instance;
        if (hand && hand.gameObject.activeSelf == runner.Eliminated) hand.gameObject.SetActive(!runner.Eliminated);
        if (runner.Eliminated) return;
        bool can = input != null && !runner.IsFrozen && (gm == null || gm.CanPlay);

        if (can && input.SlapDown && Time.time >= nextSlap)
        {
            swingT = 0f;
            hitDone = false;
            hitLanded = false;
            nextSlap = Time.time + cooldown;
            runner.SlapCount++;
            if (runner.visual) runner.visual.TriggerSwing();
            audioSrc.pitch = Random.Range(0.9f, 1.1f);
            audioSrc.PlayOneShot(Sfx.Whoosh, 0.35f);
        }

        if (hand == null) return;

        if (swingT >= 0f)
        {
            swingT += Time.deltaTime / swingDuration;
            float t = Mathf.Clamp01(swingT);

            // Fenêtre de touche : on teste à chaque image pendant toute la frappe (et pas sur une seule image),
            // ce qui rattrape une cible qui bouge vite ou une image lente
            if (!hitDone && t >= HitWindowStart && t <= HitWindowEnd)
            {
                var hit = Slap.TrySlap(runner, cam.transform.position, cam.transform.forward);
                if (hit != null) hitDone = true;
                if (hit != null)
                {
                    hitLanded = true;
                    LastHitTime = Time.time;
                    audioSrc.pitch = Random.Range(0.95f, 1.1f);
                    audioSrc.PlayOneShot(Sfx.Clap, 1f);
                    if (parkour) parkour.AddShake(1f);
                }
            }

            Vector3 pos;
            Quaternion rot;
            Vector3 sc = Vector3.one;
            if (t < 0.3f)
            {
                float k = Ease(t / 0.3f);
                pos = Vector3.Lerp(RestPos, WindPos, k);
                rot = Quaternion.Slerp(RestRot, WindRot, k);
            }
            else if (t < 0.55f)
            {
                float k = (t - 0.3f) / 0.25f;
                k *= k;
                pos = Vector3.Lerp(WindPos, StrikePos, k);
                rot = Quaternion.Slerp(WindRot, StrikeRot, k);
                sc = Vector3.Lerp(Vector3.one, hitLanded ? Squash : new Vector3(1.1f, 0.92f, 1.05f), k);
            }
            else
            {
                float k = Ease((t - 0.55f) / 0.45f);
                pos = Vector3.Lerp(StrikePos, RestPos, k);
                rot = Quaternion.Slerp(StrikeRot, RestRot, k);
                sc = Vector3.Lerp(hitLanded ? Squash : new Vector3(1.1f, 0.92f, 1.05f), Vector3.one, k);
            }
            hand.localPosition = pos;
            hand.localRotation = rot;
            hand.localScale = sc;
            if (swingT >= 1f) swingT = -1f;
        }
        else
        {
            float speed = parkour ? parkour.HorizontalSpeed : 0f;
            float run = Mathf.Clamp01(speed / 10f);
            float bob = Mathf.Sin(Time.time * 12f) * 0.018f * run + Mathf.Sin(Time.time * 2.5f) * 0.006f;
            float sway = Mathf.Cos(Time.time * 6f) * 0.012f * run;
            hand.localPosition = RestPos + new Vector3(sway, bob, 0f);
            hand.localRotation = RestRot * Quaternion.Euler(Mathf.Sin(Time.time * 12f) * 4f * run, 0f, 0f);
            hand.localScale = Vector3.one;
        }
    }
}
