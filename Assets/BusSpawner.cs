using UnityEngine;

public class BattleBusSpawner : MonoBehaviour
{
    public BattleBus bus;
    public float interval = 20f;

    void Start()
    {
        // first respawn after `interval` seconds, then repeats every `interval` seconds
        InvokeRepeating(nameof(SpawnBus), interval, interval);
    }

    void SpawnBus()
    {
        bus.Respawn();
    }
}