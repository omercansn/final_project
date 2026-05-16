using System.Collections;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Contrôleur d'un ennemi (virus) dans l'arène.
/// Gère le déplacement via NavMeshAgent, l'attaque du joueur
/// et la notification de la télémétrie PDDA lors de la mort.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public class EnemyController : MonoBehaviour
{
    [Header("Statistiques")]
    public float maxHealth = 50f;
    public float damage = 5f;
    public float attackRange = 2f;
    public float attackCooldown = 1.5f;

    [Header("Thème visuel (Virus)")]
    public Material virusMaterial; // Matériau émissif rouge/violet à assigner
    public Renderer enemyRenderer;

    private float currentHealth;
    private float timeSpawned;       // Instant d'apparition pour le calcul du TTK
    private float lastAttackTime;
    private bool isDead = false;
    
    // Références aux composants externes
    private NavMeshAgent agent;
    private Transform playerTarget;
    private PlayerHealth playerHealth;
    private EnemyHealthBar healthBar;

    /// <summary>Événement statique déclenché à la mort d'un ennemi.</summary>
    public static event System.Action OnEnemyDied;

    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        currentHealth = maxHealth;
        timeSpawned = Time.time;

        // Appliquer le thème visuel si un matériau est fourni
        if (enemyRenderer != null && virusMaterial != null)
        {
            enemyRenderer.material = virusMaterial;
        }

        // Rechercher l'objet joueur par son tag
        GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
        if (playerObj != null)
        {
            playerTarget = playerObj.transform;
            playerHealth = playerObj.GetComponent<PlayerHealth>();
        }
        else
        {
            Debug.LogWarning("EnemyController : Joueur introuvable (tag 'Player' requis).");
        }

        // Créer la barre de vie flottante
        GameObject hbObj = new GameObject("HealthBarController");
        healthBar = hbObj.AddComponent<EnemyHealthBar>();
        healthBar.Initialize(transform, maxHealth);
    }

    void Update()
    {
        if (isDead) return;

        // ARRÊTER TOUTE ACTIVITÉ SI LA PARTIE EST TERMINÉE (Mort du joueur)
        if (GameManager.Instance != null && GameManager.Instance.isGameOver)
        {
            if (agent.isActiveAndEnabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
            }
            return;
        }

        if (playerTarget != null)
        {
            // Vérifier que l'agent est actif et présent sur le NavMesh
            if (agent.isActiveAndEnabled && agent.isOnNavMesh)
            {
                // Gestion de la Calibration (Phase 1 immobile)
                if (GameManager.Instance != null && !GameManager.Instance.AreEnemiesAllowedToMove())
                {
                    agent.isStopped = true;
                    return;
                }

                // Reprendre le mouvement si nécessaire (cas après mort/restart in-situ éventuel)
                if (agent.isStopped) agent.isStopped = false;

                // Se déplacer vers le joueur
                agent.SetDestination(playerTarget.position);

                // Vérifier la portée d'attaque
                float distanceToPlayer = Vector3.Distance(
                    transform.position, playerTarget.position);

                if (distanceToPlayer <= attackRange)
                {
                    AttackPlayer();
                }
            }
        }
    }

    /// <summary>
    /// Inflige des dégâts au joueur si le temps de recharge est écoulé.
    /// </summary>
    private void AttackPlayer()
    {
        if (Time.time - lastAttackTime >= attackCooldown)
        {
            lastAttackTime = Time.time;
            
            if (playerHealth != null)
            {
                // Infliger des dégâts au joueur
                playerHealth.TakeDamage(damage);
                
                Debug.Log("L'ennemi a attaqué le joueur !");
            }
        }
    }

    /// <summary>
    /// Réduit les points de vie de l'ennemi et déclenche la mort si nécessaire.
    /// </summary>
    /// <param name="amount">Montant des dégâts reçus.</param>
    public void TakeDamage(float amount)
    {
        if (isDead) return;

        currentHealth -= amount;

        // Mettre à jour la barre de vie flottante
        if (healthBar != null)
            healthBar.UpdateHealth(currentHealth, maxHealth);
        
        if (currentHealth <= 0)
        {
            Die();
        }
    }

    /// <summary>
    /// Gère la séquence de mort : calcul du TTK, notification
    /// à la télémétrie PDDA et au gestionnaire d'apparition.
    /// </summary>
    private void Die()
    {
        isDead = true;
        agent.isStopped = true;

        // Masquer la barre de vie
        if (healthBar != null)
            healthBar.Hide();
        
        // Calculer le Time To Kill pour la télémétrie PDDA
        float timeToKill = Time.time - timeSpawned;
        GameplayTelemetryCollector.ReportEnemyKilled(timeToKill);
        AudioManager.Play("enemy_death", 0.8f);
        // (Le SFX "kill" est joué via HitMarkerEffect, abonné à OnEnemyDied —
        // pas besoin de le déclencher ici pour éviter les doublons.)

        // Notifier le gestionnaire d'apparition
        OnEnemyDied?.Invoke();

        Debug.Log($"Virus ennemi détruit ! TTK : {timeToKill:F2}s");

        // Effet de mort visuel (rétrécissement progressif)
        StartCoroutine(DissolveAndDestroy());
    }

    /// <summary>
    /// Coroutine d'effet de dissolution : l'ennemi rétrécit
    /// progressivement avant d'être détruit.
    /// </summary>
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
