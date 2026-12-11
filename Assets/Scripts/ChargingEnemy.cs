using System.Collections;
using UnityEngine;

public class ChargingEnemy : MonoBehaviour
{
    private enum EnemyState
    {
        Idle,
        Approaching,
        Charging,
        Leaping,
        Recovering,
        Stunned
    }

    [Header("Detection")]
    [SerializeField] private Transform player;
    [SerializeField] private float detectionRange = 20f;
    [SerializeField] private float attackRange = 5f;

    [Header("Movement")]
    [SerializeField] private float moveSpeed = 4f;
    [SerializeField] private float rotationSpeed = 8f;

    [Header("Attack")]
    [SerializeField] private float chargeTime = 1.5f;
    [SerializeField] private float leapSpeed = 12f;
    [SerializeField] private float jumpForce = 8f;
    [SerializeField] private float damage = 15f;

    [Header("Recovery")]
    [SerializeField] private float recoveryTime = 5f;

    [Header("Wall Stun")]
    [SerializeField] private float stunTime = 3f;
    [SerializeField] private float fallTime = 0.2f;
    [SerializeField] private Color stunnedTint = new Color(1f, 0.9f, 0.2f);

    private float stunElapsed;
    private Quaternion uprightRot;
    private Quaternion lyingRot;
    private Renderer rend;
    private MaterialPropertyBlock mpb;
    private RigidbodyConstraints savedConstraints;

    private Rigidbody rb;
    private ParachuteDescent parachute;
    private EnemyState state = EnemyState.Idle;

    private float timer;
    private readonly EnemyNav.Follower nav = new EnemyNav.Follower();

    private bool isGrounded;
    private bool hasDamagedPlayer;

    private Vector3 leapDirection;

    // While set in the future, a bat launch is carrying the enemy, so don't cancel its velocity.
    private float knockbackUntil;

    // Shared by all enemies so they don't each search the scene.
    private static Transform cachedPlayer;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        parachute = GetComponent<ParachuteDescent>();
        rend = GetComponentInChildren<Renderer>();

        // Keeps a manual assignment if you set one in the Inspector.
        if (player == null)
            FindPlayer();
    }

    private void Update()
    {
        // Retry if the player doesn't exist yet or was destroyed (respawn, etc.)
        if (player == null)
        {
            FindPlayer();
            return;
        }

        float distance = HorizontalDistance(
            transform.position,
            player.position
        );

        switch (state)
        {
            case EnemyState.Idle:

                if (distance <= detectionRange)
                {
                    state = EnemyState.Approaching;
                }

                break;

            case EnemyState.Approaching:

                if (distance > detectionRange)
                {
                    state = EnemyState.Idle;
                }
                else if (distance <= attackRange && isGrounded &&
                         EnemyNav.ClearLine(transform.position, player.position))
                {
                    state = EnemyState.Charging;
                    timer = chargeTime;
                }

                break;

            case EnemyState.Charging:

                FacePlayer();

                timer -= Time.deltaTime;

                if (timer <= 0f)
                {
                    Launch();
                }

                break;

            case EnemyState.Leaping:

                // No steering whatsoever while airborne.

                break;

            case EnemyState.Stunned:

                timer -= Time.deltaTime;

                if (timer <= 0f)
                    EndStun();

                break;

            case EnemyState.Recovering:

                timer -= Time.deltaTime;

                if (timer <= 0f)
                {
                    state = EnemyState.Idle;
                }

                break;
        }
    }

    private void FixedUpdate()
    {
        // Reset before collision callbacks update grounded status.
        isGrounded = false;

        if (player == null)
            return;

        bool drifting = parachute != null && parachute.Drifting;

        if (state == EnemyState.Approaching && !drifting)
        {
            MoveTowardsPlayer();
        }
        else if (state == EnemyState.Stunned)
        {
            Vector3 sv = rb.linearVelocity;
            sv.x = 0f;
            sv.z = 0f;
            rb.linearVelocity = sv;
            rb.angularVelocity = Vector3.zero;

            // Topple over onto its side and stay down.
            stunElapsed += Time.fixedDeltaTime;
            float k = Mathf.Clamp01(stunElapsed / Mathf.Max(fallTime, 0.01f));
            rb.MoveRotation(Quaternion.Slerp(uprightRot, lyingRot, k));
        }
        else if (!drifting && Time.time >= knockbackUntil &&
                 (state == EnemyState.Charging ||
                  state == EnemyState.Idle ||
                  state == EnemyState.Recovering))
        {
            // Stop horizontal movement but preserve gravity.
            Vector3 velocity = rb.linearVelocity;

            velocity.x = 0f;
            velocity.z = 0f;

            rb.linearVelocity = velocity;
        }
    }

    private void FindPlayer()
    {
        // Reuse the cached player if it's still alive.
        if (cachedPlayer != null)
        {
            player = cachedPlayer;
            return;
        }

        // Option 1: by tag (make sure your player has the "Player" tag).
        GameObject found = GameObject.FindWithTag("Player");

        if (found != null)
        {
            cachedPlayer = found.transform;
            player = cachedPlayer;
            return;
        }

        // Option 2: fallback, find by component.
        PlayerHealth health = FindFirstObjectByType<PlayerHealth>();

        if (health != null)
        {
            cachedPlayer = health.transform;
            player = cachedPlayer;
        }
    }

    private void MoveTowardsPlayer()
    {
        // Follows a path around fences, trees and buildings
        // Rushes to a repairing Christmas Lover to protect him
        bool guarding = ChristmasLover.TryGetGuardPoint(transform.position, player.position, out Vector3 guard);
        Vector3 direction = nav.Direction(transform.position, guarding ? guard : player.position);

        if (direction.sqrMagnitude < 0.001f)
            return;

        // Move horizontally towards the player.
        Vector3 velocity = rb.linearVelocity;

        float speed = moveSpeed * ChristmasLover.SpeedBoost(transform.position);
        velocity.x = direction.x * speed;
        velocity.z = direction.z * speed;

        rb.linearVelocity = velocity;

        // Face the direction of movement.
        Quaternion targetRotation = Quaternion.LookRotation(direction);

        rb.MoveRotation(
            Quaternion.Slerp(
                rb.rotation,
                targetRotation,
                rotationSpeed * Time.fixedDeltaTime
            )
        );
    }

    private void FacePlayer()
    {
        Vector3 direction = player.position - transform.position;
        direction.y = 0f;

        if (direction.sqrMagnitude < 0.001f)
            return;

        Quaternion targetRotation = Quaternion.LookRotation(direction);

        rb.MoveRotation(
            Quaternion.Slerp(
                rb.rotation,
                targetRotation,
                rotationSpeed * Time.deltaTime
            )
        );
    }

    private void Launch()
    {
        Vector3 direction = player.position - transform.position;
        direction.y = 0f;

        if (direction.sqrMagnitude < 0.001f)
            return;

        // Lock in the direction ONCE.
        leapDirection = direction.normalized;

        hasDamagedPlayer = false;

        state = EnemyState.Leaping;

        // Launch horizontally AND upwards.
        rb.linearVelocity =
            leapDirection * leapSpeed +
            Vector3.up * jumpForce;
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (state != EnemyState.Leaping)
            return;

        HandleCollision(collision);
    }

    private void OnCollisionStay(Collision collision)
    {
        // Check whether we're standing on something.
        foreach (ContactPoint contact in collision.contacts)
        {
            if (contact.normal.y > 0.5f)
            {
                isGrounded = true;

                // Only recover after landing from a leap.
                if (state == EnemyState.Leaping &&
                    rb.linearVelocity.y <= 0.1f)
                {
                    StopLeap();
                }

                break;
            }
        }
    }

    private void HandleCollision(Collision collision)
    {
        // Check for player collision.
        PlayerHealth health =
            collision.collider.GetComponentInParent<PlayerHealth>();

        if (health != null)
        {
            if (!hasDamagedPlayer)
            {
                health.TakeDamage(Mathf.RoundToInt(damage));
                hasDamagedPlayer = true;
            }

            return;
        }

        // Check for a wall.
        if (collision.contactCount == 0)
            return;

        Vector3 normal = collision.contacts[0].normal;

        // Ignore floors and ceilings.
        if (Mathf.Abs(normal.y) > 0.5f)
            return;

        // Don't stun on bumping into other enemies.
        if (collision.collider.GetComponentInParent<ChargingEnemy>() != null)
            return;

        BeginStun();
    }

    private void StopLeap()
    {
        state = EnemyState.Recovering;

        rb.linearVelocity = Vector3.zero;

        timer = recoveryTime;
    }

    // Called by BatSwing (SendMessageUpwards). Only a stunned enemy can be killed.
    public void OnBatHit()
    {
        if (state == EnemyState.Stunned)
            Destroy(gameObject);
    }

    private void BeginStun()
    {
        StopAllCoroutines();

        state = EnemyState.Stunned;
        savedConstraints = rb.constraints;
        rb.constraints = RigidbodyConstraints.None;
        timer = stunTime;
        stunElapsed = 0f;

        Vector3 v = rb.linearVelocity;
        rb.linearVelocity = new Vector3(0f, v.y, 0f);

        float yaw = rb.rotation.eulerAngles.y;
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

    private void EndStun()
    {
        rb.constraints = savedConstraints;
        rb.position += Vector3.up * 0.5f;
        rb.rotation = uprightRot;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        if (rend != null)
            rend.SetPropertyBlock(null);

        state = EnemyState.Idle;
    }

    public bool IsStunned => state == EnemyState.Stunned;

    // Called by BatSwing on a charged hit: launches the enemy back and stops it attacking for a while.
    // Does nothing to a wall-stunned enemy (that one can be killed instead).
    public void Knockback(Vector3 velocity, float stunDuration)
    {
        if (state == EnemyState.Stunned || rb == null)
            return;

        StopAllCoroutines();

        float airTime = Mathf.Max(0.3f, 2f * Mathf.Max(0f, velocity.y) / Mathf.Abs(Physics.gravity.y));

        state = EnemyState.Recovering;
        timer = stunDuration + airTime;
        knockbackUntil = Time.time + airTime;

        rb.linearVelocity = velocity;
    }

    public void Stun(float duration)
    {
        StopAllCoroutines();

        state = EnemyState.Recovering;

        rb.linearVelocity = Vector3.zero;

        timer = duration;
    }

    private float HorizontalDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;

        return Vector3.Distance(a, b);
    }
}