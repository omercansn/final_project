using UnityEngine;

public class SpawnSettingsApplier : MonoBehaviour
{
    [Header("Runtime Difficulty Params")]
    [SerializeField] private float spawnInterval = 2.0f;
    [SerializeField] private int maxActiveEnemies = 6;

    public float SpawnInterval => spawnInterval;
    public int MaxActiveEnemies => maxActiveEnemies;

    public void ApplyDecision(float newSpawnInterval, int newMaxActiveEnemies)
    {
        spawnInterval = Mathf.Max(0.1f, newSpawnInterval);
        maxActiveEnemies = Mathf.Max(1, newMaxActiveEnemies);

        Debug.Log($"PDDA applied: spawn_interval={spawnInterval:F2}, max_active_enemies={maxActiveEnemies}");
    }
}
