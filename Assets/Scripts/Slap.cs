using UnityEngine;

/// <summary>
/// La claque : touche le coureur visé le plus proche et le repousse.
/// La zone de touche suit le corps entier (de la taille aux oreilles), pas seulement son centre :
/// viser la tête ou les pieds compte aussi, et un coureur tout proche est touché même un peu de côté.
/// </summary>
public static class Slap
{
    public const float Range = 2.5f;      // depuis la surface du corps
    public const float MaxAngle = 42f;
    public const float CloseAngle = 75f;  // tout près, on pardonne plus
    public const float PushForce = 10.5f;
    public const float PushUp = 4.5f;
    const float BodyRadius = 0.43f;

    /// <summary>Renvoie le coureur touché, ou null si la claque part dans le vide.</summary>
    public static TagRunner TrySlap(TagRunner from, Vector3 origin, Vector3 dir)
    {
        var best = FindTarget(from, origin, dir);
        if (best == null) return null;

        Vector3 flat = best.transform.position - from.transform.position;
        flat.y = 0f;
        if (flat.sqrMagnitude < 0.01f) flat = from.transform.forward;
        flat.Normalize();
        Vector3 push = flat * PushForce + Vector3.up * PushUp;

        var gm = TagGameManager.Instance;
        if (gm != null) gm.RequestSlap(from, best, push);
        else { best.AddImpulse(push); best.Flash(); }
        return best;
    }

    /// <summary>Le coureur qu'une claque toucherait maintenant (sert aussi au viseur).</summary>
    public static TagRunner FindTarget(TagRunner from, Vector3 origin, Vector3 dir)
    {
        if (from == null || from.Eliminated) return null;
        TagRunner best = null;
        float bestScore = float.MaxValue;
        foreach (var r in TagRunner.All)
        {
            if (r == null || r == from || r.Eliminated) continue;

            // Point du corps (segment vertical) le plus proche du rayon de visée
            Vector3 a = r.transform.position + Vector3.up * 0.35f;
            Vector3 b = r.transform.position + Vector3.up * 1.75f;
            Vector3 p = ClosestOnSegmentToRay(a, b, origin, dir);
            Vector3 to = p - origin;
            float d = to.magnitude - BodyRadius;
            if (d > Range) continue;
            float angle = Vector3.Angle(dir, to);
            float allowed = d < 0.9f ? CloseAngle : MaxAngle;
            if (angle > allowed) continue;

            // Pas de claque à travers un mur
            if (Physics.Linecast(origin, p, ParkourUtil.Mask, QueryTriggerInteraction.Ignore)) continue;

            float score = d + angle * 0.03f;
            if (score < bestScore) { bestScore = score; best = r; }
        }
        return best;
    }

    static Vector3 ClosestOnSegmentToRay(Vector3 a, Vector3 b, Vector3 origin, Vector3 dir)
    {
        // Échantillons le long du segment : simple et assez précis pour un corps de 2 m
        Vector3 best = a;
        float bestDist = float.MaxValue;
        for (int i = 0; i <= 6; i++)
        {
            Vector3 p = Vector3.Lerp(a, b, i / 6f);
            Vector3 v = p - origin;
            float t = Mathf.Max(0f, Vector3.Dot(v, dir));
            float dist = (v - dir * t).sqrMagnitude;
            if (dist < bestDist) { bestDist = dist; best = p; }
        }
        return best;
    }
}
