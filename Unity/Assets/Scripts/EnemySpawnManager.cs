using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class EnemySpawnManager : MonoBehaviour
{
    [Header("Dependencies")]
    public SpawnSettingsApplier spawnSettings; // Connect to the PDDA component
    
    [Header("Spawn Settings")]
    public GameObject enemyPrefab;
    public List<Transform> spawnPoints;
    
    [Header("Safety Checks")]
    public bool spawnEnabled = true;

    private int currentActiveEnemies = 0;
    private Coroutine spawnRoutine;

    void OnEnable()
    {
        EnemyController.OnEnemyDied += HandleEnemyDied;
    }

    void OnDisable()
    {
        EnemyController.OnEnemyDied -= HandleEnemyDied;
    }

    void Start()
    {
        if (spawnSettings == null)
        {
            spawnSettings = FindFirstObjectByType<SpawnSettingsApplier>();
        }

        if (spawnPoints == null || spawnPoints.Count == 0)
        {
            Debug.LogError("EnemySpawnManager: No spawn points configured. Spawning disabled.");
            spawnEnabled = false;
        }

        if (enemyPrefab == null)
        {
            Debug.LogError("EnemySpawnManager: No enemy prefab configured. Spawning disabled.");
            spawnEnabled = false;
        }

        if (spawnEnabled)
        {
            spawnRoutine = StartCoroutine(SpawnLoop());
        }
    }

    public void StopSpawning()
    {
        spawnEnabled = false;
        if (spawnRoutine != null)
        {
            StopCoroutine(spawnRoutine);
        }
    }

    private IEnumerator SpawnLoop()
    {
        while (spawnEnabled)
        {
            // Wait based on PDDA controlled interval
            // Adding a small random variation (+-10%) so they don't spawn rhythmically
            float pddaInterval = spawnSettings != null ? spawnSettings.SpawnInterval : 2.0f;
            float variedInterval = pddaInterval * Random.Range(0.9f, 1.1f);
            
            yield return new WaitForSeconds(variedInterval);

            TrySpawnEnemy();
        }
    }

    private void TrySpawnEnemy()
    {
        int maxAllowed = spawnSettings != null ? spawnSettings.MaxActiveEnemies : 6;

        if (currentActiveEnemies >= maxAllowed)
        {
            // Skipping spawn because PDDA limit reached
            return;
        }

        SpawnEnemy();
    }

    private void SpawnEnemy()
    {
        // Pick random spawn point
        Transform sp = spawnPoints[Random.Range(0, spawnPoints.Count)];
        
        // Instantiate
        Instantiate(enemyPrefab, sp.position, sp.rotation);
        
        currentActiveEnemies++;
        Debug.Log($"[SpawnManager] Spawned virus at {sp.name}. Active: {currentActiveEnemies}/{(spawnSettings != null ? spawnSettings.MaxActiveEnemies : 6)}");
    }

    private void HandleEnemyDied()
    {
        currentActiveEnemies--;
        currentActiveEnemies = Mathf.Max(0, currentActiveEnemies); // Safety clamp
    }
}
