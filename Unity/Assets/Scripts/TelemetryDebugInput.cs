using UnityEngine;

public class TelemetryDebugInput : MonoBehaviour
{
    [Header("Debug Event Values")]
    [SerializeField] private float debugDamageAmount = 10f;
    [SerializeField] private Vector2 debugTtkRange = new Vector2(1.0f, 2.8f);

    [Header("Key Bindings")]
    [SerializeField] private KeyCode shotHitKey = KeyCode.H;
    [SerializeField] private KeyCode damageTakenKey = KeyCode.J;
    [SerializeField] private KeyCode enemyKilledKey = KeyCode.K;
    [SerializeField] private KeyCode toggleAliveKey = KeyCode.L;

    private bool playerAlive = true;

    private void Update()
    {
        if (Input.GetMouseButtonDown(0))
        {
            GameplayTelemetryCollector.ReportShotFired();
        }

        if (Input.GetKeyDown(shotHitKey))
        {
            GameplayTelemetryCollector.ReportShotHit();
        }

        if (Input.GetKeyDown(damageTakenKey))
        {
            GameplayTelemetryCollector.ReportDamageTaken(debugDamageAmount);
        }

        if (Input.GetKeyDown(enemyKilledKey))
        {
            float ttk = Random.Range(debugTtkRange.x, debugTtkRange.y);
            GameplayTelemetryCollector.ReportEnemyKilled(ttk);
        }

        if (Input.GetKeyDown(toggleAliveKey))
        {
            playerAlive = !playerAlive;
            GameplayTelemetryCollector.ReportPlayerAlive(playerAlive);
        }
    }
}
