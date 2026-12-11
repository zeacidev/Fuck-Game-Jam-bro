using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// Walks to the nearest broken JuleDekoration and puts it back, costing you points and your combo.
/// Runs from you while travelling, throws presents, drops mistletoe and cheers up other enemies when idle.
/// One hit kills it while it is fixing, otherwise it takes several.
[RequireComponent(typeof(Rigidbody))]
public class ChristmasLover : MonoBehaviour
{
    // Filled by BatSwing when a decoration is knocked out
    public static readonly HashSet<GameObject> Broken = new HashSet<GameObject>();
    static readonly Dictionary<GameObject, ChristmasLover> claims = new Dictionary<GameObject, ChristmasLover>();

    public float moveSpeed = 5f;
    public float fixTime = 3f;
    public float fixRange = 2.5f;
    public int pointsLost = 33;
    public int pointsVariation = 3;
    public int hitsToKill = 3;
    public float hitStun = 0.6f;
    public float knockbackSpeed = 6f;
    public Color fixingTint = new Color(0.3f, 1f, 0.4f);

    [Header("Theft and bounty")]
    public int maxTheftStreak = 5;        // 33, 66, 99... capped at this many times
    public float bountyBonus = 1.25f;     // you get this much of the stolen points back

    [Header("Scaredy-cat")]
    public float fleeRange = 9f;          // won't go repairing while you're this close
    public float fleeSpeed = 8f;
    public float panicTime = 2.5f;

    [Header("Presents")]
    public float giftRange = 12f;
    public float giftCooldown = 3f;

    [Header("Idle")]
    public float mistletoeInterval = 7f;
    public float cheerRadius = 10f;
    public float cheerBoost = 1.35f;

    [Header("Warning")]
    public float guardRadius = 30f;
    public float jingleRange = 60f;

    static readonly List<ChristmasLover> all = new List<ChristmasLover>();
    Transform player;
    LineRenderer ring;
    AudioSource jingle;
    readonly EnemyNav.Follower escape = new EnemyNav.Follower();
    Vector3 escapePoint;
    GameObject avoid;
    float panicUntil, escapeUntil, nextGift, nextMistletoe, avoidUntil;
    int streak, pocket;
    bool dead;

    Rigidbody rb;
    Collider body;
    ParachuteDescent parachute;
    Renderer rend;
    BatSwing bat;
    NavMeshPath path;
    GameObject target;
    readonly Dictionary<GameObject, float> ignoreUntil = new Dictionary<GameObject, float>();
    Quaternion baseRotation;
    int corner, hits;
    float fixTimer, stunnedUntil, repathAt, stuckTimer;
    Vector3 lastPos;
    bool fixing;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetShared() { Broken.Clear(); claims.Clear(); all.Clear(); }

    void OnEnable() => all.Add(this);
    void OnDisable() => all.Remove(this);

    // Where other enemies should run to protect a repairing lover
    public static bool TryGetGuardPoint(Vector3 from, Vector3 playerPos, out Vector3 point)
    {
        point = default;
        if ((playerPos - from).sqrMagnitude < 64f) return false; // you're right there, attack instead
        foreach (var l in all)
        {
            if (!l.fixing) continue;
            float d = Flat(l.transform.position - from).magnitude;
            if (d > l.guardRadius || d < 4f) continue;
            point = l.transform.position;
            return true;
        }
        return false;
    }

    // Christmas spirit: enemies near an idle lover move faster
    public static float SpeedBoost(Vector3 at)
    {
        foreach (var l in all)
            if (l.target == null && Broken.Count == 0 && (l.transform.position - at).sqrMagnitude < l.cheerRadius * l.cheerRadius) return l.cheerBoost;
        return 1f;
    }

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        body = GetComponent<Collider>();
        parachute = GetComponent<ParachuteDescent>();
        rend = GetComponentInChildren<Renderer>();
        rb.constraints |= RigidbodyConstraints.FreezeRotation;
        baseRotation = Quaternion.Euler(0f, -transform.eulerAngles.y, 0f) * transform.rotation;
        path = new NavMeshPath();
    }

    void Start()
    {
        bat = FindFirstObjectByType<BatSwing>(FindObjectsInactive.Include);
        EnemyNav.Build();
        Broken.RemoveWhere(g => g == null);
        lastPos = rb.position;
        var found = FindFirstObjectByType<FirstPersonController>();
        if (found != null) player = found.transform;
        nextMistletoe = Time.time + mistletoeInterval;
        BuildWarning();
    }

    void BuildWarning()
    {
        // Progress ring over his head (not a child, so his scale doesn't squash it)
        ring = new GameObject("Repair Ring").AddComponent<LineRenderer>();
        ring.material = new Material(Shader.Find("Sprites/Default"));
        ring.widthMultiplier = 0.15f;
        ring.startColor = ring.endColor = fixingTint;
        ring.enabled = false;

        jingle = gameObject.AddComponent<AudioSource>();
        jingle.clip = MakeJingle();
        jingle.loop = true;
        jingle.playOnAwake = false;
        jingle.spatialBlend = 1f;
        jingle.rolloffMode = AudioRolloffMode.Linear;
        jingle.minDistance = 5f;
        jingle.maxDistance = jingleRange;
    }

    // Little bell tune made in code, so no sound file is needed
    static AudioClip MakeJingle()
    {
        const int rate = 22050;
        float[] notes = { 1319f, 1319f, 1319f, 0f, 1319f, 1319f, 1319f, 0f, 1319f, 1568f, 1047f, 1175f, 1319f, 0f };
        int len = rate * 18 / 100;
        var data = new float[len * notes.Length];
        for (int n = 0; n < notes.Length; n++)
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)rate;
                data[n * len + i] = (Mathf.Sin(6.2832f * notes[n] * t) + 0.4f * Mathf.Sin(6.2832f * notes[n] * 2.76f * t)) * Mathf.Exp(-14f * t) * 0.5f;
            }
        var clip = AudioClip.Create("Jingle", data.Length, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    void LateUpdate()
    {
        if (ring == null) return;
        ring.enabled = fixing;
        Camera cam = Camera.main;
        if (!fixing || cam == null) return;

        float progress = Mathf.Clamp01(fixTimer / fixTime);
        jingle.volume = Mathf.Lerp(0.35f, 1f, progress);
        int points = 2 + Mathf.CeilToInt(progress * 40f);
        ring.positionCount = points;
        Vector3 center = body.bounds.center + Vector3.up * (body.bounds.extents.y + 0.8f);
        for (int i = 0; i < points; i++)
        {
            float a = progress * 6.2832f * i / (points - 1);
            ring.SetPosition(i, center + (cam.transform.right * Mathf.Sin(a) + cam.transform.up * Mathf.Cos(a)) * 0.5f);
        }
    }

    bool Grounded()
    {
        if (parachute != null && parachute.Drifting) return false;
        return Physics.Raycast(body.bounds.center, Vector3.down, body.bounds.extents.y + 0.3f, ~0, QueryTriggerInteraction.Ignore);
    }

    void FixedUpdate()
    {
        if (parachute != null && parachute.Drifting) return;
        if (Time.time < stunnedUntil || !Grounded()) return;

        if (target != null && (target.activeSelf || !Broken.Contains(target))) Release();

        float playerDist = player != null ? Flat(player.position - rb.position).magnitude : float.MaxValue;
        if (playerDist < giftRange && !fixing && Time.time >= nextGift) ThrowGift();

        // Once he has started repairing he is committed, so you can sneak up on him
        if (!fixing && (Time.time < panicUntil || playerDist < fleeRange)) { Flee(); return; }

        if (target == null) PickTarget();
        if (target == null) { Idle(); return; }

        Vector3 spot = Center(target);
        float flat = Flat(spot - rb.position).magnitude;
        bool atPathEnd = path.corners.Length > 0 && corner >= path.corners.Length;

        if (fixing || flat <= fixRange || atPathEnd) { Fix(spot); return; }

        if (Time.time >= repathAt) Repath();
        if (path.corners.Length == 0 || corner >= path.corners.Length) { Move(Vector3.zero); return; }

        Vector3 step = Flat(path.corners[corner] - rb.position);
        if (step.magnitude < 0.6f) { corner++; return; }
        Vector3 dir = step.normalized;
        Move(dir * moveSpeed);
        Face(dir);

        // Give up on this one for a while if we're wedged against something
        stuckTimer += Time.fixedDeltaTime;
        if (stuckTimer >= 2f)
        {
            if (Flat(rb.position - lastPos).magnitude < 0.75f) { ignoreUntil[target] = Time.time + 10f; Release(); }
            lastPos = rb.position;
            stuckTimer = 0f;
        }
    }

    void Fix(Vector3 spot)
    {
        if (!fixing) { fixing = true; fixTimer = 0f; Tint(true); if (jingle != null) jingle.Play(); }
        Move(Vector3.zero);
        Face(Flat(spot - rb.position));
        fixTimer += Time.fixedDeltaTime;
        if (fixTimer < fixTime) return;

        target.SetActive(true);
        Broken.Remove(target);
        streak = Mathf.Min(streak + 1, maxTheftStreak);
        if (bat != null)
        {
            pocket += bat.LosePoints(pointsLost * streak + Random.Range(-pointsVariation, pointsVariation + 1));
            bat.BreakCombo();
        }
        Release();
    }

    void PickTarget()
    {
        float best = float.MaxValue;
        foreach (var d in Broken)
        {
            if (d == null || d.activeSelf) continue;
            if (d == avoid && Time.time < avoidUntil) continue;
            if (claims.TryGetValue(d, out var owner) && owner != null && owner != this) continue;
            if (ignoreUntil.TryGetValue(d, out float until) && Time.time < until) continue;
            float dist = (Center(d) - rb.position).sqrMagnitude;
            if (dist < best) { best = dist; target = d; }
        }
        if (target == null) return;
        claims[target] = this;
        lastPos = rb.position;
        stuckTimer = 0f;
        Repath();
    }

    void Repath()
    {
        repathAt = Time.time + 1f;
        corner = 1;
        path.ClearCorners();
        Vector3 feet = rb.position + Vector3.down * body.bounds.extents.y;
        if (!NavMesh.SamplePosition(feet, out var from, 4f, NavMesh.AllAreas) ||
            !NavMesh.SamplePosition(Center(target), out var to, 10f, NavMesh.AllAreas) ||
            !NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, path))
        {
            ignoreUntil[target] = Time.time + 10f;
            Release();
        }
    }

    // Renderer bounds don't work on inactive objects, so average the mesh positions
    static Vector3 Center(GameObject g)
    {
        var meshes = g.GetComponentsInChildren<MeshFilter>(true);
        if (meshes.Length == 0) return g.transform.position;
        Vector3 sum = Vector3.zero;
        foreach (var m in meshes)
            sum += m.sharedMesh != null ? m.transform.TransformPoint(m.sharedMesh.bounds.center) : m.transform.position;
        return sum / meshes.Length;
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    void Move(Vector3 flatVelocity)
    {
        flatVelocity.y = rb.linearVelocity.y;
        rb.linearVelocity = flatVelocity;
    }

    void Face(Vector3 dir)
    {
        if (dir.sqrMagnitude < 0.001f) return;
        Quaternion look = Quaternion.LookRotation(dir) * baseRotation;
        rb.MoveRotation(Quaternion.Slerp(rb.rotation, look, 8f * Time.fixedDeltaTime));
    }

    void Release()
    {
        if (target != null) claims.Remove(target);
        target = null;
        if (fixing) { Tint(false); if (jingle != null) jingle.Stop(); }
        fixing = false;
        path.ClearCorners();
    }

    void Tint(bool on)
    {
        if (rend == null) return;
        if (!on) { rend.SetPropertyBlock(null); return; }
        var block = new MaterialPropertyBlock();
        block.SetColor("_BaseColor", fixingTint);
        block.SetColor("_Color", fixingTint);
        rend.SetPropertyBlock(block);
    }

    // Runs away from you, picking the reachable spot that gets him furthest from you
    void Flee()
    {
        if (target != null) Release();
        if (player == null) { Move(Vector3.zero); return; }

        if (Time.time >= escapeUntil || Flat(escapePoint - rb.position).magnitude < 1.5f)
        {
            escapeUntil = Time.time + 1.2f;
            Vector3 away = Flat(rb.position - player.position).normalized;
            float best = float.MinValue;
            for (int angle = -135; angle <= 135; angle += 45)
            {
                Vector3 want = rb.position + Quaternion.Euler(0f, angle, 0f) * away * 10f;
                want.y = rb.position.y - body.bounds.extents.y;
                if (!NavMesh.SamplePosition(want, out var hit, 3f, NavMesh.AllAreas)) continue;
                float score = Flat(hit.position - player.position).magnitude - Mathf.Abs(angle) * 0.02f;
                if (score > best) { best = score; escapePoint = hit.position; }
            }
            if (best == float.MinValue) escapePoint = rb.position + away * 5f;
        }

        Vector3 dir = escape.Direction(rb.position, escapePoint);
        Move(dir * fleeSpeed);
        Face(dir);
    }

    // Nothing to repair: hang around and leave mistletoe traps (the speed cheer is in SpeedBoost)
    void Idle()
    {
        Move(Vector3.zero);
        if (Time.time >= escapeUntil)
        {
            escapeUntil = Time.time + Random.Range(2f, 4f);
            Vector2 r = Random.insideUnitCircle * 8f;
            Vector3 want = rb.position + new Vector3(r.x, -body.bounds.extents.y, r.y);
            if (NavMesh.SamplePosition(want, out var hit, 3f, NavMesh.AllAreas)) escapePoint = hit.position;
        }
        if (Flat(escapePoint - rb.position).magnitude > 1.5f)
        {
            Vector3 dir = escape.Direction(rb.position, escapePoint);
            Move(dir * moveSpeed * 0.5f);
            Face(dir);
        }

        if (Time.time < nextMistletoe) return;
        nextMistletoe = Time.time + mistletoeInterval;
        if (Physics.Raycast(body.bounds.center, Vector3.down, out var ground, 5f, ~0, QueryTriggerInteraction.Ignore))
            Mistletoe.Spawn(ground.point);
    }

    void ThrowGift()
    {
        nextGift = Time.time + giftCooldown;
        Vector3 from = body.bounds.center + Vector3.up * (body.bounds.extents.y + 0.3f);
        const float flight = 0.8f;
        Vector3 velocity = (player.position - from - 0.5f * Physics.gravity * flight * flight) / flight;
        LoverGift.Spawn(from, velocity, body);
    }

    // Called by BatSwing (SendMessageUpwards)
    public void OnBatHit()
    {
        if (dead) return;
        hits++;
        if (fixing || hits >= hitsToKill)
        {
            dead = true;
            if (bat != null && pocket > 0) bat.AddPoints(Mathf.RoundToInt(pocket * bountyBonus));
            Destroy(gameObject);
            return;
        }

        // Panic: drop this one, sprint off, and pick a different decoration afterwards
        if (target != null) { avoid = target; avoidUntil = Time.time + 12f; Release(); }
        stunnedUntil = Time.time + hitStun;
        panicUntil = stunnedUntil + panicTime;
        escapeUntil = 0f;
        if (player != null) Move(Flat(rb.position - player.position).normalized * knockbackSpeed);
    }

    void OnDestroy()
    {
        if (target != null) claims.Remove(target);
        if (ring != null) { Destroy(ring.material); Destroy(ring.gameObject); }
    }
}
