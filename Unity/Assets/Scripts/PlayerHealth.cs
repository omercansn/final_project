using UnityEngine;
using System.Collections;

/// <summary>
/// Système de santé du joueur.
/// Gère les points de vie, la guérison passive, la détection de chute
/// hors limites et la séquence de mort. Rapporte les dégâts subis
/// à la télémétrie PDDA pour le calcul du score de stress.
/// </summary>
public class PlayerHealth : MonoBehaviour
{
    [Header("Paramètres")]
    public float maxHealth = 100f;
    [SerializeField] private float currentHealth;
    public float fall_threshold_y = -10f; // Seuil de chute pour la téléportation

    /// <summary>Points de vie courants (lecture seule pour l'overlay).</summary>
    public float CurrentHealth => currentHealth;

    [Header("Effets")]
    public float healRate = 2f;   // Guérison passive par seconde
    public float healDelay = 5f;  // Délai avant la guérison automatique

    private float lastDamageTime;
    private bool isDead = false;
    private Vector3 initial_spawn_position; // Point de réapparition initial

    /// <summary>Événement déclenché lors d'un changement de santé (pour l'UI).</summary>
    public event System.Action<float, float> OnHealthChanged;

    void Start()
    {
        currentHealth = maxHealth;

        // Sauvegarder la position de départ pour la téléportation
        initial_spawn_position = transform.position;
        
        // Assurer le statut de vie dans la télémétrie au démarrage
        GameplayTelemetryCollector.ReportPlayerAlive(true);
    }

    void Update()
    {
        if (isDead) return;

        // Logique de guérison passive après un délai sans dégâts
        if (Time.time - lastDamageTime > healDelay
            && currentHealth < maxHealth)
        {
            currentHealth += healRate * Time.deltaTime;
            currentHealth = Mathf.Min(currentHealth, maxHealth);
            OnHealthChanged?.Invoke(currentHealth, maxHealth);
        }

        // Vérification de la chute hors limites (Out of Bounds)
        if (transform.position.y < fall_threshold_y)
        {
            teleport_to_spawn();
        }
    }

    /// <summary>
    /// Téléporte le joueur au point d'apparition initial.
    /// Désactive temporairement le CharacterController pour
    /// permettre le déplacement forcé de la position.
    /// </summary>
    private void teleport_to_spawn()
    {
        CharacterController cc = GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        
        transform.position = initial_spawn_position;
        
        if (cc != null) cc.enabled = true;
        
        Debug.Log(
            "Joueur téléporté au point d'apparition après une chute.");
    }

    /// <summary>
    /// Inflige des dégâts au joueur et rapporte l'événement
    /// à la télémétrie PDDA.
    /// </summary>
    /// <param name="damageAmount">Montant des dégâts (points de vie).</param>
    public void TakeDamage(float damageAmount)
    {
        if (isDead) return;

        // Appliquer les dégâts
        currentHealth -= damageAmount;
        lastDamageTime = Time.time;
        
        // Rapporter à la télémétrie PDDA
        GameplayTelemetryCollector.ReportDamageTaken(damageAmount);

        // SFX hit — atténué pour rester sous la musique panic.
        AudioManager.Play("hit", 0.8f);

        // Battement de cœur si on tombe sous le seuil critique (≤ 25 PV).
        if (currentHealth > 0f && currentHealth <= 25f)
        {
            AudioManager.Play("heartbeat", 0.7f);
        }

        // Déclencher l'événement de mise à jour de l'interface
        OnHealthChanged?.Invoke(currentHealth, maxHealth);

        Debug.Log($"Joueur touché ! PV : {currentHealth:F1}/{maxHealth}");

        // Vérifier la mort
        if (currentHealth <= 0)
        {
            Die();
        }
    }

    /// <summary>
    /// Séquence de mort : mettre à jour la télémétrie, notifier
    /// le GameManager et désactiver les contrôles du joueur.
    /// Si des vies restent, la scène sera rechargée (respawn) ;
    /// sinon c'est le Game Over définitif.
    /// </summary>
    private void Die()
    {
        isDead = true;
        currentHealth = 0;
        OnHealthChanged?.Invoke(currentHealth, maxHealth);

        Debug.Log("Le joueur est mort !");

        // SFX mort
        AudioManager.Play("player_death");

        // Mettre à jour le statut de vie dans la télémétrie
        GameplayTelemetryCollector.ReportPlayerAlive(false);

        // Désactiver le mouvement et l'arme pendant la séquence de mort
        PlayerController pc = GetComponent<PlayerController>();
        if (pc != null) pc.enabled = false;

        WeaponController wc = GetComponentInChildren<WeaponController>();
        if (wc != null) wc.enabled = false;

        // Notifier le GameManager — il décide respawn ou Game Over
        GameManager gm = FindFirstObjectByType<GameManager>();
        if (gm != null)
        {
            gm.PlayerDied();
        }
        else
        {
            Debug.LogWarning(
                "PlayerHealth : Aucun GameManager trouvé "
                + "pour gérer l'état de mort.");
        }
    }
}
