using UnityEngine;
using System.Collections;

public class PlayerHealth : MonoBehaviour
{
    [Header("Paramètres")]
    public float maxHealth = 100f;
    [SerializeField] private float currentHealth;
    public float fall_threshold_y = -10f; // Seuil de chute pour la téléportation
    
    [Header("Effets")]
    public float healRate = 2f; // Guérison passive par seconde
    public float healDelay = 5f; // Délai avant la guérison

    private float lastDamageTime;
    private bool isDead = false;
    private Vector3 initial_spawn_position; // Point de réapparition initial

    // Événement optionnel pour la mise à jour de l'interface utilisateur
    public event System.Action<float, float> OnHealthChanged;

    void Start()
    {
        currentHealth = maxHealth;
        initial_spawn_position = transform.position; // Sauvegarder la position de départ
        
        // Assurer le statut de vie du joueur dans la télémétrie au démarrage
        GameplayTelemetryCollector.ReportPlayerAlive(true);
    }

    void Update()
    {
        if (isDead) return;

        // Logique de guérison passive
        if (Time.time - lastDamageTime > healDelay && currentHealth < maxHealth)
        {
            currentHealth += healRate * Time.deltaTime;
            currentHealth = Mathf.Min(currentHealth, maxHealth);
            OnHealthChanged?.Invoke(currentHealth, maxHealth);
        }

        // Vérification de la chute (Out of Bounds)
        if (transform.position.y < fall_threshold_y)
        {
            teleport_to_spawn();
        }
    }

    private void teleport_to_spawn()
    {
        // Désactiver le contrôleur de personnage pour forcer le déplacement physique
        CharacterController cc = GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        
        transform.position = initial_spawn_position;
        
        if (cc != null) cc.enabled = true;
        
        Debug.Log("Joueur téléporté au point d'apparition après une chute.");
    }

    public void TakeDamage(float damageAmount)
    {
        if (isDead) return;

        // Appliquer les dégâts
        currentHealth -= damageAmount;
        lastDamageTime = Time.time;
        
        // Rapporter à la télémétrie PDDA
        GameplayTelemetryCollector.ReportDamageTaken(damageAmount);

        // Déclencher l'événement UI
        OnHealthChanged?.Invoke(currentHealth, maxHealth);

        Debug.Log($"Player hit! HP: {currentHealth:F1}/{maxHealth}");

        // Vérifier la mort
        if (currentHealth <= 0)
        {
            Die();
        }
    }

    private void Die()
    {
        isDead = true;
        currentHealth = 0;
        OnHealthChanged?.Invoke(currentHealth, maxHealth);

        Debug.Log("Player Died!");
        
        // Mettre à jour le statut de télémétrie
        GameplayTelemetryCollector.ReportPlayerAlive(false);

        // Notifier le GameManager de gérer le flux d'événements
        GameManager gm = FindFirstObjectByType<GameManager>();
        if (gm != null)
        {
            gm.PlayerDied();
        }
        else
        {
            Debug.LogWarning("PlayerHealth: No GameManager found to handle death state.");
        }

        // Désactiver le mouvement et l'arme après la mort
        PlayerController pc = GetComponent<PlayerController>();
        if (pc != null) pc.enabled = false;
        
        WeaponController wc = GetComponentInChildren<WeaponController>();
        if (wc != null) wc.enabled = false;
    }
}
