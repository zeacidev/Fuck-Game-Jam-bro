using UnityEngine;

/// <summary>
/// Put on the invisible trigger box. On the first day the battle bus only starts
/// once the player walks into it.
/// </summary>
[RequireComponent(typeof(Collider))]
public class BattleBusTrigger : MonoBehaviour
{
    [SerializeField] BattleBusSpawner spawner;

    void Awake()
    {
        if (spawner == null)
            spawner = FindFirstObjectByType<BattleBusSpawner>(FindObjectsInactive.Include);
    }

    void OnTriggerEnter(Collider other)
    {
        if (spawner == null) return;
        if (other.CompareTag("Player") || other.GetComponentInParent<FirstPersonController>() != null)
            spawner.PlayerReachedTrigger();
    }
}
