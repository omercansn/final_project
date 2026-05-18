using System.Collections;
using UnityEngine;

/// <summary>
/// Spawne un cœur toutes les 60 secondes à une position aléatoire dans un cercle.
/// Le cœur disparaît après 15 secondes s'il n'est pas ramassé.
/// Un seul cœur présent à la fois sur la carte.
/// </summary>
public class LifePickupSpawner : MonoBehaviour
{
    [Header("Prefab")]
    [Tooltip("Prefab du cœur ramassable (LifePickup + Collider trigger + tag Player).")]
    public GameObject lifePickupPrefab;

    [Header("Zone de spawn (cercle)")]
    [Tooltip("Centre de la zone. Laisser vide pour utiliser la position de ce GameObject.")]
    public Transform spawnCenter;
    [Tooltip("Rayon du cercle de spawn.")]
    public float spawnRadius = 20f;
    [Tooltip("Hauteur Y fixe où le cœur apparaît.")]
    public float spawnHeight = 1f;

    [Header("Timing")]
    [Tooltip("Intervalle fixe entre deux spawns (secondes).")]
    public float SpawnIntervalSeconds = 60f;
    [Tooltip("Durée de vie du cœur avant disparition automatique.")]
    public float PickupLifetime = 15f;

    private GameObject _currentPickup;

    private void Start()
    {
        if (lifePickupPrefab == null)
        {
            Debug.LogError("[LifePickupSpawner] Prefab non assigné — désactivé.");
            enabled = false;
            return;
        }
        StartCoroutine(SpawnLoop());
    }

    private void OnDestroy()
    {
        if (_currentPickup != null)
            Destroy(_currentPickup);
    }

    private IEnumerator SpawnLoop()
    {
        while (true)
        {
            yield return new WaitForSeconds(SpawnIntervalSeconds);

            if (GameManager.Instance != null &&
                (GameManager.Instance.isGameOver || GameManager.Instance.IsRespawning))
                continue;

            // Ne pas spawner si le joueur est déjà au maximum de vies
            if (GameManager.Instance != null &&
                GameManager.Instance.LivesRemaining >= GameManager.Instance.maxLives)
            {
                Debug.Log("[LifePickupSpawner] Joueur au max de vies — spawn ignoré.");
                continue;
            }

            if (_currentPickup != null)
                Destroy(_currentPickup);

            Vector3 pos = PickSpawnPosition();
            _currentPickup = Instantiate(lifePickupPrefab, pos, Quaternion.identity);

            LifePickup lp = _currentPickup.GetComponent<LifePickup>();
            if (lp != null) lp.lifetime = PickupLifetime;

            Debug.Log($"[LifePickupSpawner] Cœur apparu à {pos} — disparaît dans {PickupLifetime}s.");
        }
    }

    private Vector3 PickSpawnPosition()
    {
        Vector3 center = spawnCenter != null ? spawnCenter.position : transform.position;
        Vector2 circle = Random.insideUnitCircle * spawnRadius;
        return new Vector3(center.x + circle.x, spawnHeight, center.z + circle.y);
    }
}
