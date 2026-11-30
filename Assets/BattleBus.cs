using UnityEngine;

public class BattleBus : MonoBehaviour
{
    public float speed = 10f;
    public int Wave = 1;
    public Transform startPOS;
    public Transform dropPoint;
    public Transform endPOS;

    public int waveEnemyAmount;

    public GameObject fireEnemy;
    public GameObject torpido;

    public bool droppedYet = false;

    void Start()
    {
        waveEnemyAmount = 10 * Wave;
        droppedYet = false;
        transform.position = startPOS.position;
    }

    void Update()
    {
        // Pick the current target based on the bus's state
        Vector3 target = droppedYet ? endPOS.position : dropPoint.position;

        // MoveTowards returns the new position, so it must be assigned
        transform.position = Vector3.MoveTowards(transform.position, target, speed * Time.deltaTime);

        // Check arrival
        if (transform.position == target)
        {
            if (!droppedYet)
            {
                DropEnemy(waveEnemyAmount);
                droppedYet = true;
            }
            else
            {
                Destroy(gameObject); // reached the end, remove the bus
            }
        }
    }

    void DropEnemy(int amount)
    {
        for (int i = 0; i < amount; i++)
        {
            GameObject prefab = Random.value < 0.5f ? fireEnemy : torpido;

            // Small random offset so enemies don't stack on one point
            Vector3 offset = new Vector3(Random.Range(-2f, 2f), 0f, Random.Range(-2f, 2f));
            Instantiate(prefab, transform.position + offset, Quaternion.identity);
        }
    }
}