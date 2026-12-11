using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

/// <summary>
/// Put this on the Bat object. Left mouse button swings the bat.
/// The swing is a small code-driven animation (wind up, sweep across, recover) pivoting at the handle.
/// The hit check happens mid-swing, when the bat passes in front of you.
/// It only works while the bat is equipped, because disabling the Bat GameObject also disables this script.
/// Hit objects with a Rigidbody get knocked away, and anything with an OnBatHit() method
/// (on the object or its parents) gets that method called.
/// </summary>
public class BatSwing : MonoBehaviour
{
    [Header("Aim")]
    [Tooltip("Where the swing is aimed from. Falls back to Camera.main.")]
    [SerializeField] private Transform aimOrigin;

    [Header("Swing")]
    [Tooltip("How far in front of the camera the bat reaches.")]
    [SerializeField] private float range = 2.5f;
    [Tooltip("Thickness of the swing area.")]
    [SerializeField] private float radius = 0.6f;
    [Tooltip("Extra seconds after a swing ends before you can swing again.")]
    [SerializeField] private float cooldown = 0.1f;
    [SerializeField] private LayerMask hitMask = ~0;

    [Header("Animation")]
    [Tooltip("Handle end of the bat, in the bat's own local units. The bat swings around this point.")]
    [SerializeField] private Vector3 pivotLocal = new Vector3(0f, -4.5f, 0f);
    [SerializeField] private float windupTime = 0.12f;
    [SerializeField] private float swingTime = 0.12f;
    [SerializeField] private float recoverTime = 0.2f;
    [Tooltip("How far the bat is pulled back (degrees) before the swing.")]
    [SerializeField] private float windupYaw = 35f;
    [Tooltip("Where the sweep ends (degrees). Negative = across to the left.")]
    [SerializeField] private float followThroughYaw = -150f;
    [Tooltip("How far the bat leans out to the side while swinging (degrees).")]
    [SerializeField] private float tilt = -80f;

    [Header("Charge (hold the mouse, release to swing)")]
    [Tooltip("How long you must hold the mouse before charging actually starts. Releasing sooner is a normal swing and the charge bar never shows.")]
    [SerializeField] private float chargeStartDelay = 0.2f;
    [Tooltip("Seconds of charging (after the start delay) to reach full charge.")]
    [SerializeField] private float chargeTime = 1f;
    [Tooltip("Minimum charge (0-1) for a swing to launch enemies. Below this it's a normal swing.")]
    [Range(0f, 1f)]
    [SerializeField] private float minChargeToLaunch = 0.25f;
    [Tooltip("How much further the bat is pulled back at full charge (degrees).")]
    [SerializeField] private float chargeExtraYaw = 25f;
    [Tooltip("Extra reach at full charge.")]
    [SerializeField] private float chargeRangeBonus = 0.75f;
    [Tooltip("How fast enemies are launched away, at the minimum charge (x) and at full charge (y).")]
    [SerializeField] private Vector2 launchSpeed = new Vector2(10f, 26f);
    [Tooltip("How much upward lift the launch has, at minimum (x) and full (y) charge.")]
    [SerializeField] private Vector2 launchLift = new Vector2(2f, 5f);
    [Tooltip("Seconds a launched enemy can't attack, at minimum (x) and full (y) charge. Added on top of its flight time.")]
    [SerializeField] private Vector2 launchStun = new Vector2(1f, 2.5f);
    [Tooltip("Multiplier on Hit Force for other physics objects at full charge.")]
    [SerializeField] private float chargedForceMultiplier = 2.5f;
    [Tooltip("Seconds you can stay at full charge before the bat swings by itself.")]
    [SerializeField] private float autoReleaseDelay = 1f;

    [Header("Charge bar (optional)")]
    [Tooltip("The Image that fills up as you charge. Set its Image Type to Filled.")]
    [SerializeField] private UnityEngine.UI.Image chargeFill;
    [Tooltip("Root object of the charge bar. It is only shown while you are charging.")]
    [SerializeField] private GameObject chargeBar;
    [Tooltip("Seconds the bar takes to fade in when you start charging.")]
    [SerializeField] private float chargeFadeInTime = 0.12f;
    [Tooltip("Seconds the bar takes to fade out after you swing.")]
    [SerializeField] private float chargeFadeOutTime = 0.4f;
    [SerializeField] private Color chargeColor = new Color(1f, 0.85f, 0.2f);
    [Tooltip("Color at full charge. It flashes (faster and faster) until the auto release.")]
    [SerializeField] private Color fullChargeColor = new Color(1f, 0.3f, 0.1f);

    [Header("Hit effect")]
    [Tooltip("Impulse applied to hit Rigidbodies.")]
    [SerializeField] private float hitForce = 12f;
    [SerializeField] private bool logHits = true;

    [Header("Audio")]
    [Tooltip("Played once per swing when the bat hits something. One is picked at random.")]
    [SerializeField] private AudioClip[] hitSounds;
    [Range(0f, 1f)]
    [SerializeField] private float hitVolume = 1f;
    [Tooltip("Random pitch range so repeated hits don't sound identical.")]
    [SerializeField] private Vector2 pitchRange = new Vector2(0.9f, 1.1f);

    [Header("Score")]
    [Tooltip("Shows 'Points: {amount}'. Falls back to a GameObject named 'Points'.")]
    [SerializeField] private TMP_Text pointsText;
    [Tooltip("Shows the current multiplier (x2, x3...). Hidden at x1. Falls back to a GameObject named 'Multiplier'.")]
    [SerializeField] private TMP_Text multiplierText;
    [Tooltip("Base points for hitting a JuleDekoration.")]
    [SerializeField] private int decorationPoints = 100;
    [Tooltip("Base points for killing an enemy.")]
    [SerializeField] private int enemyPoints = 500;
    [Tooltip("Seconds you have to get the next kill before the combo is lost.")]
    [SerializeField] private float comboWindow = 2.5f;
    [Tooltip("How many kills in a combo it takes to gain +1 multiplier.")]
    [SerializeField] private int killsPerMultiplier = 3;
    [SerializeField] private int maxMultiplier = 10;
    [Tooltip("Each reward varies by up to this fraction, so scores aren't round numbers.")]
    [Range(0f, 0.5f)]
    [SerializeField] private float pointsRandomness = 0.15f;
    [Tooltip("Seconds the score takes to count up to its new value.")]
    [SerializeField] private float countUpTime = 0.6f;

    [Header("Events")]
    public UnityEvent onSwing;
    public UnityEvent<Collider> onHit;

    private Vector3 restLocalPos;
    private Quaternion restLocalRot;
    private bool swinging;
    private float nextSwingTime;
    private AudioSource audioSource;

    private int score;
    private float shownScore;      // what the label currently says while counting up
    private float countSpeed;      // points per second
    private float scorePop;
    private Vector3 pointsBaseScale = Vector3.one;
    private int combo;
    private float comboExpireTime;
    private float popAmount;

    private bool holding;   // mouse is down
    private bool charging;  // held past the start delay, so the charge is really building
    private float heldTime;
    private float chargeAmount;
    private Quaternion currentPose = Quaternion.identity;
    private float fullHeldTime;
    private CanvasGroup chargeGroup;
    private float shownCharge;

    public int Score => score;
    public int Multiplier => CurrentMultiplier;
    private int CurrentMultiplier => Mathf.Clamp(1 + combo / Mathf.Max(1, killsPerMultiplier), 1, Mathf.Max(1, maxMultiplier));

    private void Awake()
    {
        restLocalPos = transform.localPosition;
        restLocalRot = transform.localRotation;

        if (aimOrigin == null && Camera.main != null)
            aimOrigin = Camera.main.transform;

        // Use an AudioSource on the bat, or add one automatically.
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null)
            audioSource = gameObject.AddComponent<AudioSource>();

        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f; // 2D, the bat is held by the player

        if (pointsText == null)
        {
            GameObject p = GameObject.Find("Points");
            if (p != null) pointsText = p.GetComponent<TMP_Text>();
        }
        if (multiplierText == null)
        {
            GameObject m = GameObject.Find("Multiplier");
            if (m != null) multiplierText = m.GetComponent<TMP_Text>();
        }
        if (pointsText != null) pointsBaseScale = pointsText.rectTransform.localScale;
        UpdateScoreUI();

        // The charge bar fades with a CanvasGroup (added automatically if missing)
        if (chargeBar != null)
        {
            if (!chargeBar.activeSelf) chargeBar.SetActive(true);
            chargeGroup = chargeBar.GetComponent<CanvasGroup>();
            if (chargeGroup == null) chargeGroup = chargeBar.AddComponent<CanvasGroup>();
            chargeGroup.interactable = false;
            chargeGroup.blocksRaycasts = false;
        }
        UpdateChargeUI(true);
    }

    private void OnEnable()
    {
        // The bat may have been unequipped for a while, so drop an expired combo
        if (combo > 0 && Time.time >= comboExpireTime) combo = 0;
        UpdateScoreUI();
    }

    private void OnDisable()
    {
        // Unequipped mid-swing: snap back to the resting pose
        swinging = false;
        holding = false;
        charging = false;
        chargeAmount = 0f;
        fullHeldTime = 0f;
        shownCharge = 0f;
        UpdateChargeUI(true);
        ApplyPose(Quaternion.identity);

        // Don't leave the score half counted while unequipped
        shownScore = score;
        scorePop = 0f;
        if (pointsText != null) pointsText.rectTransform.localScale = pointsBaseScale;
        UpdatePointsText();
    }

    private void Update()
    {
        AnimateScore();

        // Combo runs out if you wait too long between kills
        if (combo > 0 && Time.time >= comboExpireTime)
        {
            combo = 0;
            UpdateScoreUI();
        }

        // Little pop on the multiplier label when it goes up
        if (popAmount > 0f && multiplierText != null)
        {
            popAmount = Mathf.MoveTowards(popAmount, 0f, Time.deltaTime * 2.5f);
            multiplierText.rectTransform.localScale = Vector3.one * (1f + popAmount);
        }

        // Ignore the click that just re-captured the cursor
        if (Cursor.lockState != CursorLockMode.Locked)
        {
            if (holding) CancelCharge();
            return;
        }
        // Stunned: drop any charge and don't allow a new swing
        var mover = GetComponentInParent<FirstPersonController>();
        if (mover != null && mover.IsStunned)
        {
            if (holding && !swinging) CancelCharge();
            return;
        }
        if (swinging || Time.time < nextSwingTime) return;

        var mouse = Mouse.current;
        if (mouse == null) return;

        // Hold to charge, release to swing
        if (!holding && mouse.leftButton.wasPressedThisFrame)
        {
            holding = true;
            charging = false;
            heldTime = 0f;
            chargeAmount = 0f;
            fullHeldTime = 0f;
        }

        if (holding)
        {
            heldTime += Time.deltaTime;

            // The charge (and the bar) only starts once you've held past the start delay,
            // so a plain click is just a normal swing
            charging = heldTime >= chargeStartDelay;
            float chargingFor = Mathf.Max(0f, heldTime - chargeStartDelay);
            chargeAmount = Mathf.Clamp01(chargingFor / Mathf.Max(0.01f, chargeTime));

            // Holding at full charge too long swings the bat by itself
            if (chargeAmount >= 1f) fullHeldTime += Time.deltaTime;
            else fullHeldTime = 0f;

            UpdateChargePose();

            if (!mouse.leftButton.isPressed || fullHeldTime >= autoReleaseDelay)
            {
                holding = false;
                charging = false;
                StartCoroutine(SwingRoutine(chargeAmount));
            }
        }
    }

    // Pulls the bat back further the longer you hold the mouse
    private void UpdateChargePose()
    {
        float w = Mathf.Clamp01(heldTime / Mathf.Max(0.01f, windupTime));
        w = 1f - (1f - w) * (1f - w);

        Quaternion target = Quaternion.Euler(0f, windupYaw + chargeExtraYaw * chargeAmount, tilt);
        Quaternion pose = Quaternion.Slerp(Quaternion.identity, target, w);

        // Bat trembles when fully charged
        if (chargeAmount >= 1f)
            pose *= Quaternion.Euler(Random.Range(-1.5f, 1.5f), Random.Range(-1.5f, 1.5f), Random.Range(-1.5f, 1.5f));

        ApplyPose(pose);
    }

    private void CancelCharge()
    {
        holding = false;
        charging = false;
        chargeAmount = 0f;
        fullHeldTime = 0f;
        ApplyPose(Quaternion.identity);
        UpdateChargeUI();
    }

    // Runs every frame, also while swinging, so the fade out always finishes
    private void LateUpdate()
    {
        UpdateChargeUI();
    }

    // Fades the charge bar in while charging and out afterwards, and fills it to the charge
    private void UpdateChargeUI(bool instant = false)
    {
        // Keep showing the last charge while the bar fades out
        if (charging) shownCharge = chargeAmount;

        if (chargeGroup != null)
        {
            float target = charging ? 1f : 0f;
            float duration = charging ? chargeFadeInTime : chargeFadeOutTime;
            if (instant || duration <= 0f)
                chargeGroup.alpha = target;
            else
                chargeGroup.alpha = Mathf.MoveTowards(chargeGroup.alpha, target, Time.unscaledDeltaTime / duration);
        }

        if (chargeFill == null) return;

        chargeFill.fillAmount = shownCharge;

        if (charging && chargeAmount >= 1f)
        {
            // Flash faster and faster as the auto release gets closer
            float urgency = Mathf.Clamp01(fullHeldTime / Mathf.Max(0.01f, autoReleaseDelay));
            float flash = Mathf.PingPong(Time.time * Mathf.Lerp(6f, 20f, urgency), 1f);
            chargeFill.color = Color.Lerp(fullChargeColor, Color.white, flash);
        }
        else
        {
            chargeFill.color = Color.Lerp(chargeColor, fullChargeColor, shownCharge);
        }
    }

    private IEnumerator SwingRoutine(float charge)
    {
        swinging = true;
        onSwing?.Invoke();

        float yawBack = windupYaw + chargeExtraYaw * charge;
        Quaternion windup = Quaternion.Euler(0f, yawBack, tilt);

        // 1. Finish the wind up from wherever the charge left the bat (instant if already fully pulled back)
        Quaternion from = currentPose;
        float fullAngle = Mathf.Max(0.01f, Quaternion.Angle(Quaternion.identity, windup));
        float remaining = Mathf.Clamp01(Quaternion.Angle(from, windup) / fullAngle);
        float windupDur = windupTime * remaining;
        if (windupDur > 0.001f)
        {
            for (float t = 0f; t < 1f; t += Time.deltaTime / windupDur)
            {
                float e = 1f - (1f - t) * (1f - t);
                ApplyPose(Quaternion.Slerp(from, windup, e));
                yield return null;
            }
        }
        ApplyPose(windup);

        // 2. Swing: sweep across in front of the player (accelerates), hit check at the halfway point
        bool hitDone = false;
        for (float t = 0f; t < 1f; t += Time.deltaTime / swingTime)
        {
            float e = t * t;
            float yaw = Mathf.Lerp(yawBack, followThroughYaw, e);
            ApplyPose(Quaternion.Euler(0f, yaw, tilt));

            if (!hitDone && t >= 0.5f)
            {
                hitDone = true;
                DoHitCheck(charge);
            }
            yield return null;
        }
        Quaternion end = Quaternion.Euler(0f, followThroughYaw, tilt);
        ApplyPose(end);
        if (!hitDone) DoHitCheck(charge);

        // 3. Recover back to the resting pose
        for (float t = 0f; t < 1f; t += Time.deltaTime / recoverTime)
        {
            ApplyPose(Quaternion.Slerp(end, Quaternion.identity, Mathf.SmoothStep(0f, 1f, t)));
            yield return null;
        }
        ApplyPose(Quaternion.identity);

        chargeAmount = 0f;
        swinging = false;
        nextSwingTime = Time.time + cooldown;
    }

    // Rotates the bat by q (in the parent's space) around the handle, relative to its resting pose
    private void ApplyPose(Quaternion q)
    {
        currentPose = q;
        Vector3 pivot = restLocalPos + restLocalRot * Vector3.Scale(pivotLocal, transform.localScale);
        transform.localRotation = q * restLocalRot;
        transform.localPosition = pivot + q * (restLocalPos - pivot);
    }

    private void DoHitCheck(float charge)
    {
        if (aimOrigin == null) return;

        Vector3 start = aimOrigin.position;
        Vector3 dir = aimOrigin.forward;
        float reach = range + chargeRangeBonus * charge;
        Vector3 end = start + dir * reach;

        Collider[] hits = Physics.OverlapCapsule(start, end, radius, hitMask, QueryTriggerInteraction.Ignore);
        Transform myRoot = transform.root;
        bool hitSomething = false;
        var hitDecorations = new HashSet<GameObject>();
        var enemiesHit = new HashSet<GameObject>();
        var launchedEnemies = new HashSet<ChargingEnemy>();
        bool launch = charge >= minChargeToLaunch;

        foreach (var col in hits)
        {
            if (col.transform.root == myRoot) continue; // don't hit ourselves

            hitSomething = true;

            // Enemies get launched below instead of the plain impulse
            ChargingEnemy hitEnemy = col.GetComponentInParent<ChargingEnemy>();

            if (hitEnemy == null && col.attachedRigidbody != null)
                col.attachedRigidbody.AddForceAtPosition(dir * hitForce * Mathf.Lerp(1f, chargedForceMultiplier, charge), col.ClosestPoint(start), ForceMode.Impulse);

            col.SendMessageUpwards("OnBatHit", SendMessageOptions.DontRequireReceiver);

            // Charged hit: launch the enemy back and keep it from attacking for a moment.
            // (A wall-stunned enemy is killed by OnBatHit above, and Knockback ignores it.)
            if (launch && hitEnemy != null && launchedEnemies.Add(hitEnemy))
            {
                float k = Mathf.InverseLerp(minChargeToLaunch, 1f, charge);
                Vector3 away = hitEnemy.transform.position - start;
                away.y = 0f;
                if (away.sqrMagnitude < 0.01f)
                {
                    away = dir;
                    away.y = 0f;
                }
                away.Normalize();

                Vector3 launchVelocity = away * Mathf.Lerp(launchSpeed.x, launchSpeed.y, k) + Vector3.up * Mathf.Lerp(launchLift.x, launchLift.y, k);
                hitEnemy.Knockback(launchVelocity, Mathf.Lerp(launchStun.x, launchStun.y, k));
            }
            onHit?.Invoke(col);

            if (logHits) Debug.Log($"Bat hit {col.name}", col);

            if (col.CompareTag("JuleDekoration"))
            {
                // If the hit part belongs to a prefab, the whole prefab is deactivated, not just that part.
                // (hitDecorations also makes sure one decoration only scores once per swing.)
                GameObject target = GetDecorationRoot(col.gameObject);
                if (hitDecorations.Add(target))
                {
                    target.SetActive(false); // kept in the scene so it can be put back later
                    ChristmasLover.Broken.Add(target);
                    AddKill(decorationPoints);
                }
            }
            else
            {
                ChargingEnemy enemy = col.GetComponentInParent<ChargingEnemy>();
                if (enemy != null) enemiesHit.Add(enemy.gameObject);

                EnemyMolotovThrower thrower = col.GetComponentInParent<EnemyMolotovThrower>();
                if (thrower != null) enemiesHit.Add(thrower.gameObject);

                ChristmasLover lover = col.GetComponentInParent<ChristmasLover>();
                if (lover != null) enemiesHit.Add(lover.gameObject);
            }
        }

        // Enemies only die when stunned, and Destroy happens at the end of the frame,
        // so check next frame which of the hit enemies are actually gone.
        if (enemiesHit.Count > 0)
            StartCoroutine(CountEnemyKills(enemiesHit));

        // One sound per swing, no matter how many colliders were hit
        if (hitSomething)
            PlayHitSound();
    }

    // The object to deactivate for a hit decoration: the whole prefab it is part of, or just itself
    private static GameObject GetDecorationRoot(GameObject hit)
    {
        // Recorded ahead of time by the editor script (this is what makes it work in builds)
        var link = hit.GetComponent<DecorationPrefabLink>();
        if (link != null && link.target != null) return link.target;

#if UNITY_EDITOR
        // In the editor, ask Unity directly
        if (UnityEditor.PrefabUtility.IsPartOfPrefabInstance(hit))
        {
            GameObject root = UnityEditor.PrefabUtility.GetOutermostPrefabInstanceRoot(hit);
            if (root != null) return root;
        }
#endif
        return hit;
    }

    private IEnumerator CountEnemyKills(HashSet<GameObject> enemies)
    {
        yield return null;
        foreach (var e in enemies)
        {
            if (e == null) AddKill(enemyPoints); // destroyed = killed
        }
    }

    // Awards points using the current multiplier, then grows the combo
    private void AddKill(int basePoints)
    {
        int before = CurrentMultiplier;
        float variation = Random.Range(1f - pointsRandomness, 1f + pointsRandomness);
        score += Mathf.RoundToInt(basePoints * before * variation);
        countSpeed = Mathf.Abs(score - shownScore) / Mathf.Max(0.01f, countUpTime);
        scorePop = 0.3f;
        combo++;
        comboExpireTime = Time.time + comboWindow;
        if (CurrentMultiplier > before) popAmount = 0.4f;
        UpdateScoreUI();
    }

    // Takes points away (never below zero). Also works while the bat is unequipped.
    public int LosePoints(int amount)
    {
        int taken = Mathf.Min(score, amount);
        score -= taken;
        if (isActiveAndEnabled)
        {
            countSpeed = Mathf.Abs(score - shownScore) / Mathf.Max(0.01f, countUpTime);
            scorePop = 0.3f;
        }
        else
        {
            shownScore = score;
            UpdatePointsText();
        }
        return taken;
    }

    public void AddPoints(int amount)
    {
        score += amount;
        if (isActiveAndEnabled)
        {
            countSpeed = Mathf.Abs(score - shownScore) / Mathf.Max(0.01f, countUpTime);
            scorePop = 0.3f;
        }
        else
        {
            shownScore = score;
            UpdatePointsText();
        }
    }

    public void BreakCombo()
    {
        combo = 0;
        UpdateScoreUI();
    }

    // Counts the label up towards the real score, with a little pop that settles back
    private void AnimateScore()
    {
        if (shownScore != score)
        {
            shownScore = Mathf.MoveTowards(shownScore, score, countSpeed * Time.deltaTime);
            UpdatePointsText();
        }

        if (scorePop > 0f && pointsText != null)
        {
            scorePop = Mathf.MoveTowards(scorePop, 0f, Time.deltaTime * 1.5f);
            pointsText.rectTransform.localScale = pointsBaseScale * (1f + scorePop);
        }
    }

    // Always uses a comma (3,481), whatever the computer's language is
    private void UpdatePointsText()
    {
        if (pointsText != null)
            pointsText.text = "Points: " + Mathf.FloorToInt(shownScore).ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
    }

    private void UpdateScoreUI()
    {
        UpdatePointsText();

        if (multiplierText != null)
        {
            int m = CurrentMultiplier;
            multiplierText.gameObject.SetActive(m > 1);
            multiplierText.text = "x" + m;
        }
    }

    private void PlayHitSound()
    {
        if (hitSounds == null || hitSounds.Length == 0 || audioSource == null) return;

        AudioClip clip = hitSounds[Random.Range(0, hitSounds.Length)];
        if (clip == null) return;

        audioSource.pitch = Random.Range(pitchRange.x, pitchRange.y);
        audioSource.PlayOneShot(clip, hitVolume);
    }

    private void OnDrawGizmosSelected()
    {
        Transform t = aimOrigin != null ? aimOrigin : (Camera.main != null ? Camera.main.transform : null);
        if (t == null) return;
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(t.position, radius);
        Gizmos.DrawWireSphere(t.position + t.forward * range, radius);
        Gizmos.DrawLine(t.position, t.position + t.forward * range);
    }
}