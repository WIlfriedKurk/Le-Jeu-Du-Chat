using UnityEngine;

public enum MapMat { Floor, Border, Low, Mid, Tall, Wall, Plat, Ramp, Asphalt, Concrete, Metal, Wood, Roof, Accent }

/// <summary>Matériaux utilisés par les cartes (référencés dans la scène pour être inclus dans le jeu compilé).</summary>
public class MapKit : MonoBehaviour
{
    [Tooltip("Dans l'ordre de l'énumération MapMat")]
    public Material[] materials;
    public Texture2D grid;

    public Material Get(MapMat m)
    {
        int i = (int)m;
        if (materials != null && i < materials.Length && materials[i] != null) return materials[i];
        return materials != null && materials.Length > 0 ? materials[0] : null;
    }
}
