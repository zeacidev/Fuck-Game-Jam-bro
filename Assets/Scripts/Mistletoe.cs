using UnityEngine;

/// Trap left by an idle Christmas Lover: stepping in it slows you for a few seconds.
public class Mistletoe : MonoBehaviour
{
    const float Radius = 1.2f;
    Transform player;

    public static void Spawn(Vector3 at)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "Mistletoe";
        Destroy(go.GetComponent<Collider>());
        go.transform.position = at + Vector3.up * 0.03f;
        go.transform.localScale = new Vector3(Radius * 2f, 0.03f, Radius * 2f);
        go.GetComponent<Renderer>().material.color = new Color(0.15f, 0.8f, 0.25f);
        go.AddComponent<Mistletoe>();
        Destroy(go, 25f);
    }

    void Start()
    {
        var found = FindFirstObjectByType<FirstPersonController>();
        if (found != null) player = found.transform;
    }

    void Update()
    {
        if (player == null) return;
        Vector3 d = player.position - transform.position;
        if (Mathf.Abs(d.y) > 2f || d.x * d.x + d.z * d.z > Radius * Radius) return;
        player.GetComponent<FirstPersonController>().Slow(0.45f, 2.5f);
        Destroy(gameObject);
    }

    void OnDestroy() => Destroy(GetComponent<Renderer>().material);
}
