using UnityEngine;

/// <summary>
/// Applique et conserve les paramètres de difficulté décidés par le PDDA.
/// Les variables sont déclarées statiques afin de persister entre les
/// rechargements de scène (morts du joueur), garantissant la continuité
/// de l'état de difficulté du modèle PDDA.
/// </summary>
public class SpawnSettingsApplier : MonoBehaviour
{
    // Variables statiques pour conserver l'état de difficulté
    // lors des rechargements de scène (morts du joueur).
    private static float currentSpawnInterval = -1f;
    private static int currentMaxActiveEnemies = -1;
    private static int current_active_spawn_points = -1;

    [Header("Difficultés cibles par défaut")]
    [SerializeField] private float defaultSpawnInterval = 2.0f;
    [SerializeField] private int defaultMaxActiveEnemies = 6;
    [SerializeField] private int default_active_spawns = 2; // 2 points actifs au démarrage

    /// <summary>Intervalle d'apparition courant (secondes).</summary>
    public float SpawnInterval => currentSpawnInterval;

    /// <summary>Plafond d'ennemis actifs courant.</summary>
    public int MaxActiveEnemies => currentMaxActiveEnemies;

    /// <summary>Nombre de points d'apparition actifs courant.</summary>
    public int ActiveSpawnPoints => current_active_spawn_points;

    private void Awake()
    {
        // Si non initialisé (premier lancement), utiliser les valeurs par défaut
        if (currentSpawnInterval < 0f)
        {
            currentSpawnInterval = defaultSpawnInterval;
            currentMaxActiveEnemies = defaultMaxActiveEnemies;
            current_active_spawn_points = default_active_spawns;
        }
    }

    /// <summary>
    /// Applique les nouveaux paramètres de difficulté décidés par le contrôleur PDDA.
    /// Les valeurs sont écrêtées par des planchers de sécurité.
    /// </summary>
    /// <param name="newSpawnInterval">Nouvel intervalle d'apparition (s).</param>
    /// <param name="newMaxActiveEnemies">Nouveau plafond d'ennemis actifs.</param>
    /// <param name="new_spawns">Nouveau nombre de points d'apparition actifs.</param>
    public void ApplyDecision(
        float newSpawnInterval, int newMaxActiveEnemies, int new_spawns)
    {
        currentSpawnInterval = Mathf.Max(0.1f, newSpawnInterval);
        currentMaxActiveEnemies = Mathf.Max(1, newMaxActiveEnemies);

        // Limite stricte [2, 6] pour le nombre de points d'apparition
        current_active_spawn_points = Mathf.Clamp(new_spawns, 2, 6);

        Debug.Log(
            $"PDDA appliqué : intervalle={currentSpawnInterval:F2}, "
            + $"max_ennemis={currentMaxActiveEnemies}, "
            + $"points_apparition={current_active_spawn_points}");
    }
}
