using UnityEngine;

public class SpawnSettingsApplier : MonoBehaviour
{
    // Variables statiques pour conserver l'état de difficulté lors des rechargements de scène (morts du joueur).
    private static float currentSpawnInterval = -1f;
    private static int currentMaxActiveEnemies = -1;

    [Header("Default Target Difficulties")]
    [SerializeField] private float defaultSpawnInterval = 2.0f;
    [SerializeField] private int defaultMaxActiveEnemies = 6;

    public float SpawnInterval => currentSpawnInterval;
    public int MaxActiveEnemies => currentMaxActiveEnemies;

    private void Awake()
    {
        // Si non initialisé (premier lancement de la session), utiliser les valeurs par défaut
        if (currentSpawnInterval < 0f)
        {
            currentSpawnInterval = defaultSpawnInterval;
            currentMaxActiveEnemies = defaultMaxActiveEnemies;
        }
    }

    public void ApplyDecision(float newSpawnInterval, int newMaxActiveEnemies)
    {
        currentSpawnInterval = Mathf.Max(0.1f, newSpawnInterval);
        currentMaxActiveEnemies = Mathf.Max(1, newMaxActiveEnemies);

        Debug.Log($"PDDA applied: spawn_interval={currentSpawnInterval:F2}, max_active_enemies={currentMaxActiveEnemies}");
    }
}
