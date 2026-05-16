using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;
using UnityEngine.Networking;

/// <summary>
/// Gestionnaire principal de la session de jeu.
/// Contrôle le cycle de vie d'une partie (démarrage, survie, mort, redémarrage)
/// et coordonne les sous-systèmes (caméra, apparition des ennemis).
/// </summary>
public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    [Header("État de la partie")]
    public float sessionStartTime;
    public float survivalTime;
    public bool isGameOver = false;
    public bool isCalibrating = false;

    [Header("Références")]
    public CameraStateController cameraState;
    public EnemySpawnManager spawnManager;

    private void Awake()
    {
        // Patron Singleton : détruire les doublons éventuels
        if (Instance != null && Instance != this)
        {
            Destroy(this.gameObject);
            return;
        }

        Instance = this;
    }

    private void Start()
    {
        // Kalibrasyon sahnesine özel görsel aydınlatma
        if (SceneManager.GetActiveScene().name == "CalibrationScene")
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(
                0.8f,
                0.8f,
                0.8f,
                1f
            ); // Parlak beyaz/gri aydınlatma
            Debug.Log("Kalibrasyon sahnesi: Çevre aydınlatması parlak yapıldı.");
        }
        // Initialiser le chronomètre de survie
        sessionStartTime = Time.time;
        isGameOver = false;

        // Recherche automatique des dépendances si non assignées dans l'inspecteur
        if (cameraState == null)
            cameraState = FindFirstObjectByType<CameraStateController>();
        
        if (spawnManager == null)
            spawnManager = FindFirstObjectByType<EnemySpawnManager>();

        // Créer le menu Pause et Webcam si non existant
        if (FindFirstObjectByType<InGameMenuManager>() == null)
        {
            GameObject menuManager = new GameObject("InGameMenuManager");
            menuManager.AddComponent<InGameMenuManager>();
        }

        // Créer l'effet de vignette de dégâts si non existant
        if (FindFirstObjectByType<DamageVignetteEffect>() == null)
        {
            GameObject vignetteObj = new GameObject("DamageVignetteEffect");
            vignetteObj.AddComponent<DamageVignetteEffect>();
        }
    }

    private void Update()
    {
        if (!isGameOver)
        {
            // Mettre à jour le temps de survie tant que la partie est active
            survivalTime = Time.time - sessionStartTime;
            // NEW: If we are in CalibrationScene and 60 seconds have passed, load the main game
            if (isCalibrating
                && survivalTime >= 60f
                && SceneManager.GetActiveScene().name == "CalibrationScene")
            {
                Debug.Log("Calibration bitmiştir. Ana oyuna geciliyor!");
                SceneManager.LoadScene("SampleScene");
            }
        }
        else
        {
            // Attendre l'appui sur Espace ou Entrée pour redémarrer (New Input System)
            bool restartPressed = Keyboard.current != null
                && (Keyboard.current.spaceKey.wasPressedThisFrame
                    || Keyboard.current.enterKey.wasPressedThisFrame);

            if (restartPressed)
            {
                RestartSession();
            }
        }
    }

    /// <summary>
    /// Appelée par PlayerHealth lorsque le joueur meurt.
    /// Arrête l'apparition, bascule la caméra et déverrouille le curseur.
    /// </summary>
    public void PlayerDied()
    {
        if (isGameOver) return; // Empêcher un double déclenchement
        
        isGameOver = true;
        
        // Arrêter l'apparition des ennemis
        if (spawnManager != null)
        {
            spawnManager.StopSpawning();
        }

        // Basculer vers la caméra de mort
        if (cameraState != null)
        {
            cameraState.SetDeathCamera();
        }

        // Adaptif müziği keser, loopsuz death müziğini çalar.
        AudioManager.Instance?.PlayDeathMusic();

        // Déverrouiller le curseur pour permettre d'éventuels boutons UI
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        Debug.Log($"SESSION TERMINÉE. Temps de survie total : {survivalTime:F2} secondes.");
        Debug.Log("Appuyez sur [ESPACE] ou [ENTRÉE] pour redémarrer.");

        // Notify Python so the session row gets ended_at populated.
        // NASA-TLX is intentionally NOT shown here — it appears only when the
        // player quits to MainMenu so it doesn't interrupt every death.
        StartCoroutine(NotifyEndSession());
    }

    /// <summary>HTTP POST /end_session so Python writes ended_at into SQLite.</summary>
    private static IEnumerator NotifyEndSession()
    {
        using UnityWebRequest req = new UnityWebRequest(
            PddaApiClient.ServerBaseUrl + "/end_session",
            "POST"
        );
        req.uploadHandler = new UploadHandlerRaw(new byte[0]);
        req.downloadHandler = new DownloadHandlerBuffer();
        req.SetRequestHeader("Content-Type", "application/json");
        req.SetRequestHeader(PddaApiClient.TokenHeader, PddaApiClient.SessionToken);
        yield return req.SendWebRequest();
    }

    public bool AreEnemiesAllowedToMove()
    {
        if (!isCalibrating) return true;
        
        // Phase 1 de calibration : 0-30s = immobiles.
        // Phase 2 : >30s = mobiles.
        if (survivalTime < 30f) return false;
        
        return true;
    }

    /// <summary>
    /// Recharge la scène active pour relancer une nouvelle session.
    /// Les paramètres PDDA sont conservés grâce aux variables statiques
    /// de SpawnSettingsApplier.
    /// </summary>
    private void RestartSession()
    {
        Debug.Log("Redémarrage de la session...");
        
        // Recharger la scène active
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }
}
