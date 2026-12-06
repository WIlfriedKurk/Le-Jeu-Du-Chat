using UnityEngine;

/// <summary>
/// IA d'un bot. Chat : poursuit la proie libre la plus proche et met des claques.
/// Libre : fuit le chat le plus proche (et le repousse parfois d'une claque), sinon se promène.
/// Marche dans les deux modes (un seul chat ou contamination).
/// </summary>
[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(TagRunner))]
public class BotBrain : MonoBehaviour
{
    [Header("Déplacement")]
    public float runSpeed = 8.8f;
    public float chaseSpeed = 10.2f;
    public float accel = 40f;
    public float airAccel = 10f;
    public float gravity = 28f;
    public float jumpSpeed = 9.5f;

    [Header("Comportement")]
    public float fleeRadius = 20f;
    public float reactionTime = 0.25f;
    public float slapCooldown = 0.8f;
    [Range(0f, 1f)] public float defensiveSlapChance = 0.35f;

    CharacterController cc;
    TagRunner runner;
    AudioSource audioSrc;
    Vector3 velocity, moveDir, desiredDir, spawn;
    float spawnYaw;
    float nextThink, lastThink, nextSlap, lastJump, stunUntil, wanderAngle;
    TagRunner chaseTarget, ignored, lastChaseTarget;
    float bestChaseDist = float.MaxValue, noProgress, detourUntil;
    Vector3 detourDir, unstickPos;
    float unstickCheckAt, padCooldownUntil, mantleDuration = 0.28f;
    readonly Vector3[] trail = new Vector3[3];
    int trailIdx, trailCount;
    float ignoreUntil, unreachableTime;
    bool mantling;
    Vector3 mantleFrom, mantleTo;
    float mantleT;

    void Awake()
    {
        cc = GetComponent<CharacterController>();
        runner = GetComponent<TagRunner>();
        audioSrc = GetComponent<AudioSource>();
        if (audioSrc == null) audioSrc = gameObject.AddComponent<AudioSource>();
        audioSrc.playOnAwake = false;
        audioSrc.spatialBlend = 1f;
        audioSrc.minDistance = 2f;
        audioSrc.maxDistance = 45f;
        spawn = transform.position;
        spawnYaw = transform.eulerAngles.y;
        moveDir = transform.forward;
        wanderAngle = Random.value * 360f;
    }

    public void Teleport(Vector3 pos, float yaw)
    {
        mantling = false;
        cc.enabled = false;
        transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        cc.enabled = true;
        velocity = Vector3.zero;
        spawn = pos;
        spawnYaw = yaw;
        moveDir = transform.forward;
        runner.TakeImpulse();
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        if (runner.Eliminated) return;

        if (mantling)
        {
            UpdateMantle(dt);
            return;
        }

        var gm = TagGameManager.Instance;
        bool active = gm == null || gm.CanPlay;

        Vector3 impulse = runner.TakeImpulse();
        if (impulse.sqrMagnitude > 0.01f)
        {
            velocity += impulse;
            stunUntil = Time.time + 0.35f;
        }

        bool grounded = cc.isGrounded;
        float speed = 0f;

        if (active && !runner.IsFrozen)
        {
            if (Time.time >= nextThink)
            {
                nextThink = Time.time + reactionTime * Random.Range(0.7f, 1.3f);
                Think(gm);
                lastThink = Time.time;
            }
            speed = runner.IsIt ? chaseSpeed : runSpeed;
            TrySlapNearby();
        }
        else desiredDir = Vector3.zero;

        if (desiredDir.sqrMagnitude > 0.01f)
        {
            if (moveDir.sqrMagnitude < 0.01f) moveDir = desiredDir;
            moveDir = Vector3.Slerp(moveDir, desiredDir, 8f * dt).normalized;
        }
        Vector3 wish = desiredDir.sqrMagnitude > 0.01f ? moveDir : Vector3.zero;

        if (wish != Vector3.zero && Time.time >= stunUntil &&
            ParkourUtil.FindLedge(transform.position, wish, cc.radius, 0.5f, 5.2f, out Vector3 ledge) // rebord, ou escalade d'un mur jusqu'à 5 m
            && Mathf.Abs(ledge.x) < (gm != null ? gm.arenaHalfSize : 40f) - 0.5f && Mathf.Abs(ledge.z) < (gm != null ? gm.arenaHalfSize : 40f) - 0.5f) // jamais sur les murs du bord
        {
            StartMantle(ledge);
            return;
        }

        Vector3 hv = new Vector3(velocity.x, 0f, velocity.z);
        float a = grounded ? (Time.time < stunUntil ? accel * 0.1f : accel) : airAccel;
        hv = Vector3.MoveTowards(hv, wish * speed, a * dt);

        if (grounded && wish != Vector3.zero && Time.time - lastJump > 0.5f && WantsJump())
        {
            velocity.y = jumpSpeed;
            lastJump = Time.time;
        }

        // Tremplins : les bots s'en servent aussi pour monter sur les toits
        var map = gm != null ? gm.CurrentMap : null;
        if (map != null && Time.time >= padCooldownUntil)
        {
            Vector3 feet = transform.position + Vector3.up * 0.3f;
            foreach (var pad in map.pads)
            {
                if (pad.launch <= 0f || !pad.zone.Contains(feet)) continue;
                velocity.y = Mathf.Sqrt(pad.launch * pad.launch * gravity / 37.8f);
                padCooldownUntil = Time.time + 0.6f;
                grounded = false;
                break;
            }
        }

        velocity.y -= gravity * dt;
        if (grounded && velocity.y < -2f) velocity.y = -2f;

        velocity.x = hv.x;
        velocity.z = hv.z;
        CollisionFlags flags = cc.Move(velocity * dt);
        if ((flags & CollisionFlags.Above) != 0 && velocity.y > 0f) velocity.y = 0f;
        Vector3 real = cc.velocity;
        velocity.x = real.x;
        velocity.z = real.z;

        if (wish != Vector3.zero)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(wish), 10f * dt);

        if (transform.position.y < -25f) Teleport(spawn, spawnYaw);
    }

    // ---------------------------------------------------------------- Cibles

    bool CanTag(TagRunner r)
    {
        if (r == runner || r.IsIt || r.Eliminated) return false;
        if (r == runner.LastTagger && Time.time < runner.NoTagBackUntil) return false;
        return true;
    }

    TagRunner NearestIt(Vector3 pos, out float dist)
    {
        TagRunner best = null;
        float bestSq = float.MaxValue;
        foreach (var r in TagRunner.All)
        {
            if (r == runner || !r.IsIt || r.Eliminated) continue;
            float d = (r.transform.position - pos).sqrMagnitude;
            if (d < bestSq) { bestSq = d; best = r; }
        }
        dist = Mathf.Sqrt(bestSq);
        return best;
    }

    void Think(TagGameManager gm)
    {
        Vector3 pos = transform.position;
        float half = gm != null ? gm.arenaHalfSize : 40f;

        // Coincé (contre un mur, dans un coin) quelle que soit l'intention : détour sur le côté
        if (Time.time >= unstickCheckAt)
        {
            bool wanted = desiredDir.sqrMagnitude > 0.01f;
            // Va-et-vient sur place (cul-de-sac, coin) : sur 4,5 s on n'a presque pas avancé
            Vector3 oldest = trail[trailIdx];
            bool pacing = trailCount >= trail.Length && Vector3.Distance(pos, oldest) < 1.6f;
            if (wanted && Time.time >= detourUntil && (Vector3.Distance(pos, unstickPos) < 0.6f || pacing))
            {
                detourUntil = Time.time + (pacing ? Random.Range(2.5f, 3.5f) : Random.Range(1.2f, 2.2f));
                detourDir = Quaternion.Euler(0f, Random.Range(100f, 260f), 0f) * (desiredDir.sqrMagnitude > 0.01f ? desiredDir : transform.forward);
                trailCount = 0;
            }
            trail[trailIdx] = pos;
            trailIdx = (trailIdx + 1) % trail.Length;
            trailCount++;
            unstickPos = pos;
            unstickCheckAt = Time.time + 1.5f;
        }
        if (Time.time < detourUntil)
        {
            desiredDir = PickDirection(pos, detourDir, 0.5f, half);
            return;
        }

        if (runner.IsIt)
        {
            chaseTarget = null;
            float best = float.MaxValue;
            foreach (var r in TagRunner.All)
            {
                if (!CanTag(r)) continue;
                if (r == ignored && Time.time < ignoreUntil) continue;
                float d = (r.transform.position - pos).sqrMagnitude;
                if (d < best) { best = d; chaseTarget = r; }
            }
            if (chaseTarget == null) { desiredDir = Wander(pos, half); return; }

            Vector3 to = chaseTarget.transform.position - pos;
            float height = to.y;
            to.y = 0f;
            float dist = to.magnitude;

            // Cible perchée hors d'atteinte : on change de proie après un moment
            if (height > 2.5f && dist < 8f)
            {
                unreachableTime += Time.time - lastThink;
                if (unreachableTime > 4f)
                {
                    ignored = chaseTarget;
                    ignoreUntil = Time.time + 6f;
                    unreachableTime = 0f;
                }
            }
            else unreachableTime = 0f;

            Vector3 dir = dist > 0.01f ? to / dist : transform.forward;

            // Cible perchée : aller au tremplin le plus proche s'il y en a un pas trop loin
            if (height > 2.5f && gm != null && gm.CurrentMap != null)
            {
                MapPad bestPad = null;
                float bestPadDist = 30f;
                foreach (var pad in gm.CurrentMap.pads)
                {
                    if (pad.launch <= 0f) continue;
                    float pd = Vector3.Distance(new Vector3(pad.zone.center.x, pos.y, pad.zone.center.z), pos);
                    if (pd < bestPadDist && Mathf.Abs(pad.zone.center.y - pos.y) < 2f) { bestPadDist = pd; bestPad = pad; }
                }
                if (bestPad != null)
                {
                    Vector3 toPad = bestPad.zone.center - pos;
                    toPad.y = 0f;
                    desiredDir = toPad.sqrMagnitude > 0.01f ? toPad.normalized : dir;
                    return;
                }
            }

            // Bloqué derrière un mur (labyrinthe…) : détour sur le côté pendant un moment
            if (chaseTarget != lastChaseTarget) { lastChaseTarget = chaseTarget; bestChaseDist = float.MaxValue; noProgress = 0f; }
            if (Time.time < detourUntil)
            {
                desiredDir = PickDirection(pos, detourDir, 0f, half);
                return;
            }
            if (dist < bestChaseDist - 0.4f || dist < 3f)
            {
                bestChaseDist = dist;
                noProgress = 0f;
            }
            else
            {
                noProgress += Time.time - lastThink;
                if (noProgress > 2.5f)
                {
                    noProgress = 0f;
                    bestChaseDist = float.MaxValue;
                    detourUntil = Time.time + Random.Range(1.5f, 3f);
                    detourDir = Quaternion.Euler(0f, Random.value < 0.5f ? 90f : -90f, 0f) * dir;
                    desiredDir = PickDirection(pos, detourDir, 0f, half);
                    return;
                }
            }

            desiredDir = (dist < 6f && FreeDistance(pos, dir, dist) >= dist - 0.5f)
                ? dir
                : PickDirection(pos, dir, 0f, half);
        }
        else
        {
            var it = NearestIt(pos, out float d);
            if (it != null && d < fleeRadius)
            {
                Vector3 away = pos - it.transform.position;
                away.y = 0f;
                desiredDir = PickDirection(pos, away.sqrMagnitude > 0.0001f ? away.normalized : transform.forward, 1f, half);
                return;
            }
            desiredDir = Wander(pos, half);
        }
    }

    Vector3 Wander(Vector3 pos, float half)
    {
        wanderAngle += Random.Range(-40f, 40f);
        Vector3 d = Quaternion.Euler(0f, wanderAngle, 0f) * Vector3.forward;
        if (new Vector2(pos.x, pos.z).magnitude > half * 0.7f)
        {
            Vector3 toCenter = -pos;
            toCenter.y = 0f;
            d = Vector3.Slerp(d, toCenter.normalized, 0.6f);
        }
        return PickDirection(pos, d.normalized, 0.5f, half);
    }

    Vector3 PickDirection(Vector3 pos, Vector3 preferred, float boundsWeight, float half)
    {
        Vector3 bestDir = preferred;
        float bestScore = float.MinValue;
        for (int i = 0; i < 16; i++)
        {
            Vector3 d = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward;
            float score = Vector3.Dot(d, preferred) * 2f;

            float free = FreeDistance(pos, d, 5f);
            if (free < 5f) score -= (5f - free) * 0.6f;

            Vector3 future = pos + d * 6f;
            float edge = Mathf.Max(Mathf.Abs(future.x), Mathf.Abs(future.z)) - (half - 4f);
            if (edge > 0f) score -= edge * 0.5f * (boundsWeight + 0.5f);

            if (score > bestScore) { bestScore = score; bestDir = d; }
        }
        return bestDir;
    }

    static float FreeDistance(Vector3 pos, Vector3 dir, float max)
    {
        if (Physics.SphereCast(pos + Vector3.up * 1.2f, 0.35f, dir, out RaycastHit hit, max, ParkourUtil.Mask, QueryTriggerInteraction.Ignore))
            return hit.distance;
        return max;
    }

    bool WantsJump()
    {
        if (chaseTarget == null || !runner.IsIt) return false;
        Vector3 to = chaseTarget.transform.position - transform.position;
        float height = to.y;
        to.y = 0f;
        return height > 1.2f && to.magnitude < 3.5f;
    }

    // ---------------------------------------------------------------- Claques

    void TrySlapNearby()
    {
        if (Time.time < nextSlap) return;
        Vector3 eye = transform.position + Vector3.up * 1.5f;

        TagRunner target = null;
        if (runner.IsIt)
        {
            foreach (var r in TagRunner.All)
            {
                if (!CanTag(r)) continue;
                if ((r.Center - eye).magnitude < Slap.Range * 0.9f) { target = r; break; }
            }
        }
        else
        {
            // Défense : repousser un chat qui arrive trop près
            var it = NearestIt(transform.position, out float _);
            if (it != null && (it.Center - eye).magnitude < Slap.Range * 0.8f)
            {
                if (Random.value < defensiveSlapChance) target = it;
                else { nextSlap = Time.time + 0.6f; return; }
            }
        }
        if (target == null) return;

        nextSlap = Time.time + slapCooldown;
        runner.SlapCount++;
        if (runner.visual) runner.visual.TriggerSwing();
        Vector3 to = target.Center - eye;
        Vector3 flat = new Vector3(to.x, 0f, to.z);
        if (flat.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(flat);

        var hit = Slap.TrySlap(runner, eye, to.normalized);
        audioSrc.pitch = Random.Range(0.9f, 1.15f);
        if (hit != null) audioSrc.PlayOneShot(Sfx.Clap, 1f);
        else audioSrc.PlayOneShot(Sfx.Whoosh, 0.4f);
    }

    // ---------------------------------------------------------------- Escalade

    void StartMantle(Vector3 target)
    {
        mantling = true;
        mantleFrom = transform.position;
        mantleTo = target;
        mantleT = 0f;
        // Plus c'est haut, plus l'escalade prend de temps (comme le joueur qui grimpe)
        mantleDuration = 0.28f + Mathf.Max(0f, target.y - transform.position.y - 2.5f) * 0.16f;
        cc.enabled = false;
    }

    void UpdateMantle(float dt)
    {
        mantleT += dt / mantleDuration;
        float t = Mathf.Clamp01(mantleT);
        Vector3 up = new Vector3(mantleFrom.x, mantleTo.y, mantleFrom.z);
        transform.position = t < 0.5f ? Vector3.Lerp(mantleFrom, up, t * 2f) : Vector3.Lerp(up, mantleTo, (t - 0.5f) * 2f);
        if (t >= 1f)
        {
            mantling = false;
            cc.enabled = true;
            velocity = transform.forward * runSpeed * 0.7f;
        }
    }
}
