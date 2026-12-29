using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class EnemySpawner : MonoBehaviour
{
    [Header("Spawning")]
    [SerializeField] private GameObject[] enemyPrefabs;
    [SerializeField] private Transform[] spawnPoints;

    [Header("Wave Settings")]
    [SerializeField] private int baseEnemiesPerWave = 3;
    [SerializeField] private float timeBetweenWaves = 5f;
    [SerializeField] private float spawnDelay = 0.5f;
    [SerializeField] private int maxWaves = 0;

    [Header("Difficulty Scaling")]
    [SerializeField] private int enemiesPerWaveIncrease = 1;
    [SerializeField] private float waveDelayReduction = 0.25f;
    [SerializeField] private float minWaveDelay = 2f;

    public System.Action<int> OnWaveStarted;
    public System.Action OnAllWavesComplete;

    private int currentWave = 0;
    private int aliveCount = 0;
    private readonly List<EnemyHealth> spawnedEnemies = new List<EnemyHealth>();
    private bool isSpawning = false;
    private bool allWavesDone = false;
    private bool warnedAboutConfig = false;
    private float nextWaveTime = -1f;

    public int CurrentWave => currentWave;
    public int AliveCount => aliveCount;
    public bool AllWavesDone => allWavesDone;

    private void OnEnable()
    {
        ValidateConfig();
        StartNextWave();
    }

    private void Update()
    {
        if (nextWaveTime < 0f) return;
        if (Time.time < nextWaveTime) return;

        nextWaveTime = -1f;
        StartNextWave();
    }

    private void OnDisable()
    {
        nextWaveTime = -1f;

        foreach (EnemyHealth enemy in spawnedEnemies)
        {
            if (enemy != null)
                enemy.OnDeath -= OnEnemyKilled;
        }
        spawnedEnemies.Clear();
    }

    /// <summary>
    /// Without this an unconfigured spawner fails silently: no enemies appear and
    /// the level looks broken with no indication of why.
    /// </summary>
    private void ValidateConfig()
    {
        if (warnedAboutConfig) return;

        bool ok = true;

        if (enemyPrefabs == null || enemyPrefabs.Length == 0)
        {
            Debug.LogError($"EnemySpawner '{name}': enemyPrefabs is empty. No enemies will spawn.", this);
            ok = false;
        }
        else
        {
            for (int i = 0; i < enemyPrefabs.Length; i++)
            {
                if (enemyPrefabs[i] == null)
                {
                    Debug.LogError($"EnemySpawner '{name}': enemyPrefabs[{i}] is an empty slot.", this);
                    ok = false;
                }
            }
        }

        if (spawnPoints == null || spawnPoints.Length == 0)
        {
            Debug.LogError($"EnemySpawner '{name}': spawnPoints is empty. No spawn positions available.", this);
            ok = false;
        }

        if (ok) warnedAboutConfig = true;
    }

    [ContextMenu("Start Next Wave")]
    public void StartNextWave()
    {
        if (allWavesDone) return;
        if (isSpawning) return;

        if (maxWaves > 0 && currentWave >= maxWaves)
        {
            allWavesDone = true;
            OnAllWavesComplete?.Invoke();
            return;
        }

        if (enemyPrefabs == null || enemyPrefabs.Length == 0 || spawnPoints == null || spawnPoints.Length == 0)
        {
            Debug.LogWarning($"EnemySpawner '{name}': no prefabs or spawn points assigned; skipping wave.", this);
            allWavesDone = true;
            return;
        }

        StartCoroutine(SpawnWave());
    }

    private IEnumerator SpawnWave()
    {
        isSpawning = true;
        currentWave++;

        int enemiesThisWave = baseEnemiesPerWave + (currentWave - 1) * enemiesPerWaveIncrease;
        OnWaveStarted?.Invoke(currentWave);

        for (int i = 0; i < enemiesThisWave; i++)
        {
            GameObject prefab = PickPrefab();
            if (prefab == null) break;

            Transform point = spawnPoints[i % spawnPoints.Length];
            if (point == null) continue;

            GameObject instance = Instantiate(prefab, point.position, point.rotation);
            EnemyHealth health = instance.GetComponent<EnemyHealth>();

            if (health != null)
            {
                health.OnDeath += OnEnemyKilled;
                spawnedEnemies.Add(health);
                aliveCount++;
            }
            else
            {
                Debug.LogError($"Enemy prefab '{prefab.name}' has no EnemyHealth; it will never report a death.", prefab);
            }

            yield return new WaitForSeconds(spawnDelay);
        }

        isSpawning = false;

        // If the last enemy died while this wave was still spawning, the death
        // handler could not schedule the next wave. Recover here.
        if (aliveCount <= 0) ScheduleNextWave(0f);
    }

    private GameObject PickPrefab()
    {
        for (int attempt = 0; attempt < 8; attempt++)
        {
            GameObject candidate = enemyPrefabs[Random.Range(0, enemyPrefabs.Length)];
            if (candidate != null) return candidate;
        }

        foreach (GameObject p in enemyPrefabs)
        {
            if (p != null) return p;
        }

        return null;
    }

    private void OnEnemyKilled()
    {
        aliveCount--;
        if (aliveCount < 0) aliveCount = 0;

        if (aliveCount <= 0 && !isSpawning)
            ScheduleNextWave(NextWaveDelay());
    }

    private float NextWaveDelay()
    {
        return Mathf.Max(minWaveDelay, timeBetweenWaves - (currentWave - 1) * waveDelayReduction);
    }

    private void ScheduleNextWave(float delay)
    {
        if (allWavesDone) return;
        nextWaveTime = Time.time + delay;
    }
}
