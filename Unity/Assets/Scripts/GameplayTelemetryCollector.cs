using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Collecteur de télémétrie de gameplay (Singleton MonoBehaviour).
/// Accumule les événements de jeu (tirs, dégâts, éliminations) sur une
/// fenêtre glissante configurable et fournit des instantanés agrégés
/// au client API PDDA.
/// </summary>
public class GameplayTelemetryCollector : MonoBehaviour
{
    public static GameplayTelemetryCollector Instance { get; private set; }

    [Header("Fenêtre de décision")]
    [SerializeField] private float decisionWindowSeconds = 5f;

    // Compteurs accumulés pendant la fenêtre courante
    private int shotsFired;
    private int shotsHit;
    private float damageTaken;
    private float aliveSecondsInWindow;
    private bool playerAlive = true;
    private readonly List<float> ttkSamples = new List<float>();
    
    // --- Compteurs cumulatifs de session (STATIQUES - NE SE RÉINITIALISENT PAS À LA MORT) ---
    private static int sessionShotsFired = 0;
    private static int sessionShotsHit = 0;
    private static float sessionDamageTaken = 0f;
    private static int sessionKills = 0;
    private static float sessionTtkSum = 0f;
    private static float totalSurvivalTime = 0f;

    // Valeurs de repli pour maintenir la stabilité du signal
    // lorsqu'une fenêtre contient peu d'événements.
    // lastTtk = 2.5f place la composante TTK dans la zone neutre
    // du calcul de stress (2.5/3.0 ≈ 0.83 → contribution modérée).
    private float lastAccuracy = 0.5f;
    private float lastTtk = 2.5f;

    /// <summary>Durée de la fenêtre de décision en secondes.</summary>
    public float DecisionWindowSeconds => decisionWindowSeconds;

    // --- Propriétés en lecture seule pour l'overlay de débogage ---
    // Ces propriétés permettent de lire l'état courant de la fenêtre
    // sans la consommer (contrairement à ConsumeWindowSnapshot).

    /// <summary>Précision courante du joueur [0, 1].</summary>
    public float CurrentAccuracy =>
        shotsFired > 0 ? Mathf.Clamp01((float)shotsHit / shotsFired) : lastAccuracy;

    /// <summary>Total des dégâts subis dans la fenêtre courante.</summary>
    public float CurrentDamageTaken => damageTaken;

    /// <summary>TTK moyen courant (secondes).</summary>
    public float CurrentTimeToKill =>
        ttkSamples.Count > 0 ? Average(ttkSamples) : lastTtk;

    /// <summary>Durée de survie dans la fenêtre courante (secondes).</summary>
    public float CurrentSurvivalTime => aliveSecondsInWindow;

    /// <summary>Temps de survie total depuis la dernière réapparition.</summary>
    public float TotalSurvivalTime => totalSurvivalTime;

    // --- Propriétés cumulatives de session ---

    /// <summary>Précision cumulée de la session entière [0, 1].</summary>
    public float SessionAccuracy =>
        sessionShotsFired > 0 ? (float)sessionShotsHit / sessionShotsFired : 0.5f;

    /// <summary>Total des dégâts subis durant la session.</summary>
    public float SessionDamageTaken => sessionDamageTaken;

    /// <summary>TTK moyen cumulé de la session (secondes).</summary>
    public float SessionAvgTtk =>
        sessionKills > 0 ? sessionTtkSum / sessionKills : 2.5f;

    /// <summary>Nombre total d'éliminations dans la session.</summary>
    public int SessionKills => sessionKills;

    /// <summary>Nombre total de tirs effectués dans la session.</summary>
    public int SessionShotsFired => sessionShotsFired;

    /// <summary>Nombre total de tirs réussis dans la session.</summary>
    public int SessionShotsHit => sessionShotsHit;

    /// <summary>Score cumulé de la session (100 points par ennemi éliminé).</summary>
    public int SessionScore => sessionKills * 100;

    private void Awake()
    {
        // Patron Singleton : conserver la dernière instance créée
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning(
                "GameplayTelemetryCollector : Instances multiples détectées. "
                + "Conservation de la plus récente.");
        }

        Instance = this;
    }

    private void OnDestroy()
    {
        // Libérer la référence statique si c'est cette instance
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        // Accumuler le temps de survie tant que le joueur est en vie
        if (playerAlive)
        {
            aliveSecondsInWindow += Time.deltaTime;
            totalSurvivalTime += Time.deltaTime;
        }
    }

    // --- Méthodes d'enregistrement d'événements (instance) ---

    /// <summary>Enregistrer un tir effectué.</summary>
    public void RegisterShotFired()
    {
        shotsFired++;
        sessionShotsFired++;
    }

    /// <summary>Enregistrer un tir ayant touché un ennemi.</summary>
    public void RegisterShotHit()
    {
        // shotsHit ne peut pas dépasser shotsFired (race-condition défensive)
        if (shotsHit < shotsFired) { shotsHit++; sessionShotsHit++; }
    }

    /// <summary>Enregistrer des dégâts subis par le joueur.</summary>
    /// <param name="amount">Montant des dégâts (points de vie).</param>
    public void RegisterDamageTaken(float amount)
    {
        float clamped = Mathf.Max(0f, amount);
        damageTaken += clamped;
        sessionDamageTaken += clamped;
        if (clamped > 0f) DamageVignetteEffect.Flash();
    }

    /// <summary>Enregistrer l'élimination d'un ennemi avec son TTK.</summary>
    /// <param name="timeToKillSeconds">Durée écoulée depuis l'apparition (s).</param>
    public void RegisterEnemyKilled(float timeToKillSeconds)
    {
        if (timeToKillSeconds >= 0f)
        {
            ttkSamples.Add(timeToKillSeconds);
            sessionKills++;
            sessionTtkSum += timeToKillSeconds;
        }
    }

    /// <summary>
    /// Mettre à jour le statut de vie du joueur.
    /// Lors de la mort, les compteurs de la fenêtre sont réinitialisés
    /// immédiatement afin d'éviter que des données résiduelles ne
    /// créent une « fenêtre fantôme » faussant le calcul de stress.
    /// </summary>
    public void SetPlayerAlive(bool isAlive)
    {
        playerAlive = isAlive;

        // Réinitialiser les compteurs à la mort pour éviter
        // les fenêtres fantômes contenant des données résiduelles
        if (!isAlive)
        {
            ResetWindowCounters();
        }
    }

    // --- Points d'accès statiques (façade pour les appels externes) ---

    /// <summary>Rapporter un tir effectué (accès statique).</summary>
    public static void ReportShotFired()
    {
        if (Instance != null) Instance.RegisterShotFired();
    }

    /// <summary>Rapporter un tir réussi (accès statique).</summary>
    public static void ReportShotHit()
    {
        if (Instance != null) Instance.RegisterShotHit();
    }

    /// <summary>Rapporter des dégâts subis (accès statique).</summary>
    public static void ReportDamageTaken(float amount)
    {
        if (Instance != null) Instance.RegisterDamageTaken(amount);
    }

    /// <summary>Rapporter une élimination ennemie (accès statique).</summary>
    public static void ReportEnemyKilled(float timeToKillSeconds)
    {
        if (Instance != null) Instance.RegisterEnemyKilled(timeToKillSeconds);
    }

    /// <summary>Mettre à jour le statut de vie (accès statique).</summary>
    public static void ReportPlayerAlive(bool isAlive)
    {
        if (Instance != null) Instance.SetPlayerAlive(isAlive);
    }

    // --- Production de l'instantané agrégé ---

    /// <summary>
    /// Consomme la fenêtre courante et retourne un instantané agrégé.
    /// Les compteurs internes sont réinitialisés après l'appel.
    /// Des valeurs de repli sont utilisées si les données sont insuffisantes.
    /// </summary>
    /// <returns>Instantané de la fenêtre de télémétrie.</returns>
    public TelemetryWindowSnapshot ConsumeWindowSnapshot()
    {
        // Calculer la précision avec repli si aucun tir n'a été effectué
        float accuracy = shotsFired > 0
            ? (float)shotsHit / shotsFired : lastAccuracy;

        // Calculer le TTK moyen avec repli si aucune élimination
        float avgTtk = ttkSamples.Count > 0
            ? Average(ttkSamples) : lastTtk;

        TelemetryWindowSnapshot snapshot = new TelemetryWindowSnapshot
        {
            accuracy = Mathf.Clamp01(accuracy),
            damageTaken = Mathf.Max(0f, damageTaken),
            timeToKill = Mathf.Max(0f, avgTtk),
            survivalTime = Mathf.Clamp(
                aliveSecondsInWindow, 0f, decisionWindowSeconds)
        };

        // Mémoriser les dernières valeurs pour le repli
        lastAccuracy = snapshot.accuracy;
        lastTtk = snapshot.timeToKill;

        ResetWindowCounters();
        return snapshot;
    }

    /// <summary>Réinitialiser tous les compteurs de la fenêtre.</summary>
    private void ResetWindowCounters()
    {
        shotsFired = 0;
        shotsHit = 0;
        damageTaken = 0f;
        aliveSecondsInWindow = 0f;
        ttkSamples.Clear();
    }

    /// <summary>Calculer la moyenne d'une liste de flottants.</summary>
    private static float Average(List<float> values)
    {
        if (values.Count == 0) return 0f;

        float total = 0f;
        for (int i = 0; i < values.Count; i++)
        {
            total += values[i];
        }

        return total / values.Count;
    }
}

/// <summary>
/// Structure sérialisable contenant les métriques agrégées
/// d'une fenêtre de télémétrie PDDA.
/// </summary>
[System.Serializable]
public struct TelemetryWindowSnapshot
{
    /// <summary>Ratio tirs réussis / tirs effectués [0, 1].</summary>
    public float accuracy;

    /// <summary>Total des dégâts subis (points de vie).</summary>
    public float damageTaken;

    /// <summary>Temps moyen d'élimination (secondes).</summary>
    public float timeToKill;

    /// <summary>Durée de survie sur la fenêtre (secondes).</summary>
    public float survivalTime;
}
