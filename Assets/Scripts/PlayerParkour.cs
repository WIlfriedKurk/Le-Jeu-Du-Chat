using UnityEngine;

/// <summary>
/// Déplacement à la première personne avec parkour rapide :
/// course, sprint, saut (coyote time + tampon), glissade, course sur les murs,
/// saut mural et escalade de rebords. Les entrées viennent d'un PlayerInputSource.
/// </summary>
[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(TagRunner))]
public class PlayerParkour : MonoBehaviour
{
    /// <summary>Champ de vision choisi dans les options.</summary>
    public static float FovSetting = 80f;
    /// <summary>Option : sprint toujours actif (la touche de sprint n'est plus nécessaire).</summary>
    public static bool AutoSprint;

    [Header("Références")]
    public Camera cam;
    public RunnerVisual visual;
    public PlayerInputSource input;

    [Header("Course")]
    public float runSpeed = 9.5f;
    public float sprintSpeed = 12.5f;
    public float crouchSpeed = 4.5f;
    public float groundAccel = 70f;
    public float airAccel = 20f;

    [Header("Saut")]
    public float gravity = 28f;
    public float fallMultiplier = 1.35f;
    public float jumpSpeed = 9.5f;
    public float coyoteTime = 0.12f;
    public float jumpBuffer = 0.15f;

    [Header("Glissade")]
    public float slideMinSpeed = 7.5f;
    public float slideBoost = 4f;
    public float slideFriction = 7f;
    public float slideStopSpeed = 4f;

    [Header("Course sur les murs")]
    public float wallCheckDistance = 0.85f;
    public float wallRunSpeed = 12f;
    public float wallRunGravity = 3.5f;
    public float wallRunMaxTime = 1.4f;
    public float wallJumpOut = 8f;
    public float wallJumpUp = 9f;

    [Header("Escalade de rebords")]
    public float mantleMinHeight = 0.5f;
    public float mantleMaxHeight = 2.5f;
    public float mantleDuration = 0.2f;

    [Header("Escalade murale (saut face à un mur)")]
    public float wallClimbSpeed = 8f;
    public float wallClimbTime = 0.42f;

    [Header("Caméra")]
    public float baseFov = 80f;
    public float maxFovBoost = 14f;
    public float standEyeHeight = 1.6f;
    public float crouchEyeHeight = 0.9f;

    CharacterController cc;
    TagRunner runner;
    Vector3 velocity;
    float yaw, pitch, camRoll, eyeY, shake;
    float lastGroundedTime = -10f, lastJumpPressedTime = -10f, stunUntil;
    bool sliding, crouched;
    bool wallRunning, wallOnRight;
    Vector3 wallNormal, lastWallNormal;
    float wallRunTimer, wallReattachTime;
    bool mantling;
    Vector3 mantleFrom, mantleTo;
    float mantleT, mantleExitSpeed;
    Vector3 spawnPoint;
    float spawnYaw;
    bool climbing, climbUsed;
    float climbT;
    Vector3 climbNormal;
    bool wasGrounded = true;
    float airPeakY, landDip, stepDist, slidePuffAt;
    int spectateIndex;
    AudioSource steps;

    // Grind (barres de skate) et plaques d'accélération / tremplins
    bool grinding;
    MapRail grindRail;
    float grindT, grindSpeed, grindCooldownUntil, grindFxAt, padCooldownUntil, boostSpeed;
    int grindDir;
    MapRail lastRail;
    public bool IsGrinding => grinding;
    public bool OnIce { get; private set; }

    public float HorizontalSpeed => new Vector3(velocity.x, 0f, velocity.z).magnitude;
    public bool IsWallRunning => wallRunning;
    public bool IsSliding => sliding;
    public bool Crouched => crouched;

    void Awake()
    {
        cc = GetComponent<CharacterController>();
        runner = GetComponent<TagRunner>();
        if (cam == null) cam = GetComponentInChildren<Camera>();
        yaw = transform.eulerAngles.y;
        eyeY = standEyeHeight;
        spawnPoint = transform.position;
        spawnYaw = yaw;
        steps = gameObject.AddComponent<AudioSource>();
        steps.playOnAwake = false;
        steps.volume = 0.35f;
    }

    public void AddShake(float amount) { shake = Mathf.Max(shake, amount); }

    /// <summary>Replace le joueur (début de manche, chute hors de la carte).</summary>
    public void Teleport(Vector3 pos, float newYaw)
    {
        mantling = false;
        grinding = false;
        boostSpeed = 0f;
        cc.enabled = false;
        transform.position = pos;
        cc.enabled = true;
        velocity = Vector3.zero;
        yaw = newYaw;
        pitch = 0f;
        spawnPoint = pos;
        spawnYaw = newYaw;
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        runner.TakeImpulse();
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        var gm = TagGameManager.Instance;
        bool canControl = input != null && (gm == null || gm.CanPlay);

        if (runner.Eliminated)
        {
            UpdateSpectator(dt, canControl);
            return;
        }

        if (canControl)
        {
            yaw += input.Look.x;
            pitch = Mathf.Clamp(pitch - input.Look.y, -88f, 88f);
        }
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        Vector2 move = canControl ? input.Move : Vector2.zero;
        bool sprintHeld = canControl && (input.Sprint || AutoSprint);
        bool crouchHeld = canControl && input.CrouchHeld;
        bool crouchPressed = canControl && input.CrouchDown;
        bool jumpHeld = canControl && input.JumpHeld;
        if (canControl && input.JumpDown) lastJumpPressedTime = Time.time;

        if (runner.IsFrozen)
        {
            move = Vector2.zero;
            sprintHeld = false;
            lastJumpPressedTime = -10f;
        }

        Vector3 impulse = runner.TakeImpulse();
        if (impulse.sqrMagnitude > 0.01f)
        {
            velocity += impulse;
            stunUntil = Time.time + 0.3f;
            AddShake(0.8f);
        }

        if (mantling)
        {
            UpdateMantle(dt);
            UpdateCamera(dt);
            return;
        }

        if (grinding)
        {
            UpdateGrind(dt, crouchPressed);
            UpdateCamera(dt);
            return;
        }

        bool grounded = cc.isGrounded;
        // Glace : on n'accroche presque plus, l'élan est gardé
        bool onIce = grounded && Physics.Raycast(transform.position + Vector3.up * 0.3f, Vector3.down, out RaycastHit iceHit, 0.7f, ParkourUtil.Mask, QueryTriggerInteraction.Ignore) && iceHit.collider.name == "Glace";
        OnIce = onIce;
        if (grounded)
        {
            lastGroundedTime = Time.time;
            wallRunTimer = 0f;
            climbUsed = false;
            if (wallRunning) StopWallRun();
            if (!wasGrounded)
            {
                // Atterrissage : petit tassement de la caméra, poussière et bruit selon la hauteur de chute
                float fall = airPeakY - transform.position.y;
                if (fall > 0.6f)
                {
                    landDip = Mathf.Clamp(fall * 0.05f, 0.05f, 0.3f);
                    Fx.Puff(transform.position, fall > 2f ? 7 : 4);
                    steps.pitch = Random.Range(0.85f, 1f);
                    steps.PlayOneShot(Sfx.Land, Mathf.Clamp01(fall / 4f) * 0.8f + 0.2f);
                }
            }
        }
        else if (wasGrounded) airPeakY = transform.position.y;
        else airPeakY = Mathf.Max(airPeakY, transform.position.y);
        wasGrounded = grounded;

        Vector3 wish = transform.forward * move.y + transform.right * move.x;
        if (wish.sqrMagnitude > 1f) wish.Normalize();
        Vector3 hv = new Vector3(velocity.x, 0f, velocity.z);

        // --- Plaques : accélération (on garde l'élan un moment) ou tremplin ---
        var map = gm != null ? gm.CurrentMap : null;
        if (map != null && map.pads.Count > 0)
        {
            Vector3 feet = transform.position + Vector3.up * 0.3f;
            foreach (var pad in map.pads)
            {
                if (!pad.zone.Contains(feet)) continue;
                if (pad.launch > 0f)
                {
                    if (Time.time < padCooldownUntil) continue;
                    padCooldownUntil = Time.time + 0.5f;
                    velocity.y = pad.launch;
                    lastGroundedTime = -10f;
                    grounded = false;
                    if (pad.speed > 0f) hv += pad.dir * pad.speed;
                    if (pad.carry > 0f)
                    {
                        // Vitesse vers l'avant réglée : on arrive sur la plateforme visée, qu'on soit lent ou rapide
                        float along = Vector3.Dot(hv, pad.dir);
                        hv = pad.dir * Mathf.Clamp(along, pad.carry * 0.75f, pad.carry) + (hv - pad.dir * along) * 0.3f;
                    }
                    AddShake(0.6f);
                    Fx.Puff(transform.position, 8);
                    steps.pitch = 1.6f;
                    steps.PlayOneShot(Sfx.Land, 0.8f);
                }
                else
                {
                    if (boostSpeed < pad.speed - 1f) { steps.pitch = 1f; steps.PlayOneShot(Sfx.Boost, 0.7f); Fx.Puff(transform.position, 6); }
                    boostSpeed = Mathf.Max(boostSpeed, pad.speed);
                    float along = Vector3.Dot(hv, pad.dir);
                    hv = pad.dir * Mathf.Max(along, pad.speed) + (hv - pad.dir * along) * 0.3f;
                }
            }
        }
        boostSpeed = Mathf.MoveTowards(boostSpeed, 0f, 6f * dt);

        // --- Glissade / accroupi ---
        if (crouchPressed && grounded && !sliding && hv.magnitude >= slideMinSpeed)
        {
            sliding = true;
            hv += hv.normalized * slideBoost;
        }
        if (sliding && (!crouchHeld || hv.magnitude < slideStopSpeed || (!grounded && Time.time - lastGroundedTime > 0.3f)))
            sliding = false;
        SetCrouched(sliding || crouchHeld);

        // --- Escalade de rebord (automatique en l'air, avec saut au sol) ---
        bool wantsMantle = move.y > 0.1f && !crouched && (!grounded || Time.time - lastJumpPressedTime < jumpBuffer);
        if (wantsMantle && TryStartMantle())
        {
            lastJumpPressedTime = -10f;
            UpdateCamera(dt);
            return;
        }

        // --- Escalade murale : sauter face à un mur fait grimper quelques mètres ---
        if (!climbing && !climbUsed && !crouched && move.y > 0.1f && Time.time - lastJumpPressedTime < jumpBuffer &&
            Physics.Raycast(transform.position + Vector3.up * 1.0f, transform.forward, out RaycastHit climbHit, cc.radius + 0.55f, ParkourUtil.Mask, QueryTriggerInteraction.Ignore) &&
            ParkourUtil.IsWall(climbHit.normal) && Vector3.Dot(transform.forward, -climbHit.normal) > 0.6f)
        {
            climbing = true;
            climbUsed = true;
            climbT = 0f;
            climbNormal = climbHit.normal;
            lastJumpPressedTime = -10f;
            StopWallRun();
        }
        if (climbing)
        {
            climbT += dt;
            bool wallStill = Physics.Raycast(transform.position + Vector3.up * 1.0f, -climbNormal, cc.radius + 0.6f, ParkourUtil.Mask, QueryTriggerInteraction.Ignore);
            if (climbT > wallClimbTime || !wallStill || move.y <= 0.1f)
            {
                climbing = false;
                if (!wallStill) velocity.y = Mathf.Max(velocity.y, 4f); // passe le rebord
            }
            else
            {
                velocity.y = wallClimbSpeed * (1f - 0.45f * climbT / wallClimbTime);
                velocity.x = -climbNormal.x * 1.5f;
                velocity.z = -climbNormal.z * 1.5f;
                cc.Move(velocity * dt);
                if (TryStartMantle()) climbing = false;
                UpdateCamera(dt);
                return;
            }
        }

        // --- Grind : en l'air, on se pose sur une barre ---
        if (!grounded && !crouched && map != null && map.rails.Count > 0 && velocity.y <= 3f && TryStartGrind(map, hv))
        {
            UpdateCamera(dt);
            return;
        }

        // --- Course sur les murs ---
        if (!grounded && !crouched) UpdateWallRun(move, hv);
        else if (wallRunning) StopWallRun();

        float targetSpeed = crouched ? crouchSpeed : (sprintHeld && move.y > 0.1f ? sprintSpeed : runSpeed);
        if (move.y > 0.1f && !crouched) targetSpeed = Mathf.Max(targetSpeed, boostSpeed);

        if (wallRunning)
        {
            Vector3 along = Vector3.Cross(wallNormal, Vector3.up);
            if (Vector3.Dot(along, transform.forward) < 0f) along = -along;
            float spd = Mathf.Max(Vector3.Dot(hv, along), wallRunSpeed);
            hv = along * spd - wallNormal * 1.5f;
            velocity.y = Mathf.Max(velocity.y - wallRunGravity * dt, -2f);
            wallRunTimer += dt;
        }
        else if (sliding)
        {
            hv = Vector3.MoveTowards(hv, Vector3.zero, slideFriction * (onIce ? 0.15f : 1f) * dt);
            // On peut diriger un peu sa glissade
            if (wish.sqrMagnitude > 0.01f && hv.sqrMagnitude > 0.01f) hv = Vector3.RotateTowards(hv, wish.normalized * hv.magnitude, 1.4f * dt, 0f);
            hv += wish * 3f * dt;
            // Glisser dans une pente fait accélérer
            if (Physics.Raycast(transform.position + Vector3.up * 0.3f, Vector3.down, out RaycastHit ground, 0.8f, ParkourUtil.Mask, QueryTriggerInteraction.Ignore) && ground.normal.y < 0.98f)
            {
                Vector3 downhill = Vector3.ProjectOnPlane(Vector3.down, ground.normal);
                downhill.y = 0f;
                hv += downhill * 22f * dt;
            }
            if (Time.time >= slidePuffAt)
            {
                slidePuffAt = Time.time + 0.09f;
                Fx.Puff(transform.position, 1);
            }
        }
        else if (grounded)
        {
            float accel = (Time.time < stunUntil ? groundAccel * 0.15f : groundAccel) * (onIce ? 0.08f : 1f);
            hv = Vector3.MoveTowards(hv, wish * targetSpeed, accel * dt);
        }
        else
        {
            float cap = Mathf.Max(hv.magnitude, targetSpeed);
            hv += wish * airAccel * dt;
            if (hv.magnitude > cap) hv = hv.normalized * cap;
        }

        // --- Saut ---
        if (Time.time - lastJumpPressedTime < jumpBuffer)
        {
            if (wallRunning)
            {
                hv += wallNormal * wallJumpOut + transform.forward * 2f;
                velocity.y = wallJumpUp;
                lastWallNormal = wallNormal;
                wallReattachTime = Time.time + 0.35f;
                StopWallRun();
                lastJumpPressedTime = -10f;
            }
            else if (Time.time - lastGroundedTime < coyoteTime)
            {
                velocity.y = jumpSpeed;
                lastGroundedTime = -10f;
                lastJumpPressedTime = -10f;
                if (sliding) hv += hv.normalized * 1.2f; // saut depuis une glissade : petit élan en plus
                sliding = false;
            }
        }

        // --- Gravité ---
        if (!wallRunning)
        {
            float g = gravity * ((velocity.y < 0f || !jumpHeld) ? fallMultiplier : 1f);
            velocity.y -= g * dt;
            if (grounded && velocity.y <= 0f)
            {
                // Collé au sol dans les pentes (sinon on décolle en dévalant une rampe à pleine vitesse)
                float stick = 2f;
                if (Physics.Raycast(transform.position + Vector3.up * 0.3f, Vector3.down, out RaycastHit slope, 1.2f, ParkourUtil.Mask, QueryTriggerInteraction.Ignore) && slope.normal.y > 0.5f && slope.normal.y < 0.999f)
                {
                    float tan = Mathf.Sqrt(1f - slope.normal.y * slope.normal.y) / slope.normal.y;
                    stick += new Vector2(hv.x, hv.z).magnitude * tan * 1.2f;
                }
                velocity.y = -stick;
            }
        }

        velocity.x = hv.x;
        velocity.z = hv.z;
        CollisionFlags flags = cc.Move(velocity * dt);
        if ((flags & CollisionFlags.Above) != 0 && velocity.y > 0f) velocity.y = 0f;
        if (!wallRunning)
        {
            // La vitesse réelle (après collisions) ne sert qu'à ralentir : quand le moteur physique nous
            // décolle d'un mur, ce petit déplacement divisé par une image très courte ferait une vitesse énorme
            Vector3 real = cc.velocity;
            Vector2 realFlat = new Vector2(real.x, real.z), wanted = new Vector2(velocity.x, velocity.z);
            if (realFlat.magnitude > wanted.magnitude + 0.5f) realFlat = realFlat.normalized * wanted.magnitude;
            velocity.x = realFlat.x;
            velocity.z = realFlat.y;
        }
        // Garde-fou : jamais plus de 40 m/s à l'horizontale (évite d'être éjecté de la carte par un bug de collision)
        Vector2 flatV = new Vector2(velocity.x, velocity.z);
        if (flatV.magnitude > 40f)
        {
            Debug.LogWarning($"[Vitesse] {flatV.magnitude:0} m/s ramenés à 40 (au sol {grounded}, glissade {sliding})");
            flatV = flatV.normalized * 40f;
            velocity.x = flatV.x;
            velocity.z = flatV.y;
        }

        if (transform.position.y < -25f) Teleport(spawnPoint, spawnYaw);

        // Bruits de pas
        if (grounded && !sliding)
        {
            float spd = HorizontalSpeed;
            stepDist += spd * dt;
            if (spd > 2f && stepDist > 2.1f)
            {
                stepDist = 0f;
                steps.pitch = Random.Range(0.85f, 1.15f);
                steps.PlayOneShot(Sfx.Step, 0.25f);
            }
        }

        UpdateCamera(dt);
    }

    // ---------------------------------------------------------------- Spectateur (mode Bombe)

    void UpdateSpectator(float dt, bool canControl)
    {
        var living = new System.Collections.Generic.List<TagRunner>(TagRunner.Living);
        if (living.Count == 0 || cam == null) return;
        if (canControl && (input.JumpDown || input.SlapDown)) spectateIndex++;
        var target = living[Mathf.Abs(spectateIndex) % living.Count];
        Spectating = target;

        if (canControl)
        {
            yaw += input.Look.x;
            pitch = Mathf.Clamp(pitch - input.Look.y, -20f, 60f);
        }
        Quaternion rot = Quaternion.Euler(Mathf.Max(pitch, 8f) + 10f, yaw, 0f);
        Vector3 focus = target.transform.position + Vector3.up * 1.5f;
        Vector3 wanted = focus - rot * Vector3.forward * 6f;
        if (Physics.SphereCast(focus, 0.25f, wanted - focus, out RaycastHit hit, 6f, ParkourUtil.Mask, QueryTriggerInteraction.Ignore))
            wanted = focus + (wanted - focus).normalized * Mathf.Max(0.8f, hit.distance - 0.2f);
        cam.transform.position = Vector3.Lerp(cam.transform.position, wanted, Mathf.Min(1f, 10f * dt));
        cam.transform.rotation = Quaternion.LookRotation(focus - cam.transform.position);
        cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, baseFov, 5f * dt);
    }

    /// <summary>Joueur regardé quand on est éliminé.</summary>
    public TagRunner Spectating { get; private set; }

    // ---------------------------------------------------------------- Accroupi

    void SetCrouched(bool want)
    {
        if (want == crouched) return;
        if (!want)
        {
            Vector3 bottom = transform.position + Vector3.up * (cc.radius + 0.05f);
            Vector3 top = transform.position + Vector3.up * (2f - cc.radius);
            if (Physics.CheckCapsule(bottom, top, cc.radius * 0.95f, ParkourUtil.Mask, QueryTriggerInteraction.Ignore))
                return;
        }
        crouched = want;
        cc.height = want ? 1f : 2f;
        cc.center = new Vector3(0f, cc.height / 2f, 0f);
        if (visual) visual.SetCrouched(want);
    }

    // ---------------------------------------------------------------- Murs

    void UpdateWallRun(Vector2 move, Vector3 hv)
    {
        bool canRun = move.y > 0.1f && hv.magnitude > 5f;
        if (!canRun)
        {
            if (wallRunning) StopWallRun();
            return;
        }

        Vector3 origin = transform.position + Vector3.up;
        RaycastHit hit;
        bool found = false, right = false;
        if (Physics.Raycast(origin, transform.right, out hit, wallCheckDistance, ParkourUtil.Mask, QueryTriggerInteraction.Ignore) && ParkourUtil.IsWall(hit.normal))
        {
            found = true;
            right = true;
        }
        else if (Physics.Raycast(origin, -transform.right, out hit, wallCheckDistance, ParkourUtil.Mask, QueryTriggerInteraction.Ignore) && ParkourUtil.IsWall(hit.normal))
        {
            found = true;
        }

        if (!found)
        {
            if (wallRunning) StopWallRun();
            return;
        }

        if (!wallRunning)
        {
            if (Time.time < wallReattachTime && Vector3.Dot(hit.normal, lastWallNormal) > 0.8f) return;
            if (Vector3.Dot(hit.normal, lastWallNormal) < 0.5f) wallRunTimer = 0f;
            if (wallRunTimer >= wallRunMaxTime) return;
            wallRunning = true;
            velocity.y = Mathf.Clamp(velocity.y, 1.5f, 3.5f); // petite montée, pas une fusée le long du mur
        }
        else if (wallRunTimer >= wallRunMaxTime)
        {
            lastWallNormal = wallNormal;
            StopWallRun();
            return;
        }

        wallNormal = hit.normal;
        wallOnRight = right;
    }

    void StopWallRun() { wallRunning = false; }

    // ---------------------------------------------------------------- Rebords

    bool TryStartMantle()
    {
        if (!ParkourUtil.FindLedge(transform.position, transform.forward, cc.radius, mantleMinHeight, mantleMaxHeight, out Vector3 target))
            return false;

        mantling = true;
        mantleFrom = transform.position;
        mantleTo = target;
        mantleT = 0f;
        mantleExitSpeed = Mathf.Max(HorizontalSpeed, runSpeed * 0.8f);
        StopWallRun();
        sliding = false;
        cc.enabled = false;
        return true;
    }

    void UpdateMantle(float dt)
    {
        mantleT += dt / mantleDuration;
        float t = Mathf.Clamp01(mantleT);
        Vector3 up = new Vector3(mantleFrom.x, mantleTo.y, mantleFrom.z);
        transform.position = t < 0.5f
            ? Vector3.Lerp(mantleFrom, up, t * 2f)
            : Vector3.Lerp(up, mantleTo, (t - 0.5f) * 2f);

        if (t >= 1f)
        {
            mantling = false;
            cc.enabled = true;
            velocity = transform.forward * mantleExitSpeed;
        }
    }

    // ---------------------------------------------------------------- Grind

    bool TryStartGrind(MapInfo map, Vector3 hv)
    {
        Vector3 feet = transform.position;
        foreach (var rail in map.rails)
        {
            if (rail == lastRail && Time.time < grindCooldownUntil) continue;
            Vector3 ab = rail.b - rail.a;
            float len = ab.magnitude;
            if (len < 0.5f) continue;
            Vector3 dir = ab / len;
            float t = Mathf.Clamp(Vector3.Dot(feet - rail.a, dir), 0f, len);
            Vector3 p = rail.a + dir * t;
            Vector3 flat = feet - p;
            float dy = flat.y - 0.1f;
            flat.y = 0f;
            if (flat.magnitude > 0.95f || dy < -0.7f || dy > 0.9f) continue; // barre « aimantée » : facile à attraper
            if (t < 0.3f || t > len - 0.3f) continue;

            grinding = true;
            grindRail = rail;
            grindT = t;
            Vector3 flatDir = new Vector3(dir.x, 0f, dir.z);
            float along = flatDir.sqrMagnitude > 0.001f ? Vector3.Dot(hv, flatDir.normalized) : 0f;
            grindDir = along >= 0f ? 1 : -1;
            grindSpeed = Mathf.Max(Mathf.Abs(along), 11f);
            sliding = false;
            wallRunning = false;
            climbing = false;
            Fx.Puff(p, 6);
            steps.pitch = 2f;
            steps.PlayOneShot(Sfx.Land, 0.7f);
            return true;
        }
        return false;
    }

    void StopGrind(float cooldown = 0.35f)
    {
        grinding = false;
        lastRail = grindRail;
        grindCooldownUntil = Time.time + cooldown;
    }

    void UpdateGrind(float dt, bool crouchPressed)
    {
        Vector3 ab = grindRail.b - grindRail.a;
        float len = ab.magnitude;
        Vector3 dir = ab / len * grindDir;

        // Ça accélère dans les descentes, ça ralentit un peu dans les montées
        grindSpeed = Mathf.Clamp(grindSpeed + (-dir.y * 24f + 1.5f) * dt, 6f, 24f);
        grindT += grindSpeed * dt * grindDir;
        velocity = dir * grindSpeed;

        bool jump = Time.time - lastJumpPressedTime < jumpBuffer;
        if (jump)
        {
            lastJumpPressedTime = -10f;
            StopGrind();
            velocity.y = jumpSpeed + Mathf.Max(0f, velocity.y);
            Vector3 h = new Vector3(velocity.x, 0f, velocity.z);
            velocity.x = h.x * 1.05f;
            velocity.z = h.z * 1.05f;
            lastGroundedTime = -10f;
            return;
        }
        if (crouchPressed) { StopGrind(); return; }
        if (grindT < 0f || grindT > len)
        {
            // Bout de la barre : on s'envole avec l'élan
            StopGrind(0.2f);
            velocity.y = Mathf.Max(velocity.y, 1.5f);
            return;
        }

        Vector3 target = grindRail.a + ab / len * grindT + Vector3.up * 0.1f;
        cc.Move(target - transform.position);
        if ((transform.position - target).sqrMagnitude > 0.09f) { StopGrind(); return; } // bloqué par un obstacle

        if (Time.time >= grindFxAt)
        {
            grindFxAt = Time.time + 0.05f;
            Fx.Sparks(transform.position + Vector3.up * 0.05f, -dir);
            steps.pitch = Random.Range(0.9f, 1.2f) + grindSpeed * 0.02f;
            steps.PlayOneShot(Sfx.Grind, 0.3f);
        }
        airPeakY = transform.position.y;
    }

    // ---------------------------------------------------------------- Caméra

    void UpdateCamera(float dt)
    {
        if (cam == null) return;
        float targetRoll = wallRunning ? (wallOnRight ? 12f : -12f) : grinding ? 4f * grindDir : 0f;
        camRoll = Mathf.Lerp(camRoll, targetRoll, 10f * dt);

        landDip = Mathf.MoveTowards(landDip, 0f, dt * 1.2f);
        eyeY = Mathf.Lerp(eyeY, (crouched ? crouchEyeHeight : standEyeHeight) - landDip, 14f * dt);
        Vector3 shakeOffset = shake > 0f ? Random.insideUnitSphere * shake * 0.06f : Vector3.zero;
        shake = Mathf.MoveTowards(shake, 0f, dt * 4f);

        cam.transform.localPosition = new Vector3(0f, eyeY, 0f) + shakeOffset;
        cam.transform.localRotation = Quaternion.Euler(pitch, 0f, camRoll);

        float speed01 = Mathf.InverseLerp(runSpeed, sprintSpeed + 4f, HorizontalSpeed);
        cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, baseFov + maxFovBoost * speed01, 8f * dt);
    }
}
