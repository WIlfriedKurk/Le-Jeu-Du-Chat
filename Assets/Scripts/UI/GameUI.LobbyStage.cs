using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Scène du salon, façon écran de sélection : chaque joueur en 3D sur son socle à sa couleur,
/// avec son pseudo. Les nouveaux arrivent en sautant, et chacun met une claque de temps en temps.
/// </summary>
public partial class GameUI
{
    static readonly Vector3 StagePos = new Vector3(80f, 400f, 0f);
    const int StageW = 560, StageH = 380;
    const float StageFov = 30f;

    class StageSlot
    {
        public string key;        // pseudo|apparence : refait si l'un change
        public string name;
        public bool host;
        public GameObject root, pedestal;
        public Vector3 target, socle; // socle : centre du socle
        public bool back;          // rangée du fond (plus de 4 joueurs)
        public float born, phase, nextSlap;
        public Label tag;
    }

    readonly List<StageSlot> stageSlots = new List<StageSlot>();
    Camera stageCam;
    RenderTexture stageRT;
    GameObject stageFloor;
    VisualElement stageImage, stageTags;
    Label stageEmpty;
    bool stageOn;

    /// <summary>Joueurs fictifs ajoutés à la scène (captures d'écran seulement).</summary>
    List<(string name, int look)> lobbyDemo;

    VisualElement BuildLobbyStage()
    {
        stageImage = V("lobby-stage");
        stageImage.style.height = StageH;
        stageImage.pickingMode = PickingMode.Ignore;
        stageTags = V();
        stageTags.style.position = Position.Absolute;
        stageTags.style.left = 0; stageTags.style.top = 0; stageTags.style.right = 0; stageTags.style.bottom = 0;
        stageTags.pickingMode = PickingMode.Ignore;
        stageImage.Add(stageTags);
        stageEmpty = L("…", "muted");
        stageImage.Add(stageEmpty);
        return stageImage;
    }

    void EnsureStage()
    {
        if (stageCam != null) return;
        stageRT = new RenderTexture(StageW * 2, StageH * 2, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        stageRT.Create();

        var camGo = new GameObject("Caméra du salon");
        stageCam = camGo.AddComponent<Camera>();
        stageCam.cullingMask = 1 << RunnerFactory.PreviewLayer;
        stageCam.clearFlags = CameraClearFlags.SolidColor;
        stageCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        stageCam.targetTexture = stageRT;
        stageCam.fieldOfView = StageFov;
        stageCam.nearClipPlane = 0.1f;
        stageCam.farClipPlane = 40f;
        EnsurePreviewLight();

        // Grande estrade claire sous les socles
        stageFloor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        stageFloor.name = "Estrade du salon";
        Destroy(stageFloor.GetComponent<Collider>());
        stageFloor.layer = RunnerFactory.PreviewLayer;
        stageFloor.GetComponent<Renderer>().sharedMaterial = manager.factory.Colored(new Color(0.86f, 0.87f, 0.9f));
        stageFloor.transform.position = StagePos + new Vector3(0f, -0.2f, -0.6f);
        stageFloor.transform.localScale = new Vector3(9.5f, 0.1f, 4.2f);

        stageImage.style.backgroundImage = Background.FromRenderTexture(stageRT);
    }

    /// <summary>Appelé à chaque image : la scène ne tourne que si le salon est affiché.</summary>
    void UpdateLobbyStage(bool visible)
    {
        if (visible != stageOn)
        {
            stageOn = visible;
            if (visible) EnsureStage();
            if (stageCam) stageCam.enabled = visible;
            if (stageFloor) stageFloor.SetActive(visible);
            foreach (var s in stageSlots) { s.root.SetActive(visible); s.pedestal.SetActive(visible); }
        }
        if (!visible) return;

        int front = Mathf.Min(stageSlots.Count, 4);
        int backCount = stageSlots.Count - front;
        float t = Time.time;
        for (int i = 0; i < stageSlots.Count; i++)
        {
            var s = stageSlots[i];
            var tr = s.root.transform;
            // Arrivée : tombe du ciel et rebondit, puis se balance sur place
            float age = t - s.born;
            float drop = age < 0.6f ? Mathf.Pow(1f - age / 0.6f, 2f) * 3f : 0f;
            float hop = age >= 0.6f && age < 1.0f ? Mathf.Sin((age - 0.6f) / 0.4f * Mathf.PI) * 0.35f : 0f;
            Vector3 pos = Vector3.Lerp(tr.position - Vector3.up * tr.position.y, s.target - Vector3.up * s.target.y, Time.deltaTime * 8f);
            tr.position = new Vector3(pos.x, s.target.y + drop + hop, pos.z);
            s.pedestal.transform.position = Vector3.Lerp(s.pedestal.transform.position, s.socle, Time.deltaTime * 8f);
            float yaw = Mathf.Sin(t * 0.7f + s.phase) * 25f;
            tr.rotation = Quaternion.Euler(0f, yaw, Mathf.Sin(t * 1.6f + s.phase) * 3f);
            float squash = age < 0.75f && age > 0.55f ? 1f - Mathf.Sin((age - 0.55f) / 0.2f * Mathf.PI) * 0.18f : 1f;
            tr.localScale = new Vector3(2f - squash, squash, 2f - squash);
            if (t >= s.nextSlap)
            {
                s.nextSlap = t + Random.Range(3.5f, 7f);
                s.root.GetComponent<RunnerVisual>()?.TriggerSwing();
            }
        }

        // Cadrage : toute la rangée la plus large tient dans l'image
        float widest = (Mathf.Max(front, backCount, 1) - 1) * 1.7f + 1.8f;
        float aspect = (float)StageW / StageH;
        float halfH = Mathf.Tan(StageFov * 0.5f * Mathf.Deg2Rad);
        float dist = Mathf.Max(6.2f, widest * 0.5f / (halfH * aspect) + 0.4f, (backCount > 0 ? 4.6f : 3.0f) * 0.5f / halfH + 1.2f);
        Vector3 look = StagePos + new Vector3(0f, backCount > 0 ? 1.25f : 0.8f, backCount > 0 ? -0.8f : 0f);
        Vector3 camPos = look + new Vector3(0f, dist * (backCount > 0 ? 0.24f : 0.14f), dist);
        var ct = stageCam.transform;
        ct.position = Vector3.Lerp(ct.position, camPos, stageCam.enabled && ct.position != Vector3.zero ? Time.deltaTime * 4f : 1f);
        ct.rotation = Quaternion.LookRotation(look - ct.position);

        // Pseudos : sous les pieds pour la rangée de devant, au-dessus de la tête pour celle du fond
        float w = stageImage.resolvedStyle.width, h = stageImage.resolvedStyle.height;
        if (float.IsNaN(w) || w <= 0f) return;
        foreach (var s in stageSlots)
        {
            Vector3 anchor = s.back ? s.root.transform.position + Vector3.up * 2.35f : s.target + Vector3.down * 0.15f;
            Vector3 vp = stageCam.WorldToViewportPoint(anchor);
            float tw = s.tag.resolvedStyle.width, th = s.tag.resolvedStyle.height;
            if (float.IsNaN(tw)) tw = 0f;
            if (float.IsNaN(th)) th = 0f;
            float x = Mathf.Clamp(vp.x * w - tw * 0.5f, 0f, Mathf.Max(0f, w - tw));
            float y = (1f - vp.y) * h - (s.back ? th : 0f);
            s.tag.style.left = x;
            s.tag.style.top = Mathf.Clamp(y, 0f, Mathf.Max(0f, h - th));
            s.tag.style.opacity = Mathf.Clamp01((t - s.born - 0.4f) * 3f);
        }
    }

    /// <summary>Refait la scène quand la liste des joueurs change (garde ceux qui n'ont pas bougé).</summary>
    void RebuildLobbyStage(List<string> names, List<int> looks)
    {
        EnsureStage();
        var old = new List<StageSlot>(stageSlots);
        stageSlots.Clear();
        stageTags.Clear();
        for (int i = 0; i < names.Count; i++)
        {
            int packed = i < looks.Count ? looks[i] : 0;
            var look = CharacterLook.Unpack(packed);
            string key = names[i] + "|" + packed;
            var s = old.Find(o => o.key == key);
            if (s != null) old.Remove(s);
            else
            {
                bool mine = (i == 0 && manager.Session == SessionType.Host) || (manager.Session == SessionType.Client && names[i] == manager.PlayerName);
                s = new StageSlot { key = key, name = names[i], born = Time.time, phase = Random.Range(0f, 6.28f), nextSlap = Time.time + Random.Range(1.2f, 4f) };
                s.root = manager.factory.CreatePreview(look, mine ? manager.PlayerSign : names[i]);
                s.pedestal = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                s.pedestal.name = "Socle " + names[i];
                Destroy(s.pedestal.GetComponent<Collider>());
                s.pedestal.layer = RunnerFactory.PreviewLayer;
                s.pedestal.GetComponent<Renderer>().sharedMaterial = manager.factory.Colored(Color.Lerp(look.BodyColor, Color.white, 0.25f));
                s.pedestal.transform.localScale = new Vector3(1.35f, 0.12f, 1.35f);
            }
            s.host = i == 0;
            stageSlots.Add(s);
        }
        foreach (var o in old) { Destroy(o.root); Destroy(o.pedestal); }

        // Placement : 4 devant, le reste derrière sur une marche, décalés pour qu'on les voie
        int front = Mathf.Min(stageSlots.Count, 4);
        int back = stageSlots.Count - front;
        for (int i = 0; i < stageSlots.Count; i++)
        {
            var s = stageSlots[i];
            bool isBack = i >= front;
            int idx = isBack ? i - front : i;
            int count = isBack ? back : front;
            float x = ((count - 1) * 0.5f - idx) * 1.7f; // la caméra regarde vers -z : +x est à gauche, l'hôte en premier à gauche
            s.back = isBack;
            s.target = StagePos + (isBack ? new Vector3(x, 0.85f, -1.8f) : new Vector3(x, 0f, 0f));
            // Socle : une galette devant, une colonne qui descend jusqu'à l'estrade derrière
            float half = isBack ? 0.525f : 0.12f;
            s.socle = s.target + new Vector3(0f, -half, 0f);
            s.pedestal.transform.localScale = new Vector3(1.35f, half, 1.35f);
            if (s.born == Time.time) // nouveau : posé directement à sa place, il tombe du ciel
            {
                s.root.transform.position = s.target;
                s.pedestal.transform.position = s.socle;
            }
            s.root.SetActive(stageOn);
            s.pedestal.SetActive(stageOn);

            s.tag = new Label(s.name);
            s.tag.AddToClassList("stage-tag");
            if (s.host) s.tag.AddToClassList("stage-host");
            s.tag.style.position = Position.Absolute;
            s.tag.style.borderBottomColor = CharacterLook.Unpack(i < looks.Count ? looks[i] : 0).BodyColor;
            s.tag.pickingMode = PickingMode.Ignore;
            if (s.host) s.tag.text = s.name + "  ·  HÔTE";
            stageTags.Add(s.tag);
        }
        Show(stageEmpty, stageSlots.Count == 0);
    }
}
