using UnityEngine;

public class BattleBus : MonoBehaviour
{
    public float speed = 10f;
    public int Wave = 1;
    public bool increaseWaveOnRespawn = true;

    public Transform startPOS;
    public Transform dropPoint;
    public Transform endPOS;

    public int waveEnemyAmount;

    public GameObject fireEnemy;
    public GameObject torpido;

    public bool droppedYet = false;

    // Saved world positions, so they can't move with the bus
    Vector3 startPosition;
    Vector3 dropPosition;
    Vector3 endPosition;

    void Awake()
    {
        startPosition = startPOS.position;
        dropPosition = dropPoint.position;
        endPosition = endPOS.position;
    }

    void Start()
    {
        ResetBus();
    }

    // Teleports the bus back to the start and runs the route again
    public void Respawn()
    {
        if (increaseWaveOnRespawn)
            Wave++;

        gameObject.SetActive(true);
        ResetBus();
    }

    void ResetBus()
    {
        waveEnemyAmount = 10 * Wave;
        droppedYet = false;
        transform.position = startPosition; // instant teleport to the original spawn point
    }

    void Update()
    {
        Vector3 target = droppedYet ? endPosition : dropPosition;

        transform.position = Vector3.MoveTowards(transform.position, target, speed * Time.deltaTime);

        if (transform.position == target)
        {
            if (!droppedYet)
            {
                DropEnemy(waveEnemyAmount);
                droppedYet = true;
            }
            else
            {
                gameObject.SetActive(false); // hidden until the next Respawn()
            }
        }
    }

    void DropEnemy(int amount)
    {
        for (int i = 0; i < amount; i++)
        {
            GameObject prefab = Random.value < 0.5f ? fireEnemy : torpido;
            Vector3 offset = new Vector3(Random.Range(-2f, 2f), 0f, Random.Range(-2f, 2f));
            Instantiate(prefab, transform.position + offset, Quaternion.identity);
        }
    }
}