using UnityEngine;

/// <summary>Outils partagés de détection pour le parkour (joueur et bots).</summary>
public static class ParkourUtil
{
    // Les coureurs sont sur le calque "Ignore Raycast" : ces tests ne voient que le décor.
    public const int Mask = Physics.DefaultRaycastLayers;

    public static bool IsWall(Vector3 normal) => Mathf.Abs(normal.y) < 0.25f;

    /// <summary>
    /// Cherche un rebord devant soi sur lequel se hisser.
    /// feet = position des pieds, fwd = direction horizontale.
    /// </summary>
    public static bool FindLedge(Vector3 feet, Vector3 fwd, float radius, float minHeight, float maxHeight, out Vector3 target)
    {
        target = default;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.001f) return false;
        fwd.Normalize();

        RaycastHit wallHit;
        bool hitWall =
            Physics.Raycast(feet + Vector3.up * 1.0f, fwd, out wallHit, radius + 0.5f, Mask, QueryTriggerInteraction.Ignore) ||
            Physics.Raycast(feet + Vector3.up * 0.55f, fwd, out wallHit, radius + 0.5f, Mask, QueryTriggerInteraction.Ignore);
        if (!hitWall || !IsWall(wallHit.normal)) return false;

        Vector3 probe = wallHit.point - wallHit.normal * 0.5f;
        probe.y = feet.y + maxHeight + 0.3f;
        if (Physics.CheckSphere(probe, 0.1f, Mask, QueryTriggerInteraction.Ignore)) return false; // obstacle trop haut

        if (!Physics.Raycast(probe, Vector3.down, out RaycastHit top, maxHeight + 0.3f, Mask, QueryTriggerInteraction.Ignore))
            return false;
        if (top.normal.y < 0.7f) return false;

        float h = top.point.y - feet.y;
        if (h < minHeight || h > maxHeight) return false;

        target = top.point + Vector3.up * 0.05f;
        Vector3 bottom = target + Vector3.up * (radius + 0.1f);
        Vector3 head = target + Vector3.up * (2f - radius);
        if (Physics.CheckCapsule(bottom, head, radius * 0.9f, Mask, QueryTriggerInteraction.Ignore)) return false;
        return true;
    }
}
