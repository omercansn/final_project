using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gestionnaire d'apparition des ennemis.
/// Contrôle la boucle d'apparition en fonction des paramètres
/// définis par le système PDDA via SpawnSettingsApplier.
/// </summary>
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
        // S'abonner à l'événement de mort d'un ennemi
        EnemyController.OnEnemyDied += HandleEnemyDied;
    }

    void OnDisable()
    {
        // Se désabonner pour éviter les fuites mémoire
        EnemyController.OnEnemyDied -= HandleEnemyDied;
    }

    void Start()
    {
        // Recherche automatique si la référence n'est pas assignée
        if (spawnSettings == null)
        {
            spawnSettings = FindFirstObjectByType<SpawnSettingsApplier>();
        }

        // Vérification de la configuration des points d'apparition
        if (spawnPoints == null || spawnPoints.Count == 0)
        {
            Debug.LogError(
                "EnemySpawnManager : Aucun point d'apparition configuré. "
                + "Apparition désactivée.");
            spawnEnabled = false;
        }

        // Vérification du prefab ennemi
        if (enemyPrefab == null)
        {
            Debug.LogError(
                "EnemySpawnManager : Aucun prefab d'ennemi configuré. "
                + "Apparition désactivée.");
            spawnEnabled = false;
        }

        // Démarrer la boucle d'apparition si la configuration est valide
        // et qu'aucun client PDDA n'est présent (sinon le PDDA appellera StartSpawning())
        if (spawnEnabled)
        {
            var apiClient = FindFirstObjectByType<PddaApiClient>();
            if (apiClient == null || !apiClient.isActiveAndEnabled)
            {
                spawnRoutine = StartCoroutine(SpawnLoop());
            }
        }
    }

    /// <summary>
    /// Démarre la boucle d'apparition (généralement appelée par PddaApiClient
    /// une fois l'initialisation et l'identification terminées).
    /// </summary>
    public void StartSpawning()
    {
        if (spawnRoutine == null && spawnPoints != null && spawnPoints.Count > 0)
        {
            spawnEnabled = true;
            spawnRoutine = StartCoroutine(SpawnLoop());
        }
    }

    /// <summary>
    /// Arrête définitivement l'apparition d'ennemis (appelée lors de la mort du joueur).
    /// </summary>
    public void StopSpawning()
    {
        spawnEnabled = false;
        if (spawnRoutine != null)
        {
            StopCoroutine(spawnRoutine);
        }
    }

    /// <summary>
    /// Boucle principale d'apparition. L'intervalle est contrôlé par le PDDA
    /// avec une légère variation aléatoire (±10 %) pour éviter la monotonie.
    /// </summary>
    private IEnumerator SpawnLoop()
    {
        while (spawnEnabled)
        {
            // Récupérer l'intervalle défini par le PDDA
            float pdda_interval = spawnSettings != null
                ? spawnSettings.SpawnInterval : 2.0f;

            // Ajouter une variation aléatoire de ±10 %
            float varied_interval = pdda_interval * Random.Range(0.9f, 1.1f);

            yield return new WaitForSeconds(varied_interval);

            TrySpawnEnemy();
        }
    }

    /// <summary>
    /// Tente de faire apparaître un ennemi si le plafond PDDA
    /// n'est pas encore atteint.
    /// </summary>
    private void TrySpawnEnemy()
    {
        int max_allowed = spawnSettings != null
            ? spawnSettings.MaxActiveEnemies : 6;

        if (currentActiveEnemies >= max_allowed)
        {
            // Apparition ignorée : limite PDDA atteinte
            return;
        }

        SpawnEnemy();
    }

    /// <summary>
    /// Instancie un ennemi sur un point d'apparition choisi aléatoirement
    /// parmi les points actifs définis par le PDDA.
    /// </summary>
    private void SpawnEnemy()
    {
        // Limiter le choix aux points d'apparition actifs (PDDA)
        int active_count = spawnSettings != null
            ? spawnSettings.ActiveSpawnPoints : 2;
        int max_index = Mathf.Min(active_count, spawnPoints.Count);

        // Choisir un point aléatoire parmi la sélection active
        Transform sp = spawnPoints[Random.Range(0, max_index)];

        // Instancier l'ennemi au point sélectionné
        Instantiate(enemyPrefab, sp.position, sp.rotation);

        currentActiveEnemies++;
        Debug.Log(
            $"[SpawnManager] Virus apparu à {sp.name}. "
            + $"Actifs : {currentActiveEnemies}/"
            + $"{(spawnSettings != null ? spawnSettings.MaxActiveEnemies : 6)} "
            + $"| Points configurés : {max_index}");
    }

    /// <summary>
    /// Décrémenter le compteur d'ennemis actifs lors d'une mort.
    /// </summary>
    private void HandleEnemyDied()
    {
        currentActiveEnemies--;
        currentActiveEnemies = Mathf.Max(0, currentActiveEnemies); // Sécurité
    }
}
