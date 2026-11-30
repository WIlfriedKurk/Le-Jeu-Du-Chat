using UnityEngine;

/// <summary>
/// Représentation d'un coureur contrôlé ailleurs (autre PC, ou bots vus par un client).
/// La position est lissée vers la dernière position reçue.
/// </summary>
[RequireComponent(typeof(TagRunner))]
public class NetProxy : MonoBehaviour
{
    [Tooltip("Côté hôte : les reculs reçus sont transmis au joueur distant au lieu d'être ignorés")]
    public bool forwardImpulses;

    TagRunner runner;
    Vector3 targetPos;
    float targetYaw;
    bool hasTarget;

    void Awake() { runner = GetComponent<TagRunner>(); }

    public void SetTarget(Vector3 pos, float yaw, bool snap)
    {
        if (snap || !hasTarget || (pos - transform.position).sqrMagnitude > 25f)
        {
            transform.position = pos;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }
        targetPos = pos;
        targetYaw = yaw;
        hasTarget = true;
    }

    void Update()
    {
        if (!forwardImpulses) runner.TakeImpulse(); // le recul est géré par celui qui contrôle ce coureur
        if (!hasTarget) return;
        float t = Mathf.Min(1f, 15f * Time.deltaTime);
        transform.position = Vector3.Lerp(transform.position, targetPos, t);
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, targetYaw, 0f), t);
    }
}
