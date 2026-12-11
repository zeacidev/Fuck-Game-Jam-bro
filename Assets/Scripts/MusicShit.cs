using UnityEngine;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(AudioSource))]
public class MusicShit : MonoBehaviour
{
    public static MusicShit Instance { get; private set; }

    [Header("Volume")]
    [Tooltip("Volume in the menus (Main Menu, Settings, Donate).")]
    [Range(0f, 1f)] [SerializeField] float menuVolume = 1f;
    [Tooltip("Quiet background volume while playing Level 1.")]
    [Range(0f, 1f)] [SerializeField] float levelVolume = 0.15f;
    [Tooltip("Seconds to fade between the two volumes.")]
    [SerializeField] float fadeTime = 1.5f;
    [SerializeField] string levelSceneName = "Level 1";

    AudioSource source;
    float targetVolume;
    bool subscribed;

    void Awake()
    {
        // A second copy (e.g. coming back to the main menu) must not play over the original
        if (Instance != null && Instance != this)
        {
            // Deactivate immediately so its Play On Awake never produces sound,
            // then destroy it at the end of the frame
            gameObject.SetActive(false);
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        source = GetComponent<AudioSource>();
        source.loop = true;

        targetVolume = VolumeFor(SceneManager.GetActiveScene());
        source.volume = targetVolume;
        if (!source.isPlaying) source.Play();

        SceneManager.sceneLoaded += OnSceneLoaded;
        subscribed = true;
    }

    void OnDestroy()
    {
        if (subscribed) SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    float VolumeFor(Scene scene)
    {
        return scene.name == levelSceneName ? levelVolume : menuVolume;
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        targetVolume = VolumeFor(scene);
    }

    void Update()
    {
        if (source == null) return;
        // Unscaled so it still fades while the game is frozen (end of day screen)
        source.volume = Mathf.MoveTowards(source.volume, targetVolume, Time.unscaledDeltaTime / Mathf.Max(0.01f, fadeTime));
    }

    public void StopMusic()
    {
        if (source != null) source.Stop();
        Instance = null;
        Destroy(gameObject);
    }
}
