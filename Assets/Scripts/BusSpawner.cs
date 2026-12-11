using UnityEngine;

public class BattleBusSpawner : MonoBehaviour
{
    // How many times Level 1 has loaded since the player pressed Play in the menu.
    // 0 means the next load is the first day. Button.LoadScene("Level 1") resets it.
    static int daysStarted;
    public static void ResetDays() { daysStarted = 0; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { daysStarted = 0; }

    public BattleBus bus;
    public float interval = 20f;
    [Tooltip("Seconds before the first bus on every day after the first one.")]
    public float laterDayDelay = 5f;

    public bool IsFirstDay { get; private set; }
    bool started;

    void Start()
    {
        IsFirstDay = daysStarted == 0;
        daysStarted++;

        // Keep the bus parked until it is time for it to spawn
        bus.gameObject.SetActive(false);

        // First day: wait for the player to hit the BattleBusTrigger.
        // Later days: just a short delay.
        if (!IsFirstDay)
            Invoke(nameof(StartSpawning), laterDayDelay);
    }

    // Called by BattleBusTrigger. Only does anything on the first day.
    public void PlayerReachedTrigger()
    {
        if (IsFirstDay) StartSpawning();
    }

    void StartSpawning()
    {
        if (started) return;
        started = true;

        bus.Launch();
        // next buses come every `interval` seconds after the first one
        InvokeRepeating(nameof(SpawnBus), interval, interval);
    }

    void SpawnBus()
    {
        bus.Respawn();
    }
}
