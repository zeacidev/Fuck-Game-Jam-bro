using UnityEngine;

/// <summary>
/// Slows an enemy's fall and shows a parachute while it is in the air.
/// While high up the enemy only drifts gently around (the AI scripts hold still);
/// once it is within 'chaseStartHeight' of the ground it starts heading for the player,
/// still under the parachute, which only goes away when it lands.
/// The parachute is spawned as a separate object (not a child), so it is never squashed by the
/// enemy's scale. Move it with 'pivot': select the enemy to see a yellow preview in the Scene view.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody))]
public class ParachuteDescent : MonoBehaviour
{
    [Header("Parachute")]
    public GameObject parachutePrefab;
    [Tooltip("Where the parachute sits, relative to the enemy's centre (world units). Turns with the enemy's facing.")]
    public Vector3 pivot = new Vector3(0f, 0.9f, 0f);
    [Tooltip("Extra rotation of the parachute (euler angles).")]
    public Vector3 pivotRotation = Vector3.zero;
    public float parachuteScale = 1f;
    [Tooltip("Turn the parachute with the enemy's facing (yaw only).")]
    public bool followEnemyYaw = true;
    public float openTime = 0.25f;
    public float closeTime = 0.12f;

    [Header("Sway")]
    [Tooltip("How far the parachute rocks back and forth, in degrees.")]
    public float swayAngle = 7f;
    [Tooltip("Rocks per second. Keep it low for a slow, windy sway.")]
    public float swaySpeed = 0.5f;

    [Header("Fall")]
    [Tooltip("Max downward speed while the parachute is open.")]
    public float fallSpeed = 2.5f;
    [Tooltip("The parachute opens once the enemy is falling faster than this.")]
    public float deployVelocity = 3f;
    [Tooltip("How far above the ground counts as 'about to land' (the parachute closes).")]
    public float groundCheckDistance = 0.25f;
    [Tooltip("Only use the parachute for the first drop (e.g. from the bus), not after being knocked into the air.")]
    public bool onlyFirstDrop = true;

    [Header("Drift & chase")]
    [Tooltip("Slow sideways wind drift while high up (each enemy picks its own direction).")]
    public float driftSpeed = 0.7f;
    [Tooltip("How quickly the drift direction changes.")]
    public float driftTurnRate = 0.15f;
    [Tooltip("Below this height above the ground the enemy stops drifting and heads for the player (parachute stays open until landing).")]
    public float chaseStartHeight = 4f;

    /// <summary>True while the enemy should just drift: the AI scripts skip their movement.</summary>
    public bool Drifting { get; private set; }

    private Rigidbody rb;
    private Collider col;
    private Transform chute;
    private bool deployed;
    private bool finished;
    private bool hasBeenGrounded;
    private float open01;
    private float seed;
    private float swayPhase;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        col = GetComponent<Collider>();
        seed = Random.value * 100f;
        swayPhase = Random.value * 6.2832f;
    }

    private void OnDisable()
    {
        Drifting = false;
        if (chute != null) chute.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (chute != null) Destroy(chute.gameObject);
    }

    private void FixedUpdate()
    {
        if (rb == null) return;
        if (finished) { Drifting = false; return; }

        float groundDist = DistanceToGround();
        bool grounded = groundDist <= groundCheckDistance;
        if (grounded) hasBeenGrounded = true;

        Vector3 v = rb.linearVelocity;

        if (!deployed)
        {
            if (!grounded && v.y < -deployVelocity) deployed = true;
        }
        else if (grounded)
        {
            deployed = false;
            if (onlyFirstDrop) finished = true;
        }

        if (deployed && v.y < -fallSpeed)
        {
            v.y = -fallSpeed;
        }

        // High up: just float around slowly. Low down: the AI takes over and goes for the player.
        Drifting = !finished && !grounded && (deployed || !hasBeenGrounded) && groundDist > chaseStartHeight;
        if (Drifting)
        {
            float angle = Mathf.PerlinNoise(seed, Time.time * driftTurnRate) * 720f;
            Vector3 dir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            v.x = dir.x * driftSpeed;
            v.z = dir.z * driftSpeed;
        }

        rb.linearVelocity = v;
    }

    private float DistanceToGround()
    {
        Vector3 origin = col != null ? col.bounds.center : transform.position;
        float extent = col != null ? col.bounds.extents.y : 0.5f;
        if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 500f, ~0, QueryTriggerInteraction.Ignore))
            return hit.distance - extent;
        return float.MaxValue;
    }

    private void LateUpdate()
    {
        float target = deployed ? 1f : 0f;
        float time = Mathf.Max(0.01f, deployed ? openTime : closeTime);
        open01 = Mathf.MoveTowards(open01, target, Time.deltaTime / time);

        if (open01 <= 0f)
        {
            if (chute != null && chute.gameObject.activeSelf) chute.gameObject.SetActive(false);
            return;
        }

        if (chute == null)
        {
            if (parachutePrefab == null) return;
            chute = Instantiate(parachutePrefab).transform;
            foreach (Collider c in chute.GetComponentsInChildren<Collider>()) c.enabled = false;
        }
        if (!chute.gameObject.activeSelf) chute.gameObject.SetActive(true);

        // Slow rocking, like a pendulum hanging from the enemy
        float t = Time.time * swaySpeed * 6.2832f + swayPhase;
        Quaternion sway = Quaternion.Euler(
            Mathf.Sin(t * 0.73f + 1.3f) * swayAngle * 0.5f,
            0f,
            Mathf.Sin(t) * swayAngle);

        Quaternion yaw = Yaw();
        chute.SetPositionAndRotation(
            transform.position + yaw * (sway * pivot),
            yaw * sway * Quaternion.Euler(pivotRotation));
        chute.localScale = Vector3.one * (parachuteScale * Mathf.SmoothStep(0f, 1f, open01));
    }

    private Quaternion Yaw()
    {
        return followEnemyYaw ? Quaternion.Euler(0f, transform.eulerAngles.y, 0f) : Quaternion.identity;
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 p = transform.position + Yaw() * pivot;
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(transform.position, p);
        Gizmos.DrawWireSphere(p, 0.12f);

        if (parachutePrefab == null) return;
        Matrix4x4 root = Matrix4x4.TRS(p, Yaw() * Quaternion.Euler(pivotRotation), Vector3.one * parachuteScale);
        Matrix4x4 inv = parachutePrefab.transform.worldToLocalMatrix;
        foreach (MeshFilter mf in parachutePrefab.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            Gizmos.matrix = root * inv * mf.transform.localToWorldMatrix;
            Gizmos.DrawWireMesh(mf.sharedMesh);
        }
        Gizmos.matrix = Matrix4x4.identity;
    }
}
