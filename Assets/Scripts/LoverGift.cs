using UnityEngine;

/// A present thrown by Christmas Lover: stuns you on hit.
public class LoverGift : MonoBehaviour
{
    public static void Spawn(Vector3 from, Vector3 velocity, Collider thrower)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "Lover Gift";
        go.transform.position = from;
        go.transform.localScale = Vector3.one * 0.45f;
        go.GetComponent<Renderer>().material.color = new Color(0.9f, 0.1f, 0.15f);
        var col = go.GetComponent<Collider>();
        col.isTrigger = true; // checked by hand below, so it never blocks anything
        go.AddComponent<LoverGift>().velocity = velocity;
        Destroy(go, 3f);
    }

    const float StunTime = 1f;
    Vector3 velocity;

    void FixedUpdate()
    {
        velocity += Physics.gravity * Time.fixedDeltaTime;
        transform.position += velocity * Time.fixedDeltaTime;
        transform.Rotate(300f * Time.fixedDeltaTime, 200f * Time.fixedDeltaTime, 0f);

        foreach (var c in Physics.OverlapSphere(transform.position, 0.35f, ~0, QueryTriggerInteraction.Ignore))
        {
            var player = c.GetComponentInParent<FirstPersonController>();
            if (player != null)
            {
                player.Stun(StunTime);
                Destroy(gameObject);
                return;
            }
            if (c.attachedRigidbody == null) { Destroy(gameObject); return; } // hit the world
        }
    }

    void OnDestroy() => Destroy(GetComponent<Renderer>().material);
}
