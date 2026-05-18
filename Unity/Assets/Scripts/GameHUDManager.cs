using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Gestionnaire central de l'interface utilisateur (HUD).
/// Orchestre les différents sous-composants modulaires du HUD.
/// </summary>
public class GameHUDManager : MonoBehaviour
{
    [Header("Références")]
    [SerializeField] private PlayerHealth playerHealth;
    [SerializeField] private GameplayTelemetryCollector telemetryCollector;
    [SerializeField] private SpawnSettingsApplier spawnSettings;

    [Header("Thème visuel")]
    [SerializeField] private Color accentColor = new Color(0f, 0.85f, 0.65f, 1f);   
    [SerializeField] private Color dangerColor = new Color(1f, 0.25f, 0.2f, 1f);     
    [SerializeField] private Color warningColor = new Color(1f, 0.75f, 0.1f, 1f);    
    [SerializeField] private Color panelBgColor = new Color(0.02f, 0.02f, 0.06f, 0.80f); 

    private Canvas mainCanvas;

    private void Start()
    {
        if (playerHealth == null)
            playerHealth = FindFirstObjectByType<PlayerHealth>();
        if (telemetryCollector == null)
            telemetryCollector = FindFirstObjectByType<GameplayTelemetryCollector>();
        if (spawnSettings == null)
            spawnSettings = FindFirstObjectByType<SpawnSettingsApplier>();

        BuildHUD();
    }

    private void BuildHUD()
    {
        GameObject canvasObj = new GameObject("HUD_Canvas");
        canvasObj.transform.SetParent(transform);
        mainCanvas = canvasObj.AddComponent<Canvas>();
        mainCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        mainCanvas.sortingOrder = 100;
        
        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        canvasObj.AddComponent<GraphicRaycaster>();

        // Attacher les composants modulaires
        gameObject.AddComponent<HUDCrosshair>().Initialize(
            mainCanvas.transform,
            accentColor
        );
        gameObject.AddComponent<HUDHealthBar>().Initialize(
            mainCanvas.transform,
            playerHealth,
            accentColor,
            warningColor,
            dangerColor
        );
        gameObject.AddComponent<HUDSurvivalTimer>().Initialize(
            mainCanvas.transform,
            accentColor,
            panelBgColor
        );
        gameObject.AddComponent<HUDPddaPanel>().Initialize(
            mainCanvas.transform,
            telemetryCollector,
            spawnSettings,
            accentColor,
            dangerColor,
            warningColor,
            panelBgColor
        );
        gameObject.AddComponent<HUDDeathScreen>().Initialize(
            mainCanvas.transform,
            dangerColor,
            accentColor
        );
        gameObject.AddComponent<HUDQuitButton>().Initialize(
            mainCanvas.transform,
            panelBgColor
        );
        gameObject.AddComponent<HUDLivesDisplay>().Initialize(
            mainCanvas.transform
        );

        // Indicateurs de direction des ennemis
        if (gameObject.GetComponent<EnemyDirectionIndicator>() == null)
            gameObject.AddComponent<EnemyDirectionIndicator>();
    }
}
