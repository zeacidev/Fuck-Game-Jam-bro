using System.Collections;
using UnityEngine;

/// Attach to an enemy. When the player is in range and visible, the enemy
/// aims and throws a molotov so it lands on the player.
public class EnemyMolotovThrower : MonoBehaviour
{
    [Header("References")]
    public Molotov molotovPrefab;
    public Transform throwPoint;              // empty child at the enemy's hand
    public Transform target;                  // leave empty to auto-find the "Player" tag
    public Animator animator;                 // optional
    public string throwTrigger = "Throw";     // optional animator trigger
    public float throwDelay = 0.4f;           // wind-up time before the bottle leaves the hand

    [Header("Detection")]
    public float maxRange = 25f;
    public float minRange = 5f;               // won't throw at point-blank (would burn itself)
    public LayerMask lineOfSightBlockers = ~0;
    public float eyeHeight = 1.6f;
    public bool requireLineOfSight = true;

    [Header("Throw")]
    public float throwSpeed = 16f;
    public bool highArc = false;              // true = lobbed, false = flatter throw
    public bool leadTarget = true;            // aim where the player is going
    public float aimInaccuracy = 0.75f;       // random offset in meters so it isn't pixel perfect
    public float cooldown = 3.5f;
    public Vector2 groupThrowGap = new Vector2(0.9f, 1.6f); // seconds between throws from ANY molotov guy
    public float turnSpeed = 8f;

    [Header("Movement")]
    public float runSpeed = 5.5f;
    public float chaseRange = 45f;        // starts running at the player from this far
    public float stopDistance = 8f;       // stops closing in here (keep above minRange)
    public float weaveAmount = 0.5f;      // sideways zig-zag while running
    public float weaveFrequency = 2.5f;

    [Header("Bat Hits")]
    public int hitsToKill = 3;            // total bat hits: the first one stuns, the rest finish him
    public float stunTime = 2.5f;
    public float slideSpeed = 7f;         // knockback slide away from the player
    public float slideTime = 0.4f;
    public float fallTime = 0.15f;
    public Color stunnedTint = new Color(1f, 0.9f, 0.2f);

    Rigidbody rb;
    float weavePhase;
    readonly EnemyNav.Follower nav = new EnemyNav.Follower();
    ParachuteDescent parachute;
    bool stunned;
    float stunEnd;
    float stunElapsed;
    int hits;
    Vector3 slideVel;
    Quaternion uprightRot, lyingRot;
    RigidbodyConstraints savedConstraints;
    Renderer rend;
    MaterialPropertyBlock mpb;

    float nextThrowTime;
    static float nextGroupThrowTime;      // shared, so they take turns
    Collider body;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetShared() => nextGroupThrowTime = 0f;

    bool throwing;
    Vector3 lastTargetPos;
    Vector3 targetVelocity;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        parachute = GetComponent<ParachuteDescent>();
        rend = GetComponentInChildren<Renderer>();
        body = GetComponent<Collider>();
        if (rb != null) rb.constraints |= RigidbodyConstraints.FreezeRotation;
        weavePhase = Random.value * 6.28f;
    }

    void FixedUpdate()
    {
        if (rb == null) return;

        if (stunned)
        {
            if (Time.time >= stunEnd) { EndStun(); return; }

            slideVel = Vector3.MoveTowards(slideVel, Vector3.zero, (slideSpeed / Mathf.Max(slideTime, 0.01f)) * Time.fixedDeltaTime);
            Vector3 sv = rb.linearVelocity;
            sv.x = slideVel.x;
            sv.z = slideVel.z;
            rb.linearVelocity = sv;
            rb.angularVelocity = Vector3.zero;

            stunElapsed += Time.fixedDeltaTime;
            float k = Mathf.Clamp01(stunElapsed / Mathf.Max(fallTime, 0.01f));
            rb.MoveRotation(Quaternion.Slerp(uprightRot, lyingRot, k));
            return;
        }

        if (parachute != null && parachute.Drifting) return; // still floating around up high

        if (target == null) return;

        Vector3 to = target.position - transform.position;
        to.y = 0f;
        float dist = to.magnitude;

        Vector3 vel = rb.isKinematic ? Vector3.zero : rb.linearVelocity;

        bool guarding = ChristmasLover.TryGetGuardPoint(transform.position, target.position, out Vector3 guard);

        if (!guarding && (dist > chaseRange || (dist <= stopDistance && (!requireLineOfSight || HasLineOfSight())) || dist < 1.5f))
        {
            vel.x = 0f;
            vel.z = 0f;
            if (!rb.isKinematic) rb.linearVelocity = vel;
            return;
        }

        // Keeps running even while winding up / throwing.
        Vector3 dir = nav.Direction(transform.position, guarding ? guard : target.position);
        Vector3 side = Vector3.Cross(Vector3.up, dir);
        // Only zig-zag when nothing is in the way
        float weave = EnemyNav.ClearLine(transform.position, target.position)
            ? Mathf.Sin(Time.time * weaveFrequency + weavePhase) * weaveAmount : 0f;
        Vector3 move = (dir + side * weave).normalized * runSpeed * ChristmasLover.SpeedBoost(transform.position);

        if (rb.isKinematic)
        {
            rb.MovePosition(rb.position + move * Time.fixedDeltaTime);
        }
        else
        {
            vel.x = move.x;
            vel.z = move.z;
            rb.linearVelocity = vel;
        }

        if (dist > maxRange || !HasLineOfSight())
        {
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), turnSpeed * Time.fixedDeltaTime);
        }
    }

    // Called by BatSwing (SendMessageUpwards).
    public void OnBatHit()
    {
        hits++;
        if (hits >= hitsToKill && stunned)
        {
            Destroy(gameObject);
            return;
        }

        // Slide backwards, away from the player
        Vector3 away = -transform.forward;
        if (target != null) away = transform.position - target.position;
        away.y = 0f;
        away = away.sqrMagnitude > 0.001f ? away.normalized : -transform.forward;
        slideVel = away * slideSpeed;
        stunEnd = Time.time + stunTime;

        if (!stunned) BeginStun();
        else if (hits >= hitsToKill) Destroy(gameObject);
    }

    void BeginStun()
    {
        StopAllCoroutines();
        throwing = false;
        stunned = true;
        stunElapsed = 0f;
        savedConstraints = rb.constraints;
        rb.constraints = RigidbodyConstraints.None;

        float yaw = transform.eulerAngles.y;
        uprightRot = Quaternion.Euler(0f, yaw, 0f);
        lyingRot = uprightRot * Quaternion.Euler(0f, 0f, 90f);

        if (rend != null)
        {
            if (mpb == null) mpb = new MaterialPropertyBlock();
            rend.GetPropertyBlock(mpb);
            mpb.SetColor("_BaseColor", stunnedTint);
            mpb.SetColor("_Color", stunnedTint);
            rend.SetPropertyBlock(mpb);
        }
    }

    void EndStun()
    {
        stunned = false;
        hits = 0;
        rb.constraints = savedConstraints;
        rb.position += Vector3.up * 0.5f;
        rb.rotation = uprightRot;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        if (rend != null) rend.SetPropertyBlock(null);
        nextThrowTime = Time.time + 1f;
    }

    void Start()
    {
        if (target == null)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) target = p.transform;
        }
        if (target != null) lastTargetPos = target.position;
        nextThrowTime = Time.time + 1f;       // small grace period at spawn
    }

    void Update()
    {
        if (target == null) return;

        // Track target velocity for lead prediction
        if (Time.deltaTime > 0f)
        {
            Vector3 v = (target.position - lastTargetPos) / Time.deltaTime;
            targetVelocity = Vector3.Lerp(targetVelocity, v, 10f * Time.deltaTime);
        }
        lastTargetPos = target.position;

        if (stunned) return;
        if (throwing) return;
        if (!IsGrounded()) return;            // no throwing from the air

        float dist = Vector3.Distance(transform.position, target.position);
        if (dist > maxRange || dist < minRange) return;

        FaceTarget();

        if (Time.time < nextThrowTime || Time.time < nextGroupThrowTime) return;
        if (requireLineOfSight && !HasLineOfSight()) return;

        nextGroupThrowTime = Time.time + Random.Range(groupThrowGap.x, groupThrowGap.y);
        StartCoroutine(ThrowRoutine());
    }

    bool IsGrounded()
    {
        if (parachute != null && parachute.Drifting) return false;
        if (rb != null && !rb.isKinematic && Mathf.Abs(rb.linearVelocity.y) > 1.5f) return false;
        if (body == null) return true;
        return Physics.Raycast(body.bounds.center, Vector3.down, body.bounds.extents.y + 0.3f, ~0, QueryTriggerInteraction.Ignore);
    }

    IEnumerator ThrowRoutine()
    {
        throwing = true;
        nextThrowTime = Time.time + cooldown * Random.Range(0.85f, 1.3f);

        if (animator != null && !string.IsNullOrEmpty(throwTrigger))
            animator.SetTrigger(throwTrigger);

        // Keep facing the target during the wind-up
        float t = 0f;
        while (t < throwDelay)
        {
            t += Time.deltaTime;
            if (target != null) FaceTarget();
            yield return null;
        }

        if (target != null && IsGrounded()) Throw();
        throwing = false;
    }

    void Throw()
    {
        Vector3 start = throwPoint != null ? throwPoint.position : transform.position + Vector3.up * eyeHeight;
        Vector3 aimPoint = GetAimPoint(start);

        Vector3 velocity;
        if (!TrySolveLaunchVelocity(start, aimPoint, throwSpeed, highArc, out velocity))
        {
            // Out of reach at this speed: fall back to a 45 degree lob toward the target
            Vector3 flat = new Vector3(aimPoint.x - start.x, 0f, aimPoint.z - start.z).normalized;
            velocity = (flat + Vector3.up).normalized * throwSpeed;
        }

        Molotov m = Instantiate(molotovPrefab, start, Quaternion.identity);

        // Don't let the bottle collide with the thrower
        Collider bottleCol = m.GetComponent<Collider>();
        if (bottleCol != null)
        {
            foreach (Collider c in GetComponentsInChildren<Collider>())
                Physics.IgnoreCollision(bottleCol, c);
        }

        m.Launch(velocity);
    }

    Vector3 GetAimPoint(Vector3 start)
    {
        // Aim at the player's feet area so the fire lands on them
        Vector3 aim = target.position;

        if (leadTarget)
        {
            // Estimate flight time from distance and speed, then lead by that much
            float dist = Vector3.Distance(start, aim);
            float flightTime = dist / Mathf.Max(throwSpeed * 0.8f, 0.1f);
            Vector3 flatVel = new Vector3(targetVelocity.x, 0f, targetVelocity.z);
            aim += flatVel * flightTime;
        }

        // Random inaccuracy
        Vector2 offset = Random.insideUnitCircle * aimInaccuracy;
        aim += new Vector3(offset.x, 0f, offset.y);
        return aim;
    }

    /// Solves for the launch velocity that makes a projectile hit `end`
    /// given a fixed launch speed and the scene's gravity.
    static bool TrySolveLaunchVelocity(Vector3 start, Vector3 end, float speed, bool high, out Vector3 velocity)
    {
        velocity = Vector3.zero;

        Vector3 diff = end - start;
        Vector3 flat = new Vector3(diff.x, 0f, diff.z);
        float dx = flat.magnitude;
        float dy = diff.y;
        float g = -Physics.gravity.y;

        if (dx < 0.01f || g <= 0f) return false;

        float v2 = speed * speed;
        float disc = v2 * v2 - g * (g * dx * dx + 2f * dy * v2);
        if (disc < 0f) return false;          // target out of range at this speed

        float root = Mathf.Sqrt(disc);
        float angle = Mathf.Atan((v2 + (high ? root : -root)) / (g * dx));

        velocity = flat.normalized * (Mathf.Cos(angle) * speed) + Vector3.up * (Mathf.Sin(angle) * speed);
        return true;
    }

    void FaceTarget()
    {
        Vector3 dir = target.position - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.001f) return;
        Quaternion look = Quaternion.LookRotation(dir);
        transform.rotation = Quaternion.Slerp(transform.rotation, look, turnSpeed * Time.deltaTime);
    }

    bool HasLineOfSight()
    {
        Vector3 from = transform.position + Vector3.up * eyeHeight;
        Vector3 to = target.position + Vector3.up * 1f;
        Vector3 dir = to - from;

        if (Physics.Raycast(from, dir.normalized, out RaycastHit hit, dir.magnitude, lineOfSightBlockers, QueryTriggerInteraction.Ignore))
        {
            // Visible if the first thing hit is the target (or part of it)
            return hit.transform == target || hit.transform.IsChildOf(target);
        }
        return true;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, maxRange);
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, minRange);
    }
}
