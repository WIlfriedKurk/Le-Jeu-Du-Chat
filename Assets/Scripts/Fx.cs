using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Petits effets visuels sans particules ni textures : éclats d'impact, poussière, explosion.
/// Les objets sont réutilisés (pas de création à chaque effet).
/// </summary>
public class Fx : MonoBehaviour
{
    class Piece
    {
        public Transform t;
        public Renderer r;
        public Vector3 vel;
        public float life, maxLife, size, grow;
        public bool gravity;
    }

    static Fx instance;
    readonly List<Piece> active = new List<Piece>();
    readonly Stack<Piece> pool = new Stack<Piece>();
    Material white, dark, warm, red;

    static Fx Get()
    {
        if (instance != null) return instance;
        var go = new GameObject("Effets");
        instance = go.AddComponent<Fx>();
        instance.InitMaterials();
        return instance;
    }

    void InitMaterials()
    {
        var factory = FindFirstObjectByType<RunnerFactory>();
        Material baseMat = factory != null ? factory.bodyBase : null;
        Material Make(Color c)
        {
            var m = baseMat != null ? new Material(baseMat) : new Material(Shader.Find("Standard"));
            m.color = c;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_EmissionColor")) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", c * 0.6f); }
            m.enableInstancing = true;
            return m;
        }
        white = Make(new Color(1f, 1f, 1f));
        dark = Make(new Color(0.15f, 0.15f, 0.16f));
        warm = Make(new Color(1f, 0.72f, 0.2f));
        red = Make(new Color(1f, 0.25f, 0.15f));
    }

    Piece Spawn(Vector3 pos, Material m, bool cube)
    {
        Piece p;
        if (pool.Count > 0) p = pool.Pop();
        else
        {
            var go = GameObject.CreatePrimitive(cube ? PrimitiveType.Cube : PrimitiveType.Sphere);
            DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            p = new Piece { t = go.transform, r = go.GetComponent<Renderer>() };
            p.r.shadowCastingMode = ShadowCastingMode.Off;
            p.r.receiveShadows = false;
        }
        p.t.gameObject.SetActive(true);
        p.t.position = pos;
        p.t.rotation = Random.rotation;
        p.r.sharedMaterial = m;
        active.Add(p);
        return p;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        for (int i = active.Count - 1; i >= 0; i--)
        {
            var p = active[i];
            p.life += dt;
            if (p.life >= p.maxLife)
            {
                p.t.gameObject.SetActive(false);
                active.RemoveAt(i);
                pool.Push(p);
                continue;
            }
            if (p.gravity) p.vel.y -= 18f * dt;
            p.vel *= 1f - 2.5f * dt;
            p.t.position += p.vel * dt;
            float k = p.life / p.maxLife;
            float s = p.grow > 0f ? p.size * (1f + p.grow * k) * (1f - k * k) : p.size * (1f - k);
            p.t.localScale = Vector3.one * Mathf.Max(0.001f, s);
        }
    }

    /// <summary>Étincelles du grind : petits éclats chauds qui retombent derrière soi.</summary>
    public static void Sparks(Vector3 at, Vector3 back)
    {
        var fx = Get();
        for (int i = 0; i < 3; i++)
        {
            var p = fx.Spawn(at, fx.warm, true);
            p.vel = back * Random.Range(2f, 5f) + Random.insideUnitSphere * 1.5f + Vector3.up * Random.Range(1f, 3f);
            p.size = Random.Range(0.04f, 0.08f);
            p.maxLife = Random.Range(0.2f, 0.35f);
            p.life = 0f;
            p.grow = 0f;
            p.gravity = true;
        }
    }

    /// <summary>Éclats blancs quand une claque touche.</summary>
    public static void Pow(Vector3 at)
    {
        var fx = Get();
        for (int i = 0; i < 9; i++)
        {
            var p = fx.Spawn(at, i % 3 == 0 ? fx.warm : fx.white, true);
            p.vel = Random.onUnitSphere * Random.Range(4f, 8f) + Vector3.up * 2f;
            p.size = Random.Range(0.08f, 0.16f);
            p.maxLife = Random.Range(0.25f, 0.4f);
            p.life = 0f;
            p.grow = 0f;
            p.gravity = true;
        }
        var ring = fx.Spawn(at, fx.white, false);
        ring.vel = Vector3.zero;
        ring.size = 0.35f;
        ring.grow = 1.6f;
        ring.maxLife = 0.16f;
        ring.life = 0f;
        ring.gravity = false;
    }

    /// <summary>Poussière au sol (atterrissage, glissade).</summary>
    public static void Puff(Vector3 at, int count = 5)
    {
        var fx = Get();
        for (int i = 0; i < count; i++)
        {
            var p = fx.Spawn(at + new Vector3(Random.Range(-0.3f, 0.3f), 0.05f, Random.Range(-0.3f, 0.3f)), fx.white, false);
            var d = Random.insideUnitCircle.normalized * Random.Range(0.8f, 2f);
            p.vel = new Vector3(d.x, Random.Range(0.3f, 1f), d.y);
            p.size = Random.Range(0.12f, 0.22f);
            p.grow = 0.8f;
            p.maxLife = Random.Range(0.3f, 0.5f);
            p.life = 0f;
            p.gravity = false;
        }
    }

    /// <summary>Explosion de la bombe.</summary>
    public static void Explosion(Vector3 at)
    {
        var fx = Get();
        var core = fx.Spawn(at, fx.warm, false);
        core.vel = Vector3.zero;
        core.size = 1.2f;
        core.grow = 3.5f;
        core.maxLife = 0.35f;
        core.life = 0f;
        core.gravity = false;
        for (int i = 0; i < 26; i++)
        {
            var m = i % 3 == 0 ? fx.dark : (i % 3 == 1 ? fx.red : fx.warm);
            var p = fx.Spawn(at, m, true);
            p.vel = Random.onUnitSphere * Random.Range(7f, 15f) + Vector3.up * 4f;
            p.size = Random.Range(0.18f, 0.4f);
            p.maxLife = Random.Range(0.5f, 0.9f);
            p.life = 0f;
            p.grow = 0f;
            p.gravity = true;
        }
        AudioSource.PlayClipAtPoint(Sfx.Boom, at, 1f);
    }
}
