using UnityEngine;

/// <summary>
/// Plays a looping track that fades in once the score multiplier reaches the
/// start multiplier, and fades back out when the combo is lost, you die,
/// or the game freezes for the end of day screen.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class ComboMusic : MonoBehaviour
{
    [SerializeField] AudioClip clip;
    [Tooltip("Music starts at this multiplier or higher.")]
    [SerializeField] int startMultiplier = 7;
    [Range(0f, 1f)]
    [SerializeField] float maxVolume = 0.7f;
    [Tooltip("Seconds to fade from silence to full volume.")]
    [SerializeField] float fadeInTime = 4f;
    [Tooltip("Seconds to fade out when the multiplier drops.")]
    [SerializeField] float fadeOutTime = 2.5f;

    AudioSource source;
    BatSwing bat;
    PlayerHealth health;

    void Awake()
    {
        source = GetComponent<AudioSource>();
        source.clip = clip;
        source.loop = true;
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.volume = 0f;
    }

    void Start()
    {
        bat = FindFirstObjectByType<BatSwing>(FindObjectsInactive.Include);
        health = FindFirstObjectByType<PlayerHealth>();
    }

    void Update()
    {
        bool dead = health != null && health.IsDead;
        bool frozen = Time.timeScale <= 0f;
        bool hot = bat != null && bat.Multiplier >= startMultiplier && !dead && !frozen;

        // Unscaled time so the fade still works while the end of day screen freezes the game
        float dt = Time.unscaledDeltaTime;

        if (hot)
        {
            if (!source.isPlaying)
            {
                source.volume = 0f;
                source.Play();
            }
            source.volume = Mathf.MoveTowards(source.volume, maxVolume, maxVolume / Mathf.Max(0.01f, fadeInTime) * dt);
        }
        else if (source.isPlaying)
        {
            source.volume = Mathf.MoveTowards(source.volume, 0f, maxVolume / Mathf.Max(0.01f, fadeOutTime) * dt);
            if (source.volume <= 0f) source.Stop();
        }
    }
}
