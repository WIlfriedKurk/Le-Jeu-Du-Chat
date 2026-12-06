using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

/// <summary>
/// Audit automatique des cartes (argument -auditmaps) : points de départ, accessibilité des surfaces
/// pour un joueur et pour un bot, rampes et planches dans le vide, faces superposées, et bots coincés en partie.
/// Le rapport est écrit dans le journal du jeu (lignes [Audit]).
/// </summary>
public class MapAudit : MonoBehaviour
{
    public TagGameManager manager;
    public float botTestSeconds = 45f;

    const float Cell = 1f;
    const float PlayerUp = 5.5f;  // saut + escalade murale + rebord
    const float BotUp = 2.5f;    // rebord seulement
    const int Mask = Physics.DefaultRaycastLayers;

    class Node
    {
        public int x, z;
        public float y;
        public bool standing;
        public string surface;
        public List<Node> walk = new List<Node>();
        public List<Node> upPlayer = new List<Node>();
        public List<Node> upBot = new List<Node>();
        public List<Node> jump = new List<Node>();
    }

    static void Log(string s) => Debug.Log("[Audit] " + s);

    public IEnumerator Run()
    {
        yield return null;
        manager.SuspendPrefs = true; // l'audit ne touche jamais aux préférences du joueur
        var args = System.Environment.GetCommandLineArgs();
        int only = System.Array.IndexOf(args, "-auditseule");
        int onlyId = only >= 0 && only + 1 < args.Length && int.TryParse(args[only + 1], out int o) ? o : -1;
        // Réglages du joueur restaurés à la fin
        var savedMode = manager.Mode;
        int savedBots = manager.BotCount, savedMap = manager.MapId, savedLocals = manager.LocalPlayerCount;
        for (int id = 0; id < MapLibrary.Count; id++)
        {
            if (onlyId >= 0 && id != onlyId) continue;
            manager.LoadMap(id);
            yield return null;
            yield return new WaitForFixedUpdate();
            Physics.SyncTransforms();
            AuditStatic(id);
            if (!manager.CurrentMap.parkour) yield return BotTest(id);
        }
        manager.Mode = savedMode;
        manager.BotCount = savedBots;
        manager.MapId = savedMap;
        manager.LocalPlayerCount = savedLocals;
        Log("Fin de l'audit");
        Application.Quit();
    }

    // ---------------------------------------------------------------- Vérifications sans partie

    void AuditStatic(int id)
    {
        var map = manager.CurrentMap;
        float half = map.half;
        Log($"===== Carte {id} : {map.name} (demi-taille {half}) =====");

        // 1. Points de départ
        int badSpawns = 0;
        foreach (var s in map.spawns)
        {
            bool blocked = Physics.CheckCapsule(s + Vector3.up * 0.45f, s + Vector3.up * 1.55f, 0.4f, Mask, QueryTriggerInteraction.Ignore);
            bool grounded = Physics.Raycast(s + Vector3.up * 0.5f, Vector3.down, out RaycastHit g, 1.2f, Mask, QueryTriggerInteraction.Ignore);
            if (blocked || !grounded)
            {
                badSpawns++;
                Log($"DÉPART PROBLÈME en ({s.x:0.0}, {s.z:0.0}) : {(blocked ? "dans un obstacle" : "pas de sol")}");
            }
        }
        Log($"Départs : {map.spawns.Count} dont {badSpawns} à corriger");

        // 2. Rampes et planches : leurs deux bouts doivent toucher une surface
        foreach (Transform t in map.root.transform)
        {
            if (!(t.name.StartsWith("Rampe") || t.name == "Planche" || t.name.StartsWith("Grande pente"))) continue;
            Vector3 surfTop = t.position + t.up * (t.localScale.y / 2f);
            foreach (float sgn in new[] { 1f, -1f })
            {
                Vector3 end = surfTop + t.forward * (t.localScale.z / 2f) * sgn;
                Vector3 probe = end + t.forward * 0.6f * sgn + Vector3.up * 1.5f;
                bool hit = Physics.Raycast(probe, Vector3.down, out RaycastHit h, 3.5f, Mask, QueryTriggerInteraction.Ignore);
                float gap = hit ? Mathf.Abs(h.point.y - end.y) : 99f;
                // Rampe le long d'une façade : on descend sur le toit par le côté
                foreach (Vector3 side in new[] { t.right, -t.right })
                {
                    if (gap <= 0.5f) break;
                    Vector3 sp = end - t.forward * 0.8f * sgn + side * (t.localScale.x / 2f + 0.6f) + Vector3.up * 1.5f;
                    if (Physics.Raycast(sp, Vector3.down, out RaycastHit sh, 3.5f, Mask, QueryTriggerInteraction.Ignore))
                        gap = Mathf.Min(gap, Mathf.Abs(sh.point.y - end.y));
                }
                if (gap > 0.5f && end.y > 0.3f)
                    Log($"BOUT DANS LE VIDE : {t.name} en ({end.x:0.0}, {end.y:0.0}, {end.z:0.0}) écart {(hit ? gap.ToString("0.0") + " m" : "aucun sol")}");
            }
        }

        // 3. Faces du dessus superposées (scintillement)
        var boxes = new List<(string name, Bounds b)>();
        foreach (Transform t in map.root.transform)
        {
            if (t.rotation != Quaternion.identity) continue;
            var r = t.GetComponent<Renderer>();
            if (r) boxes.Add((t.name, r.bounds));
        }
        int zfights = 0;
        for (int i = 0; i < boxes.Count; i++)
        {
            for (int j = i + 1; j < boxes.Count; j++)
            {
                var a = boxes[i].b;
                var c = boxes[j].b;
                if (Mathf.Abs(a.max.y - c.max.y) > 0.003f) continue;
                float ox = Mathf.Min(a.max.x, c.max.x) - Mathf.Max(a.min.x, c.min.x);
                float oz = Mathf.Min(a.max.z, c.max.z) - Mathf.Max(a.min.z, c.min.z);
                if (ox > 0.05f && oz > 0.05f)
                {
                    zfights++;
                    if (zfights <= 12) Log($"FACES SUPERPOSÉES : {boxes[i].name} / {boxes[j].name} à y={a.max.y:0.00} (zone {ox:0.0} x {oz:0.0} m)");
                }
            }
        }
        Log($"Faces superposées : {zfights}");

        // Parcours : chaque point de réapparition doit être sur un sol, avec la place de se tenir debout
        if (map.parkour)
        {
            for (int i = 0; i < map.respawns.Count; i++)
            {
                Vector3 r = map.respawns[i];
                bool ground = Physics.Raycast(r + Vector3.up * 0.5f, Vector3.down, out RaycastHit gh, 1.2f, Mask, QueryTriggerInteraction.Ignore);
                bool blocked = Physics.CheckCapsule(r + Vector3.up * 0.45f, r + Vector3.up * 1.55f, 0.4f, Mask, QueryTriggerInteraction.Ignore);
                Log($"Checkpoint {i + 1}{(i == map.respawns.Count - 1 ? " (arrivée)" : "")} : {(ground && !blocked ? "ok" : ground ? "RÉAPPARITION DANS UN OBSTACLE" : "RÉAPPARITION SANS SOL")} sur « {(ground ? gh.collider.name : "-")} »");
            }
            return;
        }

        // 4. Accessibilité
        var nodes = BuildGrid(half, out var byCell);
        LinkGrid(nodes, byCell);
        var starts = new List<Node>();
        foreach (var s in map.spawns)
        {
            var n = NearestNode(byCell, s);
            if (n != null) starts.Add(n);
        }
        var reachP = Flood(starts, n => n.walk.Concat(n.upPlayer).Concat(n.jump));
        var reachB = Flood(starts, n => n.walk.Concat(n.upBot));
        int elevated = nodes.Count(n => n.y > 1.5f);
        int elevatedP = nodes.Count(n => n.y > 1.5f && reachP.Contains(n));
        int elevatedB = nodes.Count(n => n.y > 1.5f && reachB.Contains(n));
        Log($"Surfaces : {nodes.Count} cases · joueur {Pct(reachP.Count, nodes.Count)} · bot {Pct(reachB.Count, nodes.Count)} · en hauteur : joueur {Pct(elevatedP, elevated)}, bot {Pct(elevatedB, elevated)}");

        // Zones inaccessibles au joueur, regroupées
        var lost = new HashSet<Node>(nodes.Where(n => !reachP.Contains(n)));
        var groups = new List<List<Node>>();
        while (lost.Count > 0)
        {
            var seed = lost.First();
            var g = Flood(new List<Node> { seed }, n => n.walk.Concat(n.upPlayer).Concat(n.walk).Where(lost.Contains));
            foreach (var n in g) lost.Remove(n);
            groups.Add(g.ToList());
        }
        foreach (var g in groups.Where(g => g.Count >= 4).OrderByDescending(g => g.Count).Take(10))
        {
            float cx = g.Average(n => n.x * Cell - half), cz = g.Average(n => n.z * Cell - half), cy = g.Average(n => n.y);
            string surf = g.GroupBy(n => n.surface).OrderByDescending(x => x.Count()).First().Key;
            Log($"INACCESSIBLE (joueur) : {g.Count} m² sur « {surf} » vers ({cx:0}, {cy:0.0}, {cz:0})");
        }
    }

    static string Pct(int a, int b) => b == 0 ? "—" : $"{100f * a / b:0}%";

    List<Node> BuildGrid(float half, out Dictionary<(int, int), List<Node>> byCell)
    {
        byCell = new Dictionary<(int, int), List<Node>>();
        var all = new List<Node>();
        int n = Mathf.CeilToInt(half * 2f / Cell);
        for (int ix = 0; ix < n; ix++)
        {
            for (int iz = 0; iz < n; iz++)
            {
                float x = -half + (ix + 0.5f) * Cell, z = -half + (iz + 0.5f) * Cell;
                var hits = Physics.RaycastAll(new Vector3(x, 40f, z), Vector3.down, 60f, Mask, QueryTriggerInteraction.Ignore);
                var list = new List<Node>();
                foreach (var h in hits.OrderBy(h => h.distance))
                {
                    if (h.normal.y < 0.65f) continue;
                    Vector3 p = h.point;
                    if (list.Any(o => Mathf.Abs(o.y - p.y) < 0.3f)) continue;
                    bool crouchOk = !Physics.CheckCapsule(p + Vector3.up * 0.4f, p + Vector3.up * 0.65f, 0.32f, Mask, QueryTriggerInteraction.Ignore);
                    if (!crouchOk) continue;
                    bool standOk = !Physics.CheckCapsule(p + Vector3.up * 0.4f, p + Vector3.up * 1.6f, 0.32f, Mask, QueryTriggerInteraction.Ignore);
                    list.Add(new Node { x = ix, z = iz, y = p.y, standing = standOk, surface = h.collider.name });
                }
                if (list.Count > 0)
                {
                    byCell[(ix, iz)] = list;
                    all.AddRange(list);
                }
            }
        }
        return all;
    }

    void LinkGrid(List<Node> nodes, Dictionary<(int, int), List<Node>> byCell)
    {
        var dirs = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) };
        foreach (var a in nodes)
        {
            Vector3 pa = new Vector3(a.x, a.y, a.z);
            foreach (var (dx, dz) in dirs)
            {
                // Voisins directs : marcher, descendre, monter (rebord ou escalade)
                if (byCell.TryGetValue((a.x + dx, a.z + dz), out var list))
                {
                    foreach (var b in list)
                    {
                        float dh = b.y - a.y;
                        if (dh <= 0.5f)
                        {
                            float lineY = Mathf.Max(a.y, b.y) + 0.5f;
                            if (!Blocked(a, b, lineY)) a.walk.Add(b);
                        }
                        else
                        {
                            if (dh <= BotUp) a.upBot.Add(b);
                            if (dh <= PlayerUp) a.upPlayer.Add(b);
                        }
                    }
                }
                // Sauts par-dessus un trou (joueur), jusqu'à 5 m
                for (int k = 2; k <= 5; k++)
                {
                    if (!byCell.TryGetValue((a.x + dx * k, a.z + dz * k), out var far)) continue;
                    foreach (var b in far)
                        if (b.y >= a.y - 8f && b.y <= a.y + (k <= 2 ? 1.4f : 0.3f) && !Blocked(a, b, a.y + 1.2f)) a.jump.Add(b); // saut en montée possible sur 2 m
                }
            }
        }
    }

    bool Blocked(Node a, Node b, float y)
    {
        float half = manager.CurrentMap.half;
        Vector3 pa = new Vector3(-half + (a.x + 0.5f) * Cell, y, -half + (a.z + 0.5f) * Cell);
        Vector3 pb = new Vector3(-half + (b.x + 0.5f) * Cell, y, -half + (b.z + 0.5f) * Cell);
        return Physics.Linecast(pa, pb, Mask, QueryTriggerInteraction.Ignore);
    }

    Node NearestNode(Dictionary<(int, int), List<Node>> byCell, Vector3 p)
    {
        float half = manager.CurrentMap.half;
        int ix = Mathf.FloorToInt((p.x + half) / Cell), iz = Mathf.FloorToInt((p.z + half) / Cell);
        for (int r = 0; r <= 3; r++)
            for (int dx = -r; dx <= r; dx++)
                for (int dz = -r; dz <= r; dz++)
                    if (byCell.TryGetValue((ix + dx, iz + dz), out var list))
                        return list.OrderBy(n => Mathf.Abs(n.y - p.y)).First();
        return null;
    }

    static HashSet<Node> Flood(List<Node> starts, System.Func<Node, IEnumerable<Node>> next)
    {
        var seen = new HashSet<Node>(starts);
        var queue = new Queue<Node>(starts);
        while (queue.Count > 0)
        {
            var n = queue.Dequeue();
            foreach (var m in next(n))
                if (seen.Add(m)) queue.Enqueue(m);
        }
        return seen;
    }

    // ---------------------------------------------------------------- Bots en partie

    IEnumerator BotTest(int id)
    {
        manager.MapId = id;
        manager.Mode = GameMode.Classique;
        manager.BotCount = 9;
        manager.StartLocal(1);
        yield return new WaitForSeconds(4f);

        var bots = TagRunner.All.Where(r => r.GetComponent<BotBrain>() != null).ToList();
        var history = bots.ToDictionary(b => b, b => new List<Vector3>());
        int stuck = 0, falls = 0, outside = 0, high = 0, samples = 0;
        var stuckPlaces = new List<string>();
        float half = manager.CurrentMap.half;
        float end = Time.time + botTestSeconds;
        while (Time.time < end)
        {
            yield return new WaitForSeconds(1f);
            foreach (var b in bots)
            {
                if (b == null) continue;
                var p = b.transform.position;
                var h = history[b];
                h.Add(p);
                samples++;
                if (p.y > 1.5f) high++;
                if (p.y < -5f) falls++;
                if (Mathf.Abs(p.x) > half + 0.5f || Mathf.Abs(p.z) > half + 0.5f) outside++;
                if (h.Count >= 7 && !b.IsFrozen)
                {
                    float moved = Vector3.Distance(h[h.Count - 7], p);
                    if (moved < 1f)
                    {
                        stuck++;
                        stuckPlaces.Add($"{b.displayName} ({p.x:0},{p.y:0.0},{p.z:0})");
                        h.Clear();
                    }
                }
            }
        }
        int tags = TagRunner.All.Sum(r => r.TagsMade);
        Log($"Bots ({bots.Count}, {botTestSeconds:0} s) : {tags} claque(s) de chat, coincés {stuck} fois, chutes {falls}, hors carte {outside}, en hauteur {Pct(high, samples)} du temps");
        foreach (var s in stuckPlaces.Take(8)) Log("BOT COINCÉ : " + s);
        manager.StopSession();
        yield return null;
    }
}
