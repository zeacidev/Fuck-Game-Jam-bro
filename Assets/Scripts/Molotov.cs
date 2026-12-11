using UnityEngine;

/// The thrown bottle. Needs a Rigidbody + Collider on the prefab.
/// Only shatters on the floor (or on a burnable character, dropping the fire to the floor below).
/// Passes through other molotovs and enemies, and bounces off walls/ceilings until it reaches the floor.
[RequireComponent(typeof(Rigidbody))]
public class Molotov : MonoBehaviour
{
    [Header("Fire")]
    public FireZone fireZonePrefab;
    public float maxFlightTime = 6f;      // safety: shatter if it never hits anything
    public float spinSpeed = 540f;        // degrees/sec, purely visual
    public float groundCheckDistance = 5f; // how far below the impact to look for the floor
    public float minFloorNormalY = 0.7f;  // how flat a surface must be to count as floor

    Rigidbody rb;
    Collider col;
    bool shattered;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        col = GetComponent<Collider>();
    }

    public void Launch(Vector3 velocity)
    {
        rb.linearVelocity = velocity;     // use rb.velocity on Unity 2022 and older
        rb.angularVelocity = Random.onUnitSphere * spinSpeed * Mathf.Deg2Rad;
        Invoke(nameof(Shatter), maxFlightTime);
    }

    void OnCollisionEnter(Collision collision)
    {
        if (shattered) return;

        Collider other = collision.collider;

        // Never explode on other molotovs or on enemies: pass straight through them
        if (other.GetComponentInParent<Molotov>() != null ||
            other.GetComponentInParent<ChargingEnemy>() != null ||
            other.GetComponentInParent<EnemyMolotovThrower>() != null ||
            other.GetComponentInParent<ChristmasLover>() != null)
        {
            if (col != null) Physics.IgnoreCollision(col, other);
            return;
        }

        ContactPoint contact = collision.GetContact(0);

        // Hit the player / something burnable: drop the fire on the floor beneath
        if (other.GetComponentInParent<IBurnable>() != null)
        {
            Shatter(contact.point, false);
            return;
        }

        // Real floor: shatter right here
        if (contact.normal.y >= minFloorNormalY)
        {
            Shatter(contact.point, true);
            return;
        }

        // Wall, ceiling, steep slope, etc: just bounce off and keep falling to the floor
    }

    void Shatter() => Shatter(transform.position, false);

    void Shatter(Vector3 point, bool contactIsFloor)
    {
        if (shattered) return;
        shattered = true;

        bool found = false;
        Vector3 spawnPos = point;
        Quaternion spawnRot = Quaternion.identity;

        if (contactIsFloor)
        {
            found = true;
            spawnPos = point + Vector3.up * 0.05f;
        }

        RaycastHit[] hits = Physics.RaycastAll(point + Vector3.up * 0.5f, Vector3.down,
                                               groundCheckDistance, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit h in hits)
        {
            // Skip characters, molotovs and enemies so we find the actual floor
            if (h.collider.GetComponentInParent<IBurnable>() != null) continue;
            if (h.collider.GetComponentInParent<Molotov>() != null) continue;
            if (h.collider.GetComponentInParent<ChargingEnemy>() != null) continue;
            if (h.collider.GetComponentInParent<EnemyMolotovThrower>() != null) continue;
            if (h.collider.GetComponentInParent<ChristmasLover>() != null) continue;
            if (h.collider.transform.IsChildOf(transform)) continue;

            // Only flat-ish surfaces count as floor
            if (h.normal.y < minFloorNormalY) continue;

            found = true;
            spawnPos = h.point + h.normal * 0.05f;
            spawnRot = Quaternion.FromToRotation(Vector3.up, h.normal);
            break;
        }

        // No floor under it: no fire in the sky
        if (found) Instantiate(fireZonePrefab, spawnPos, spawnRot);
        Destroy(gameObject);
    }
}
