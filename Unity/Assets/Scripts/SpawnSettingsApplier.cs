using UnityEngine;

public class SpawnSettingsApplier : MonoBehaviour
{
    // Variables statiques pour conserver l'état de difficulté lors des rechargements de scène (morts du joueur).
    private static float currentSpawnInterval = -1f;
    private static int currentMaxActiveEnemies = -1;
    private static int current_active_spawn_points = -1;

    [Header("Default Target Difficulties")]
    [SerializeField] private float defaultSpawnInterval = 2.0f;
    [SerializeField] private int defaultMaxActiveEnemies = 6;
    [SerializeField] private int default_active_spawns = 2; // Seulement 2 points actifs au début

    public float SpawnInterval => currentSpawnInterval;
    public int MaxActiveEnemies => currentMaxActiveEnemies;
    public int ActiveSpawnPoints => current_active_spawn_points;

    private void Awake()
    {
        // Si non initialisé (premier lancement de la session), utiliser les valeurs par défaut
        if (currentSpawnInterval < 0f)
        {
            currentSpawnInterval = defaultSpawnInterval;
            currentMaxActiveEnemies = defaultMaxActiveEnemies;
            current_active_spawn_points = default_active_spawns;
        }
    }

    public void ApplyDecision(float newSpawnInterval, int newMaxActiveEnemies, int new_spawns)
    {
        currentSpawnInterval = Mathf.Max(0.1f, newSpawnInterval);
        currentMaxActiveEnemies = Mathf.Max(1, newMaxActiveEnemies);
        current_active_spawn_points = Mathf.Clamp(new_spawns, 2, 6); // Limite stricte pour le nombre de spawns

        Debug.Log($"PDDA appliqué: intervalle={currentSpawnInterval:F2}, max_ennemis={currentMaxActiveEnemies}, points_apparition={current_active_spawn_points}");
    }
}
