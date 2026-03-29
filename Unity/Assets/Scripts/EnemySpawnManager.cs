using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class EnemySpawnManager : MonoBehaviour
{
    [Header("Dépendances")]
    public SpawnSettingsApplier spawnSettings; // Lier au composant PDDA
    
    [Header("Paramètres d'apparition")]
    public GameObject enemyPrefab;
    public List<Transform> spawnPoints;
    
    [Header("Contrôles de sécurité")]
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
            Debug.LogError("EnemySpawnManager: Aucun point d'apparition configuré. Apparition désactivée.");
            spawnEnabled = false;
        }

        if (enemyPrefab == null)
        {
            Debug.LogError("EnemySpawnManager: Aucun prefab d'ennemi configuré. Apparition désactivée.");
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
            // Attendre selon l'intervalle contrôlé par le PDDA
            // Ajout d'une petite variation aléatoire (+-10%) pour éviter un rythme répétitif
            float pdda_interval = spawnSettings != null ? spawnSettings.SpawnInterval : 2.0f;
            float varied_interval = pdda_interval * Random.Range(0.9f, 1.1f);
            
            yield return new WaitForSeconds(varied_interval);

            TrySpawnEnemy();
        }
    }

    private void TrySpawnEnemy()
    {
        int max_allowed = spawnSettings != null ? spawnSettings.MaxActiveEnemies : 6;

        if (currentActiveEnemies >= max_allowed)
        {
            // Apparition ignorée car la limite PDDA est atteinte
            return;
        }

        SpawnEnemy();
    }

    private void SpawnEnemy()
    {
        // Limiter le choix aux points d'apparition actifs définis par le PDDA
        int active_count = spawnSettings != null ? spawnSettings.ActiveSpawnPoints : 2;
        int max_index = Mathf.Min(active_count, spawnPoints.Count);
        
        // Choisir un point aléatoire parmi la sélection active
        Transform sp = spawnPoints[Random.Range(0, max_index)];
        
        // Instancier
        Instantiate(enemyPrefab, sp.position, sp.rotation);
        
        currentActiveEnemies++;
        Debug.Log($"[SpawnManager] Virus apparu à {sp.name}. Actifs: {currentActiveEnemies}/{(spawnSettings != null ? spawnSettings.MaxActiveEnemies : 6)} | Points configurés: {max_index}");
    }

    private void HandleEnemyDied()
    {
        currentActiveEnemies--;
        currentActiveEnemies = Mathf.Max(0, currentActiveEnemies); // Sécurité
    }
}
