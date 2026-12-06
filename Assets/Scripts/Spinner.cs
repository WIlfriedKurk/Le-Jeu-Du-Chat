using UnityEngine;

/// <summary>Fait tourner une pièce de personnage (hélice du chapeau, auréole) et la fait flotter un peu.</summary>
public class Spinner : MonoBehaviour
{
    public float speed = 360f;
    public float bob;
    Vector3 basePos;
    float phase;

    void Start()
    {
        basePos = transform.localPosition;
        phase = Random.value * 6.28f;
    }

    void Update()
    {
        transform.localRotation = Quaternion.Euler(0f, Time.time * speed % 360f, 0f);
        if (bob > 0f) transform.localPosition = basePos + new Vector3(0f, Mathf.Sin(Time.time * 2.2f + phase) * bob, 0f);
    }
}
