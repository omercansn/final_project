using UnityEngine;
using System.Collections;

public class PlayerHealth : MonoBehaviour
{
    [Header("Settings")]
    public float maxHealth = 100f;
    [SerializeField] private float currentHealth;
    
    [Header("Effects")]
    public float healRate = 2f; // Passive heal per second if not taken damage recently
    public float healDelay = 5f; // Seconds before passive heal starts

    private float lastDamageTime;
    private bool isDead = false;

    // Optional event for UI updates
    public event System.Action<float, float> OnHealthChanged;

    void Start()
    {
        currentHealth = maxHealth;
        // Ensure player alive status in telemetry at start
        GameplayTelemetryCollector.ReportPlayerAlive(true);
    }

    void Update()
    {
        if (isDead) return;

        // Passive heal logic
        if (Time.time - lastDamageTime > healDelay && currentHealth < maxHealth)
        {
            currentHealth += healRate * Time.deltaTime;
            currentHealth = Mathf.Min(currentHealth, maxHealth);
            OnHealthChanged?.Invoke(currentHealth, maxHealth);
        }
    }

    public void TakeDamage(float damageAmount)
    {
        if (isDead) return;

        // Apply damage
        currentHealth -= damageAmount;
        lastDamageTime = Time.time;
        
        // Report to PDDA Telemetry
        GameplayTelemetryCollector.ReportDamageTaken(damageAmount);

        // Trigger UI event if anyone is listening
        OnHealthChanged?.Invoke(currentHealth, maxHealth);

        Debug.Log($"Player hit! HP: {currentHealth:F1}/{maxHealth}");

        // Check for death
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
        
        // Update telemetry status
        GameplayTelemetryCollector.ReportPlayerAlive(false);

        // Notify GameManager to handle flow (switch to death camera, show UI, etc.)
        GameManager gm = FindFirstObjectByType<GameManager>();
        if (gm != null)
        {
            gm.PlayerDied();
        }
        else
        {
            Debug.LogWarning("PlayerHealth: No GameManager found to handle death state.");
        }

        // Disable movement and weapon to prevent actions while dead
        PlayerController pc = GetComponent<PlayerController>();
        if (pc != null) pc.enabled = false;
        
        WeaponController wc = GetComponentInChildren<WeaponController>();
        if (wc != null) wc.enabled = false;
    }
}
