using System.Collections.Generic;
using UnityEngine;

/// <summary>Un participant (joueur local, joueur distant ou bot) : rôle de chat, scores, recul.</summary>
public class TagRunner : MonoBehaviour
{
    public static readonly List<TagRunner> All = new List<TagRunner>();

    public string displayName = "Coureur";
    [Tooltip("Vrai pour un humain (local ou en ligne), faux pour un bot")]
    public bool isPlayer;
    public Color baseColor = Color.white;
    public int colorIndex;
    public CharacterLook look;
    public Renderer[] bodyRenderers;
    public GameObject itMarker;
    public RunnerVisual visual;

    // Réseau et identification
    [HideInInspector] public int netId = -1;
    [HideInInspector] public int ownerId = -1;   // -1 = bot, 0 = hôte, >0 = client
    [HideInInspector] public bool IsLocalHuman;
    [HideInInspector] public int SpawnSeq, LastImpulseSeq, SlapCount, HitCount;

    [HideInInspector] public string signText = "";

    /// <summary>Mode Bombe : le coureur a explosé et regarde la partie.</summary>
    public bool Eliminated { get; private set; }
    [HideInInspector] public int EliminatedOrder;
    public bool Alive => !Eliminated;

    public static IEnumerable<TagRunner> Living
    {
        get { foreach (var r in All) if (r != null && !r.Eliminated) yield return r; }
    }

    public void SetEliminated(bool value)
    {
        if (Eliminated == value) return;
        Eliminated = value;
        if (value) SetIt(false, null, 0f);
        if (visual)
        {
            if (visual.body) visual.body.gameObject.SetActive(!value);
            if (visual.hand) visual.hand.gameObject.SetActive(!value);
            if (visual.sign) visual.sign.SetActive(!value && look.sign);
        }
        if (itMarker && value) itMarker.SetActive(false);
        var cc = GetComponent<CharacterController>();
        if (cc) cc.enabled = !value;
    }

    public bool IsIt { get; private set; }
    public TagRunner LastTagger { get; private set; }
    public float NoTagBackUntil { get; set; }

    [HideInInspector] public float FreeTime;   // secondes sans être chat
    [HideInInspector] public float ItTime;     // secondes passées chat
    [HideInInspector] public int TagsMade;
    [HideInInspector] public int TimesTagged;

    // Mode Parkour : checkpoints passés, temps d'arrivée (-1 = pas encore arrivé), point de départ
    [HideInInspector] public int Checkpoint;
    [HideInInspector] public float FinishTime = -1f;
    [HideInInspector] public Vector3 StartPos;
    [HideInInspector] public float StartYaw;
    public bool Finished => FinishTime >= 0f;
    /// <summary>Moment (temps de manche) où ce coureur a pris son départ : recommencer remet son chrono à zéro.</summary>
    [HideInInspector] public float RaceOffset;
    /// <summary>Le chrono du parcours ne part qu'au premier mouvement du coureur.</summary>
    [HideInInspector] public bool RaceStarted;

    float frozenUntil;
    Vector3 pendingImpulse;
    float flashUntil;
    bool wasFlashing;
    bool tintDirty = true;

    public bool IsFrozen => Time.time < frozenUntil;
    public float FrozenRemaining => Mathf.Max(0f, frozenUntil - Time.time);
    public Vector3 Center => transform.position + Vector3.up;

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() { All.Remove(this); }

    void Start()
    {
        if (itMarker) itMarker.SetActive(IsIt);
    }

    public void AddImpulse(Vector3 v) { pendingImpulse += v; }

    public Vector3 TakeImpulse()
    {
        Vector3 v = pendingImpulse;
        pendingImpulse = Vector3.zero;
        return v;
    }

    public void Flash() { flashUntil = Time.time + 0.12f; }

    public void ResetStats()
    {
        FreeTime = ItTime = 0f;
        TagsMade = TimesTagged = 0;
        NoTagBackUntil = 0f;
        EliminatedOrder = 0;
        Checkpoint = 0;
        FinishTime = -1f;
        RaceOffset = 0f;
        RaceStarted = false;
        SetEliminated(false);
    }

    public void SetIt(bool it, TagRunner by, float freeze)
    {
        IsIt = it;
        if (it)
        {
            LastTagger = by;
            frozenUntil = Time.time + freeze;
        }
        else frozenUntil = 0f;
        tintDirty = true;
        if (itMarker) itMarker.SetActive(it && !Eliminated);
    }

    void Update()
    {
        bool flashing = Time.time < flashUntil;
        if (flashing != wasFlashing) { tintDirty = true; wasFlashing = flashing; }
        if (tintDirty) { ApplyTint(flashing); tintDirty = false; }
        if (itMarker && IsIt) itMarker.transform.Rotate(0f, 180f * Time.deltaTime, 0f, Space.World);
    }

    void ApplyTint(bool flashing)
    {
        if (bodyRenderers == null) return;
        Color c = flashing ? Color.white : (IsIt ? new Color(0.95f, 0.12f, 0.1f) : baseColor);
        foreach (var r in bodyRenderers)
        {
            if (!r) continue;
            var m = r.material;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_EmissionColor"))
            {
                if (IsIt && !flashing)
                {
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", new Color(0.6f, 0.05f, 0.02f));
                }
                else m.SetColor("_EmissionColor", Color.black);
            }
        }
    }
}
