using UnityEngine;

/// <summary>
/// Outil de débogage pour simuler manuellement des événements de télémétrie.
/// Permet de tester la boucle PDDA sans gameplay réel en injectant
/// des événements via les touches du clavier.
/// À désactiver ou retirer en production.
/// </summary>
public class TelemetryDebugInput : MonoBehaviour
{
    [Header("Valeurs des événements de débogage")]
    [SerializeField] private float debugDamageAmount = 10f;
    [SerializeField] private Vector2 debugTtkRange = new Vector2(1.0f, 2.8f);

    [Header("Raccourcis clavier")]
    [SerializeField] private KeyCode shotHitKey = KeyCode.H;       // Tir réussi
    [SerializeField] private KeyCode damageTakenKey = KeyCode.J;   // Dégâts subis
    [SerializeField] private KeyCode enemyKilledKey = KeyCode.K;   // Ennemi éliminé
    [SerializeField] private KeyCode toggleAliveKey = KeyCode.L;   // Basculer vie/mort

    private bool playerAlive = true;

    private void Update()
    {
        // Clic gauche → simuler un tir effectué
        if (Input.GetMouseButtonDown(0))
        {
            GameplayTelemetryCollector.ReportShotFired();
        }

        // H → simuler un tir réussi
        if (Input.GetKeyDown(shotHitKey))
        {
            GameplayTelemetryCollector.ReportShotHit();
        }

        // J → simuler des dégâts subis
        if (Input.GetKeyDown(damageTakenKey))
        {
            GameplayTelemetryCollector.ReportDamageTaken(debugDamageAmount);
        }

        // K → simuler l'élimination d'un ennemi (TTK aléatoire)
        if (Input.GetKeyDown(enemyKilledKey))
        {
            float ttk = Random.Range(debugTtkRange.x, debugTtkRange.y);
            GameplayTelemetryCollector.ReportEnemyKilled(ttk);
        }

        // L → basculer le statut de vie du joueur
        if (Input.GetKeyDown(toggleAliveKey))
        {
            playerAlive = !playerAlive;
            GameplayTelemetryCollector.ReportPlayerAlive(playerAlive);
        }
    }
}
