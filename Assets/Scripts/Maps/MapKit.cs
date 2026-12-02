using UnityEngine;

public enum MapMat { Floor, Border, Low, Mid, Tall, Wall, Plat, Ramp, Asphalt, Concrete, Metal, Wood, Roof, Accent, Void, Checkpoint, Finish, Rail, Boost, JumpPad, Ice }

/// <summary>Matériaux utilisés par les cartes (référencés dans la scène pour être inclus dans le jeu compilé).</summary>
public class MapKit : MonoBehaviour
{
    [Tooltip("Dans l'ordre de l'énumération MapMat")]
    public Material[] materials;
    public Texture2D grid;

    Material[] extra;

    public Material Get(MapMat m)
    {
        int i = (int)m;
        if (materials != null && i < materials.Length && materials[i] != null) return materials[i];
        // Matériaux ajoutés après la création de la scène : copiés d'un matériau existant, nouvelle couleur
        if (m >= MapMat.Void)
        {
            if (extra == null) extra = new Material[7];
            int k = i - (int)MapMat.Void;
            if (extra[k] == null && materials != null && materials.Length > 0)
            {
                var src = materials[Mathf.Min((int)MapMat.Accent, materials.Length - 1)] ?? materials[0];
                extra[k] = new Material(src) { name = m.ToString() };
                Color c = m == MapMat.Void ? new Color(0.12f, 0.13f, 0.17f)
                    : m == MapMat.Checkpoint ? new Color(0.25f, 0.9f, 0.75f)
                    : m == MapMat.Finish ? new Color(1f, 0.82f, 0.2f)
                    : m == MapMat.Rail ? new Color(0.85f, 0.88f, 0.95f)
                    : m == MapMat.Boost ? new Color(1f, 0.5f, 0.1f)
                    : m == MapMat.Ice ? new Color(0.72f, 0.93f, 1f) : new Color(0.35f, 0.55f, 1f);
                if (extra[k].HasProperty("_BaseColor")) extra[k].SetColor("_BaseColor", c);
                if (extra[k].HasProperty("_Color")) extra[k].SetColor("_Color", c);
            }
            if (extra[k] != null) return extra[k];
        }
        return materials != null && materials.Length > 0 ? materials[0] : null;
    }
}
