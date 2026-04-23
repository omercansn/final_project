using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Affichage en temps réel de l'état du système PDDA sur l'écran de jeu.
/// Montre le contrôleur actif, les métriques de télémétrie, le score de stress
/// et les paramètres de difficulté courants dans un panneau semi-transparent.
/// Activer/désactiver avec la touche F1.
/// </summary>
public class PddaDebugOverlay : MonoBehaviour
{
    [Header("Activation")]
    [SerializeField] private bool showOnStart = true;

    [Header("Références")]
    [SerializeField] private SpawnSettingsApplier spawnSettings;
    [SerializeField] private GameplayTelemetryCollector telemetryCollector;
    [SerializeField] private PlayerHealth playerHealth;

    [Header("Style")]
    [SerializeField] private int fontSize = 14;
    [SerializeField] private Color panelColor = new Color(0f, 0f, 0f, 0.75f);
    [SerializeField] private Color textColor = new Color(0f, 1f, 0.6f, 1f);
    [SerializeField] private Color warningColor = new Color(1f, 0.4f, 0.2f, 1f);
    [SerializeField] private Color safeColor = new Color(0.3f, 0.9f, 0.4f, 1f);

    private bool isVisible;
    private GUIStyle labelStyle;
    private GUIStyle headerStyle;
    private Texture2D bgTexture;

    private void Awake()
    {
        isVisible = showOnStart;

        // Créer la texture de fond semi-transparente
        bgTexture = new Texture2D(1, 1);
        bgTexture.SetPixel(0, 0, panelColor);
        bgTexture.Apply();
    }

    private void Update()
    {
        // Basculer la visibilité avec F1
        if (Keyboard.current != null && Keyboard.current.f1Key.wasPressedThisFrame)
        {
            isVisible = !isVisible;
        }
    }

    private void OnGUI()
    {
        if (!isVisible) return;

        // Initialiser les styles (une seule fois)
        if (labelStyle == null)
        {
            labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = fontSize,
                richText = true,
                wordWrap = false
            };
            labelStyle.normal.textColor = textColor;

            headerStyle = new GUIStyle(labelStyle)
            {
                fontSize = fontSize + 2,
                fontStyle = FontStyle.Bold
            };
        }

        // --- Calculer les valeurs ---
        float accuracy = 0f, damageTaken = 0f, ttk = 0f, survivalTime = 0f, totalSurvival = 0f;
        if (telemetryCollector != null)
        {
            // Lire l'instantané courant sans le consommer
            accuracy = telemetryCollector.CurrentAccuracy;
            damageTaken = telemetryCollector.CurrentDamageTaken;
            ttk = telemetryCollector.CurrentTimeToKill;
            survivalTime = telemetryCollector.CurrentSurvivalTime;
            totalSurvival = telemetryCollector.TotalSurvivalTime;
        }

        float spawnInterval = 2f, maxEnemies = 6, activeSpawns = 3;
        if (spawnSettings != null)
        {
            spawnInterval = spawnSettings.SpawnInterval;
            maxEnemies = spawnSettings.MaxActiveEnemies;
            activeSpawns = spawnSettings.ActiveSpawnPoints;
        }

        float hp = 100f;
        if (playerHealth != null)
        {
            hp = playerHealth.CurrentHealth;
        }

        // Calculer le score de stress sigma
        float sigma = 0.45f * Mathf.Min(1f, damageTaken / 50f)
                     + 0.30f * Mathf.Min(1f, ttk / 8f)
                     + 0.25f * Mathf.Max(0f, 1f - accuracy);

        // Déterminer la zone de stress
        string zone;
        Color zoneColor;
        if (sigma > 0.80f)      { zone = "CRITIQUE";  zoneColor = warningColor; }
        else if (sigma > 0.65f) { zone = "ELEVE";     zoneColor = warningColor; }
        else if (sigma < 0.35f) { zone = "FAIBLE";    zoneColor = safeColor; }
        else                    { zone = "NEUTRE";    zoneColor = textColor; }

        // --- Dessiner le panneau ---
        float panelWidth = 340f; // Genisletildi
        float panelHeight = 200f;
        float x = Screen.width - panelWidth - 10f;
        float y = 10f;

        // Fond semi-transparent
        GUI.DrawTexture(new Rect(x, y, panelWidth, panelHeight), bgTexture);

        float lineHeight = fontSize + 6;
        float cx = x + 10f;
        float cy = y + 8f;

        // Titre
        GUI.Label(new Rect(cx, cy, panelWidth, lineHeight),
            "<b>PDDA Debug Overlay</b>  <size=11>(F1: toggle)</size>", headerStyle);
        cy += lineHeight + 4;

        // Ligne de séparation visuelle
        GUI.Label(new Rect(cx, cy, panelWidth, lineHeight),
            "-------------------------------", labelStyle);
        cy += lineHeight;

        // Métriques de télémétrie
        GUI.Label(new Rect(cx, cy, panelWidth, lineHeight),
            $"Accuracy: {accuracy:F2}   Damage: {damageTaken:F0}   HP: {hp:F0}", labelStyle);
        cy += lineHeight;

        GUI.Label(new Rect(cx, cy, panelWidth, lineHeight),
            $"TTK: {ttk:F1}s   Win. Surv: {survivalTime:F1}s   Total Surv: {totalSurvival:F1}s", labelStyle);
        cy += lineHeight + 4;

        // Score de stress avec couleur
        Color oldColor = labelStyle.normal.textColor;
        labelStyle.normal.textColor = zoneColor;
        GUI.Label(new Rect(cx, cy, panelWidth, lineHeight),
            $"Stress (sigma): {sigma:F3}  [{zone}]", labelStyle);
        labelStyle.normal.textColor = oldColor;
        cy += lineHeight + 4;

        // Paramètres de difficulté
        GUI.Label(new Rect(cx, cy, panelWidth, lineHeight),
            "-------------------------------", labelStyle);
        cy += lineHeight;

        GUI.Label(new Rect(cx, cy, panelWidth, lineHeight),
            $"Spawn: {spawnInterval:F1}s   Enemies: {maxEnemies}   Fronts: {activeSpawns}", labelStyle);
        cy += lineHeight;
    }

    private void OnDestroy()
    {
        if (bgTexture != null)
            Destroy(bgTexture);
    }
}
