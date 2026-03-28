using System.Collections;
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent))]
public class EnemyController : MonoBehaviour
{
    [Header("Stats")]
    public float maxHealth = 50f;
    public float damage = 15f;
    public float attackRange = 2f;
    public float attackCooldown = 1.5f;

    [Header("Visual Theme (Virus)")]
    public Material virusMaterial; // Will be assigned to a red/purple glowing material
    public Renderer enemyRenderer;

    private float currentHealth;
    private float timeSpawned;
    private float lastAttackTime;
    private bool isDead = false;
    
    // References
    private NavMeshAgent agent;
    private Transform playerTarget;
    private PlayerHealth playerHealth;

    public static event System.Action OnEnemyDied;

    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        currentHealth = maxHealth;
        timeSpawned = Time.time;

        // Apply visual theme if provided
        if (enemyRenderer != null && virusMaterial != null)
        {
            enemyRenderer.material = virusMaterial;
        }

        // Find the player object (can be improved with a GameManager lookup)
        GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
        if (playerObj != null)
        {
            playerTarget = playerObj.transform;
            playerHealth = playerObj.GetComponent<PlayerHealth>();
        }
        else
        {
            Debug.LogWarning("EnemyController: Player not found (needs 'Player' tag).");
        }
    }

    void Update()
    {
        if (isDead) return;

        if (playerTarget != null)
        {
            // Yalnızca agent NavMesh üzerindeyse hareket kodu çalışsın
            if (agent.isActiveAndEnabled && agent.isOnNavMesh)
            {
                // Move towards player
                agent.SetDestination(playerTarget.position);

                // Check attack range
                float distanceToPlayer = Vector3.Distance(transform.position, playerTarget.position);
                if (distanceToPlayer <= attackRange)
                {
                    AttackPlayer();
                }
            }
        }
    }

    private void AttackPlayer()
    {
        if (Time.time - lastAttackTime >= attackCooldown)
        {
            lastAttackTime = Time.time;
            
            if (playerHealth != null)
            {
                // Cause damage to player
                playerHealth.TakeDamage(damage);
                
                // Optional: add a small visual "virus strike" pulse effect here
                Debug.Log("Enemy attacked player!");
            }
        }
    }

    public void TakeDamage(float amount)
    {
        if (isDead) return;

        currentHealth -= amount;
        
        if (currentHealth <= 0)
        {
            Die();
        }
    }

    private void Die()
    {
        isDead = true;
        agent.isStopped = true;
        
        // Calculate Time To Kill for PDDA
        float timeToKill = Time.time - timeSpawned;
        GameplayTelemetryCollector.ReportEnemyKilled(timeToKill);

        // Notify spawn manager
        OnEnemyDied?.Invoke();

        Debug.Log($"Enemy virus destroyed! TTK: {timeToKill:F2}s");

        // Visual death effect (shrink to nothing instead of popping instantly)
        StartCoroutine(DissolveAndDestroy());
    }

    private IEnumerator DissolveAndDestroy()
    {
        float duration = 0.5f;
        float elapsed = 0f;
        Vector3 initialScale = transform.localScale;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float normalized = elapsed / duration;
            transform.localScale = Vector3.Lerp(initialScale, Vector3.zero, normalized);
            yield return null;
        }

        Destroy(gameObject);
    }
}
