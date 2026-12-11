using UnityEngine;

public class BattleBus : MonoBehaviour
{
    public float speed = 10f;
    public int Wave = 1;
    public bool increaseWaveOnRespawn = true;

    public Transform startPOS;
    public Transform dropPoint;
    public Transform endPOS;

    public int EnemyPerWave = 4;          // enemies in wave 1
    public int extraEnemiesPerWave = 2;
    public int maxEnemiesPerWave = 16;

    public int waveEnemyAmount;

    public GameObject fireEnemy;
    public GameObject torpido;
    public GameObject christmasLover;

    [Header("Spawn chances (relative weights)")]
    public float fireEnemyWeight = 65f;
    public float torpidoWeight = 22f;
    public float loverWeight = 13f;
    public int maxLoversPerDrop = 2;

    public bool droppedYet = false;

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

    public void Respawn()
    {
        if (increaseWaveOnRespawn)
            Wave++;

        gameObject.SetActive(true);
        ResetBus();
    }

    // First appearance of the bus: spawns it without raising the wave
    public void Launch()
    {
        gameObject.SetActive(true);
        ResetBus();
    }

    void ResetBus()
    {
        waveEnemyAmount = Mathf.Min(maxEnemiesPerWave, EnemyPerWave + extraEnemiesPerWave * (Wave - 1));
        droppedYet = false;
        transform.position = startPosition;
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
                gameObject.SetActive(false);
            }
        }
    }

    void DropEnemy(int amount)
    {
        int lovers = 0;
        for (int i = 0; i < amount; i++)
        {
            float lw = christmasLover != null && lovers < maxLoversPerDrop ? loverWeight : 0f;
            float roll = Random.value * (fireEnemyWeight + torpidoWeight + lw);
            GameObject prefab = fireEnemy;
            if (roll >= fireEnemyWeight) prefab = roll < fireEnemyWeight + torpidoWeight || lw <= 0f ? torpido : christmasLover;

            Quaternion rotation = Quaternion.identity;
            if (prefab == christmasLover) { lovers++; rotation = prefab.transform.rotation; }

            Vector3 offset = new Vector3(Random.Range(-2f, 2f), 0f, Random.Range(-2f, 2f));
            Instantiate(prefab, transform.position + offset, rotation);
        }
    }
}
