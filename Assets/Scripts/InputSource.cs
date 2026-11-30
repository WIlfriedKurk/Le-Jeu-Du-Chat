using UnityEngine;

/// <summary>Entrées d'un joueur, lues une fois par image par le gestionnaire de partie.</summary>
public abstract class PlayerInputSource
{
    public Vector2 Move;   // x = droite, y = avant
    public Vector2 Look;   // degrés pour cette image (x = gauche/droite, y = haut)
    public bool JumpDown, JumpHeld, Sprint, CrouchHeld, CrouchDown, SlapDown;

    public abstract bool UsesMouse { get; }
    public abstract string Label { get; }
    public abstract void Poll(float dt);

    public void Clear()
    {
        Move = Look = Vector2.zero;
        JumpDown = JumpHeld = Sprint = CrouchHeld = CrouchDown = SlapDown = false;
    }
}

public class KeyboardMouseInput : PlayerInputSource
{
    public static float Sensitivity = 2.2f;
    public override bool UsesMouse => true;
    public override string Label => "Clavier + souris";

    public override void Poll(float dt)
    {
        float x = 0f, y = 0f;
        // Compatible AZERTY (ZQSD) et QWERTY (WASD)
        if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.Z) || Input.GetKey(KeyCode.UpArrow)) y += 1f;
        if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) y -= 1f;
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.Q) || Input.GetKey(KeyCode.LeftArrow)) x -= 1f;
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) x += 1f;
        Move = new Vector2(x, y);

        bool locked = Cursor.lockState == CursorLockMode.Locked;
        Look = locked ? new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * Sensitivity : Vector2.zero;

        JumpDown = Input.GetKeyDown(KeyCode.Space);
        JumpHeld = Input.GetKey(KeyCode.Space);
        Sprint = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        CrouchHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C);
        CrouchDown = Input.GetKeyDown(KeyCode.LeftControl) || Input.GetKeyDown(KeyCode.C);
        SlapDown = locked && Input.GetMouseButtonDown(0);
    }
}

/// <summary>
/// Manette (Xbox ou compatible). A = sauter, X / RB / gâchette = claque,
/// B ou clic stick droit = glisser, LB ou clic stick gauche = sprint.
/// </summary>
public class GamepadInput : PlayerInputSource
{
    public static float LookSpeed = 200f; // degrés par seconde au maximum

    readonly int pad; // 1 à 4
    float triggerPrev;

    public GamepadInput(int pad) { this.pad = Mathf.Clamp(pad, 1, 8); }

    public override bool UsesMouse => false;
    public override string Label => $"Manette {pad}";

    KeyCode Key(int button) => (KeyCode)((int)KeyCode.Joystick1Button0 + (pad - 1) * 20 + button);
    bool Btn(int b) => Input.GetKey(Key(b));
    bool BtnDown(int b) => Input.GetKeyDown(Key(b));

    static float Axis(string name)
    {
        try { return Input.GetAxisRaw(name); }
        catch { return 0f; }
    }

    public bool StartPressed => BtnDown(7);

    public override void Poll(float dt)
    {
        Vector2 m = new Vector2(Axis($"J{pad}X"), Axis($"J{pad}Y"));
        if (m.magnitude < 0.2f) m = Vector2.zero;
        else if (m.magnitude > 1f) m.Normalize();
        Move = m;

        Vector2 l = new Vector2(Axis($"J{pad}RX"), Axis($"J{pad}RY"));
        if (l.magnitude < 0.15f) l = Vector2.zero;
        l *= l.magnitude; // courbe : plus précis près du centre
        Look = l * LookSpeed * dt;

        JumpDown = BtnDown(0);
        JumpHeld = Btn(0);
        CrouchHeld = Btn(1) || Btn(9);
        CrouchDown = BtnDown(1) || BtnDown(9);
        Sprint = Btn(4) || Btn(8);

        float trig = Axis($"J{pad}T");
        bool trigDown = Mathf.Abs(trig) > 0.5f && Mathf.Abs(triggerPrev) <= 0.5f;
        triggerPrev = trig;
        SlapDown = BtnDown(2) || BtnDown(5) || trigDown;
    }
}

/// <summary>Clavier + souris et manette 1 en même temps (joueur seul ou en ligne).</summary>
public class CombinedInput : PlayerInputSource
{
    readonly KeyboardMouseInput kb = new KeyboardMouseInput();
    readonly GamepadInput pad = new GamepadInput(1);

    public override bool UsesMouse => true;
    public override string Label => "Clavier + souris ou manette 1";

    public override void Poll(float dt)
    {
        kb.Poll(dt);
        pad.Poll(dt);
        Move = Vector2.ClampMagnitude(kb.Move + pad.Move, 1f);
        Look = kb.Look + pad.Look;
        JumpDown = kb.JumpDown || pad.JumpDown;
        JumpHeld = kb.JumpHeld || pad.JumpHeld;
        Sprint = kb.Sprint || pad.Sprint;
        CrouchHeld = kb.CrouchHeld || pad.CrouchHeld;
        CrouchDown = kb.CrouchDown || pad.CrouchDown;
        SlapDown = kb.SlapDown || pad.SlapDown;
    }
}
