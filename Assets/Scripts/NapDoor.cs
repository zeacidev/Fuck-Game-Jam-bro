using System;
using System.Collections;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Goes on a building's door mesh (the 'Cube.010' under 'fuckass building1').
/// Walk up to it and hold E to confirm: the day ends, a HIGHSCORE screen shows your best score,
/// then the level reloads so you start a fresh day.
/// The door glows, has a pulsing light and a floating 'TAKE A NAP' label so you can spot it.
/// </summary>
[DisallowMultipleComponent]
public class NapDoor : MonoBehaviour
{
    public const string BestScoreKey = "NapDoor.BestScore";
    public static int BestScore => PlayerPrefs.GetInt(BestScoreKey, 0);

    // Set right before the reload so the next day can fade in from black
    private static bool wakeUpPending;
    // True once a day-ending screen (nap or death) has started, so only one ever plays
    private static bool endingDay;
    private TextMeshProUGUI headerText;

    [Header("Interaction")]
    [SerializeField] private float interactRange = 3.5f;
    [Tooltip("How far off-centre you can look and still get the prompt.")]
    [Range(10f, 90f)]
    [SerializeField] private float maxLookAngle = 55f;
    [Tooltip("Seconds you have to hold E to confirm.")]
    [SerializeField] private float holdTime = 1.2f;
    [SerializeField] private Key interactKey = Key.E;

    [Header("Highlight")]
    [SerializeField] private Color glowColor = new Color(1f, 0.78f, 0.3f);
    [SerializeField] private float pulseSpeed = 2.2f;
    [SerializeField] private float emissionIntensity = 2.5f;
    [SerializeField] private float lightIntensity = 3f;
    [SerializeField] private float lightRange = 8f;
    [Tooltip("Height of the floating label above the top of the door.")]
    [SerializeField] private float labelHeight = 1.4f;
    [Tooltip("Fixed size of the floating label (it no longer grows with distance).")]
    [SerializeField] private float labelScale = 0.6f;
    [Tooltip("The label is only visible within this distance of the camera.")]
    [SerializeField] private float labelVisibleRange = 14f;
    [Tooltip("The label fades in over this many units before reaching the visible range.")]
    [SerializeField] private float labelFadeRange = 4f;
    [Tooltip("World direction the door faces. Leave at zero to work it out automatically.")]
    [SerializeField] private Vector3 frontOverride = Vector3.zero;
    [Tooltip("Created automatically if empty. Use the context menu 'Build Highlight Objects' to create them in the editor.")]
    [SerializeField] private Light glowLight;
    [SerializeField] private TextMeshPro label;

    [Header("HUD")]
    [Tooltip("The 'Highscore: N' label under Points. Falls back to a GameObject named 'Points (1)'.")]
    [SerializeField] private TMP_Text highscoreText;

    [Header("End of day screen")]
    [SerializeField] private float fadeInTime = 0.6f;
    [Tooltip("Total seconds the highscore screen stays up (including the count-up).")]
    [SerializeField] private float screenTime = 4f;
    [SerializeField] private float fadeOutTime = 0.8f;

    private Renderer rend;
    private Material mat;
    private bool hasEmission;
    private Color baseEmission;
    private Vector3 front;
    private bool frontReady;

    private BatSwing bat;
    private FirstPersonController player;
    private PlayerHealth health;

    private float hold;
    private bool busy;
    private bool frozen;
    private float savedTimeScale = 1f;
    private bool holdingShown;

    // UI (built lazily the first time it is needed)
    private GameObject uiRoot;
    private CanvasGroup promptGroup;
    private RectTransform barFill;
    private TextMeshProUGUI promptSub;
    private Image overlay;
    private CanvasGroup content;
    private TextMeshProUGUI bestNumber;
    private TextMeshProUGUI todayText;
    private TextMeshProUGUI newBestText;
    private TextMeshProUGUI footerText;

    private void Awake()
    {
        rend = GetComponent<Renderer>();
        if (rend == null)
        {
            Debug.LogError("NapDoor needs a Renderer on the same object (put it on Cube.010).", this);
            enabled = false;
            return;
        }

        // Own material instance: all the Cube.010 doors share one material
        mat = rend.material;
        if (mat.HasProperty("_EmissionColor"))
        {
            hasEmission = true;
            baseEmission = mat.GetColor("_EmissionColor");
            mat.EnableKeyword("_EMISSION");
        }

        if (label == null || glowLight == null) BuildHighlightObjects();
    }

    private void Start()
    {
        bat = FindFirstObjectByType<BatSwing>(FindObjectsInactive.Include);
        player = FindFirstObjectByType<FirstPersonController>();
        health = FindFirstObjectByType<PlayerHealth>();
        endingDay = false;
        if (health != null) health.OnDeath += HandleDeath;
        ShowHighscoreOnHud();

        if (wakeUpPending)
        {
            wakeUpPending = false;
            StartCoroutine(WakeUp());
        }
    }

    // Puts the saved best score on the HUD label under Points (hidden while the highscore is 0)
    private void ShowHighscoreOnHud()
    {
        if (highscoreText == null)
        {
            foreach (TMP_Text txt in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (txt.name == "Points (1)") { highscoreText = txt; break; }
            }
        }
        if (highscoreText == null) return;

        int best = BestScore;
        // No highscore yet: hide the label. Otherwise show it.
        highscoreText.gameObject.SetActive(best > 0);
        if (best > 0) highscoreText.text = "Highscore: " + Fmt(best);
    }

    private void OnDestroy()
    {
        if (frozen) Time.timeScale = savedTimeScale;
        if (health != null) health.OnDeath -= HandleDeath;
        if (mat != null) Destroy(mat);
        if (uiRoot != null) Destroy(uiRoot);
    }

    // Dying plays the same end of day screen as napping, but you lose half your points
    private void HandleDeath()
    {
        if (endingDay) return;
        busy = true;
        StartCoroutine(EndDay(true));
    }

    // ------------------------------------------------------------------ interaction

    private void Update()
    {
        UpdateGlow();
        if (busy) return;

        bool dead = health != null && health.IsDead;
        bool inRange = !dead && PlayerInRange();

        if (inRange)
        {
            EnsureUI();

            bool pressing = Keyboard.current != null && Keyboard.current[interactKey].isPressed;
            float dt = Time.unscaledDeltaTime;
            hold = pressing ? hold + dt : Mathf.Max(0f, hold - dt * 3f);

            SetPromptHolding(hold > 0.01f);
            barFill.anchorMax = new Vector2(Mathf.Clamp01(hold / holdTime), 1f);

            if (hold >= holdTime)
            {
                hold = 0f;
                if (!endingDay) StartCoroutine(EndDay(false));
            }
        }
        else
        {
            hold = 0f;
        }

        if (promptGroup != null)
        {
            promptGroup.alpha = Mathf.MoveTowards(promptGroup.alpha, inRange ? 1f : 0f, Time.unscaledDeltaTime * 8f);
            if (!inRange)
            {
                barFill.anchorMax = new Vector2(0f, 1f);
                SetPromptHolding(false);
            }
        }
    }

    private bool PlayerInRange()
    {
        Camera cam = Camera.main;
        if (cam == null) return false;

        Bounds b = rend.bounds;
        Vector3 camPos = cam.transform.position;
        Vector3 closest = b.ClosestPoint(camPos);
        if ((closest - camPos).magnitude > interactRange) return false;

        Vector3 fwd = cam.transform.forward;
        float angle = Vector3.Angle(fwd, b.center - camPos);
        float angleClosest = Vector3.Angle(fwd, closest - camPos);
        return Mathf.Min(angle, angleClosest) <= maxLookAngle;
    }

    private void SetPromptHolding(bool holding)
    {
        if (promptSub == null || holding == holdingShown) return;
        holdingShown = holding;
        promptSub.text = holding ? "Keep holding..." : "Hold to end the day";
    }

    // ------------------------------------------------------------------ highlight

    private Vector3 GetFront()
    {
        if (frontReady) return front;
        frontReady = true;

        if (frontOverride.sqrMagnitude > 0.001f)
        {
            front = new Vector3(frontOverride.x, 0f, frontOverride.z).normalized;
            return front;
        }

        // Face away from the biggest other mesh in the building (the building body)
        Renderer body = null;
        float biggest = 0f;
        if (transform.parent != null)
        {
            foreach (Renderer r in transform.parent.GetComponentsInChildren<Renderer>())
            {
                if (r == rend) continue;
                float size = r.bounds.size.sqrMagnitude;
                if (size > biggest) { biggest = size; body = r; }
            }
        }

        Vector3 d = body != null ? rend.bounds.center - body.bounds.center : -transform.forward;
        d.y = 0f;

        // The door is a flat quad: its normal is along its thinnest axis
        Vector3 s = rend.bounds.size;
        if (s.z <= s.x) d = new Vector3(0f, 0f, d.z >= 0f ? 1f : -1f);
        else d = new Vector3(d.x >= 0f ? 1f : -1f, 0f, 0f);

        front = d;
        return front;
    }

    [ContextMenu("Build Highlight Objects")]
    public void BuildHighlightObjects()
    {
        if (rend == null) rend = GetComponent<Renderer>();
        if (rend == null) return;

        // Parent is the building root (this mesh is scaled 8x80x80, so don't parent to it)
        Transform parent = transform.parent;

        if (glowLight == null)
        {
            GameObject go = new GameObject("NapDoor Glow");
            go.transform.SetParent(parent, false);
            glowLight = go.AddComponent<Light>();
            glowLight.type = LightType.Point;
            glowLight.color = glowColor;
            glowLight.range = lightRange;
            glowLight.intensity = lightIntensity;
            glowLight.shadows = LightShadows.None;
        }

        if (label == null)
        {
            GameObject go = new GameObject("NapDoor Label");
            go.transform.SetParent(parent, false);
            label = go.AddComponent<TextMeshPro>();
            label.text = "<size=50%>Zzz...</size>\nTAKE A NAP";
            label.alignment = TextAlignmentOptions.Center;
            label.fontStyle = FontStyles.Bold;
            label.fontSize = 6f;
            label.color = glowColor;
            label.rectTransform.sizeDelta = new Vector2(20f, 4f);
        }

        PlaceHighlight(Camera.main, 0f);
    }

    [ContextMenu("Reset Highscore")]
    private void ResetHighscore()
    {
        PlayerPrefs.DeleteKey(BestScoreKey);
        PlayerPrefs.Save();
    }

    private void PlaceHighlight(Camera cam, float time)
    {
        Bounds b = rend.bounds;
        Vector3 f = GetFront();

        if (glowLight != null)
            glowLight.transform.position = b.center + f * 1.4f + Vector3.up * 0.2f;

        if (label != null)
        {
            Vector3 pos = new Vector3(b.center.x, b.max.y + labelHeight + Mathf.Sin(time * 1.6f) * 0.12f, b.center.z) + f * 1.5f;
            label.transform.position = pos;

            if (cam != null)
            {
                Vector3 away = pos - cam.transform.position;
                if (away.sqrMagnitude > 0.0001f) label.transform.rotation = Quaternion.LookRotation(away);
                // Fixed size, so it can't poke through buildings from far away
                label.transform.localScale = Vector3.one * labelScale;
            }
            else
            {
                label.transform.rotation = Quaternion.LookRotation(-f);
            }
        }
    }

    private void UpdateGlow()
    {
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * pulseSpeed);

        if (hasEmission)
            mat.SetColor("_EmissionColor", baseEmission + glowColor * (emissionIntensity * (0.35f + 0.65f * pulse)));

        if (glowLight != null)
            glowLight.intensity = lightIntensity * (0.5f + 0.5f * pulse);

        if (label != null)
            {
            Color lc = Color.Lerp(glowColor, Color.white, pulse * 0.5f);
            lc.a = labelAlpha;
            label.color = lc;
        }

        PlaceHighlight(Camera.main, Time.unscaledTime);
        UpdateLabelVisibility(Camera.main);
    }

    private float labelAlpha;

    // Label is only shown when close, and hidden when a wall is between you and it
    private void UpdateLabelVisibility(Camera cam)
    {
        if (label == null) return;

        float target = 0f;
        if (cam != null)
        {
            Vector3 from = cam.transform.position;
            Vector3 to = label.transform.position;
            float dist = Vector3.Distance(from, to);
            target = Mathf.Clamp01((labelVisibleRange - dist) / Mathf.Max(0.01f, labelFadeRange));
            if (target > 0f && Physics.Linecast(from, to, ~0, QueryTriggerInteraction.Ignore))
                target = 0f;
        }

        labelAlpha = Mathf.MoveTowards(labelAlpha, target, Time.unscaledDeltaTime * 5f);
        label.enabled = labelAlpha > 0.01f;
    }

    // ------------------------------------------------------------------ end of day

    private IEnumerator EndDay(bool died)
    {
        busy = true;
        EnsureUI();
        promptGroup.alpha = 0f;

        endingDay = true;
        busy = true;
        if (died) yield return new WaitForSecondsRealtime(0.9f); // let the death sink in first

        headerText.text = died ? "YOU DIED" : "THE DAY IS OVER";
        headerText.color = died ? new Color(0.95f, 0.25f, 0.25f) : new Color(0.62f, 0.7f, 0.9f);
        bestNumber.color = Color.white;

        int fullScore = bat != null ? bat.Score : 0;
        int today = died ? fullScore / 2 : fullScore;
        int countTarget = died ? fullScore : today;
        int previousBest = PlayerPrefs.GetInt(BestScoreKey, 0);
        bool newBest = today > previousBest;
        int best = newBest ? today : previousBest;
        if (newBest)
        {
            PlayerPrefs.SetInt(BestScoreKey, best);
            PlayerPrefs.Save();
        }

        // Freeze the world and the player while the screen is up
        if (player != null) player.enabled = false;
        savedTimeScale = Time.timeScale;
        Time.timeScale = 0f;
        frozen = true;

        todayText.text = "HIGHSCORE:  " + Fmt(best);
        newBestText.gameObject.SetActive(newBest);
        newBestText.rectTransform.localScale = Vector3.one;
        bestNumber.text = "0";
        footerText.text = "";
        content.alpha = 0f;
        SetOverlayAlpha(0f);
        overlay.gameObject.SetActive(true);

        // Dim the world
        yield return Tween(fadeInTime, t => SetOverlayAlpha(Mathf.Lerp(0f, 0.93f, Smooth(t))));

        // Show the best score, counting up
        float countTime = Mathf.Min(1.4f, screenTime * 0.5f);
        yield return Tween(countTime, t =>
        {
            float e = Smooth(t);
            content.alpha = Mathf.Clamp01(e * 3f);
            bestNumber.text = Fmt(Mathf.RoundToInt(countTarget * e));
        });
        content.alpha = 1f;
        bestNumber.text = Fmt(countTarget);
        if (died)
        {
            footerText.text = "That's what you get for dying. Half your points are gone.";
            bestNumber.color = new Color(0.95f, 0.25f, 0.25f);
            yield return Tween(0.6f, t => { });
            yield return Tween(1.0f, t => bestNumber.text = Fmt(Mathf.RoundToInt(Mathf.Lerp(fullScore, today, Smooth(t)))));
        }
        else
        {
            footerText.text = "Sleeping...";
        }

        // Let it sink in
        float held = 0f;
        float holdOn = Mathf.Max(0.1f, screenTime - countTime);
        while (held < holdOn)
        {
            held += Time.unscaledDeltaTime;
            if (newBest) newBestText.rectTransform.localScale = Vector3.one * (1f + 0.06f * Mathf.Sin(Time.unscaledTime * 6f));
            
            yield return null;
        }

        // Fade to black, then start a new day
        yield return Tween(fadeOutTime, t =>
        {
            float e = Smooth(t);
            SetOverlayAlpha(Mathf.Lerp(0.93f, 1f, e));
            content.alpha = 1f - e;
        });

        Time.timeScale = savedTimeScale;
        frozen = false;
        ReloadLevel();
    }

    private IEnumerator WakeUp()
    {
        EnsureUI();
        content.alpha = 0f;
        SetOverlayAlpha(1f);
        overlay.gameObject.SetActive(true);
        yield return Tween(1.2f, t => SetOverlayAlpha(1f - Smooth(t)));
        overlay.gameObject.SetActive(false);
    }

    private static void ReloadLevel()
    {
        wakeUpPending = true;
        Scene scene = SceneManager.GetActiveScene();
#if UNITY_EDITOR
        if (scene.buildIndex < 0)
        {
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path, new LoadSceneParameters(LoadSceneMode.Single));
            return;
        }
#endif
        SceneManager.LoadScene(scene.buildIndex);
    }

    private static IEnumerator Tween(float duration, Action<float> step)
    {
        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            step(Mathf.Clamp01(t / Mathf.Max(0.0001f, duration)));
            yield return null;
        }
        step(1f);
    }

    private static float Smooth(float t) { return t * t * (3f - 2f * t); }

    private static string Fmt(int v) { return v.ToString("N0", CultureInfo.InvariantCulture); }

    private void SetOverlayAlpha(float a)
    {
        Color c = overlay.color;
        c.a = a;
        overlay.color = c;
    }

    // ------------------------------------------------------------------ UI (built in code)

    private void EnsureUI()
    {
        if (uiRoot != null) return;

        uiRoot = new GameObject("NapDoor UI");
        Canvas canvas = uiRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;
        CanvasScaler scaler = uiRoot.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        Vector2 center = new Vector2(0.5f, 0.5f);
        Vector2 top = new Vector2(0.5f, 1f);
        Vector2 bottom = new Vector2(0.5f, 0f);
        Color gold = new Color(1f, 0.84f, 0.33f, 1f);

        // ---- E prompt with the confirm bar ----
        RectTransform prompt = NewRect("Prompt", uiRoot.transform);
        Place(prompt, bottom, bottom, new Vector2(0f, 190f), new Vector2(640f, 170f));
        promptGroup = prompt.gameObject.AddComponent<CanvasGroup>();
        promptGroup.alpha = 0f;
        promptGroup.interactable = false;
        promptGroup.blocksRaycasts = false;
        Image promptBg = prompt.gameObject.AddComponent<Image>();
        promptBg.color = new Color(0f, 0f, 0f, 0.5f);
        promptBg.raycastTarget = false;

        TextMeshProUGUI title = NewText("Title", prompt, "<color=#FFD54A>[E]</color>  Take a nap", 46f, Color.white, FontStyles.Bold);
        Place(title.rectTransform, top, top, new Vector2(0f, -16f), new Vector2(620f, 64f));
        promptSub = NewText("Sub", prompt, "Hold to end the day", 26f, new Color(0.85f, 0.9f, 1f, 0.85f), FontStyles.Normal);
        Place(promptSub.rectTransform, top, top, new Vector2(0f, -84f), new Vector2(620f, 34f));

        RectTransform bar = NewRect("Bar", prompt);
        Place(bar, bottom, bottom, new Vector2(0f, 22f), new Vector2(500f, 18f));
        Image barBg = bar.gameObject.AddComponent<Image>();
        barBg.color = new Color(1f, 1f, 1f, 0.18f);
        barBg.raycastTarget = false;
        barFill = NewRect("Fill", bar);
        barFill.anchorMin = Vector2.zero;
        barFill.anchorMax = new Vector2(0f, 1f);
        barFill.offsetMin = Vector2.zero;
        barFill.offsetMax = Vector2.zero;
        Image fill = barFill.gameObject.AddComponent<Image>();
        fill.color = gold;
        fill.raycastTarget = false;

        // ---- End of day screen ----
        RectTransform over = NewRect("End Of Day", uiRoot.transform);
        Stretch(over);
        overlay = over.gameObject.AddComponent<Image>();
        overlay.color = new Color(0.02f, 0.03f, 0.07f, 0f);
        overlay.raycastTarget = false;

        RectTransform contentRect = NewRect("Content", over);
        Stretch(contentRect);
        content = contentRect.gameObject.AddComponent<CanvasGroup>();
        content.alpha = 0f;
        content.interactable = false;
        content.blocksRaycasts = false;

        TextMeshProUGUI header = headerText = NewText("Header", contentRect, "THE DAY IS OVER", 40f, new Color(0.62f, 0.7f, 0.9f), FontStyles.Bold);
        header.characterSpacing = 12f;
        Place(header.rectTransform, center, center, new Vector2(0f, 250f), new Vector2(1400f, 60f));

        TextMeshProUGUI hsLabel = NewText("Today Label", contentRect, "TODAY", 60f, new Color(0.85f, 0.9f, 1f), FontStyles.Bold);
        Place(hsLabel.rectTransform, center, center, new Vector2(0f, 150f), new Vector2(1400f, 110f));

        bestNumber = NewText("Today Score", contentRect, "0", 190f, Color.white, FontStyles.Bold);
        Place(bestNumber.rectTransform, center, center, new Vector2(0f, -10f), new Vector2(1400f, 240f));

        todayText = NewText("Highscore", contentRect, "", 64f, gold, FontStyles.Bold);
        Place(todayText.rectTransform, center, center, new Vector2(0f, -170f), new Vector2(1200f, 70f));

        newBestText = NewText("New Best", contentRect, "NEW BEST!", 58f, gold, FontStyles.Bold);
        Place(newBestText.rectTransform, center, center, new Vector2(0f, -250f), new Vector2(1200f, 80f));

        footerText = NewText("Footer", contentRect, "", 32f, new Color(0.62f, 0.7f, 0.9f, 0.8f), FontStyles.Italic);
        Place(footerText.rectTransform, center, center, new Vector2(0f, -390f), new Vector2(1200f, 50f));

        over.gameObject.SetActive(false);
    }

    private static RectTransform NewRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    private static TextMeshProUGUI NewText(string name, RectTransform parent, string text, float size, Color color, FontStyles style)
    {
        RectTransform r = NewRect(name, parent);
        TextMeshProUGUI t = r.gameObject.AddComponent<TextMeshProUGUI>();
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.fontStyle = style;
        t.alignment = TextAlignmentOptions.Center;
        t.raycastTarget = false;
        t.outlineWidth = 0f; // the default font material has a thick outline that makes these hard to read
        return t;
    }

    private static void Place(RectTransform r, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        r.anchorMin = anchor;
        r.anchorMax = anchor;
        r.pivot = pivot;
        r.anchoredPosition = pos;
        r.sizeDelta = size;
    }

    private static void Stretch(RectTransform r)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = Vector2.zero;
        r.offsetMax = Vector2.zero;
    }
}
