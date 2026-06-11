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

    [Header("Vies")]
    public int maxLives = 4;
    // Statique : survit aux rechargements de scène (respawn) mais est
    // réinitialisé au démarrage d'une nouvelle session complète.
    private static int _livesRemaining = 3;
    private static bool _livesInitialized = false;
    public int LivesRemaining => _livesRemaining;
    public bool IsRespawning { get; private set; } = false;
    private const float RespawnDelay = 3f;
    private bool _tlxTriggered = false;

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
        // Éclairage visuel spécifique à la scène de calibration
        if (SceneManager.GetActiveScene().name == "CalibrationScene")
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(
                0.8f,
                0.8f,
                0.8f,
                1f
            ); // Éclairage blanc/gris vif
            Debug.Log("Kalibrasyon sahnesi: Çevre aydınlatması parlak yapıldı.");
        }
        // Initialiser le chronomètre de survie
        sessionStartTime = Time.time;
        isGameOver = false;

        // Ne réinitialiser les vies qu'au début d'une vraie nouvelle partie,
        // pas lors d'un rechargement de scène (respawn après mort).
        if (!_livesInitialized)
        {
            _livesRemaining = 3; // On commence toujours avec 3 vies, le max (4) est atteignable via pickup
            _livesInitialized = true;
        }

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
            // Calibration terminée après 60s : charger la scène de jeu principale.
            if (isCalibrating
                && survivalTime >= 60f
                && SceneManager.GetActiveScene().name == "CalibrationScene")
            {
                Debug.Log("Calibration bitmiştir. Ana oyuna geciliyor!");
                SceneManager.LoadScene("SampleScene");
            }
        }
        else if (!_tlxTriggered)
        {
            // Game Over définitif : attendre [ESPACE] ou [ENTRÉE] → ouvrir TLX
            bool confirmPressed = Keyboard.current != null
                && (Keyboard.current.spaceKey.wasPressedThisFrame
                    || Keyboard.current.enterKey.wasPressedThisFrame);

            if (confirmPressed)
            {
                _tlxTriggered = true;
                if (InGameMenuManager.Instance != null)
                    InGameMenuManager.Instance.ShowTlxThenQuitToMainMenu();
                else
                    ReturnToMainMenu();
            }
        }
    }

    /// <summary>
    /// Appelée par PlayerHealth lorsque le joueur meurt.
    /// Décrémente les vies restantes. Si des vies restent, relance le joueur
    /// après RespawnDelay secondes. Sinon, déclenche le Game Over définitif.
    /// </summary>
    public void PlayerDied()
    {
        if (isGameOver || IsRespawning) return;

        _livesRemaining--;
        Debug.Log($"[GameManager] Vie perdue. Vies restantes : {_livesRemaining}/{maxLives}");

        // Stopper la musique de jeu et jouer la musique de mort à chaque vie perdue
        AudioManager.Instance?.PlayDeathMusic();

        if (_livesRemaining <= 0)
        {
            TriggerGameOver();
        }
        else
        {
            // Respawn : afficher brièvement la caméra de mort puis relancer
            IsRespawning = true;
            if (cameraState != null) cameraState.SetDeathCamera();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            StartCoroutine(RespawnAfterDelay());
        }
    }

    private IEnumerator RespawnAfterDelay()
    {
        yield return new WaitForSeconds(RespawnDelay);
        IsRespawning = false;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    /// <summary>
    /// Fin de partie définitive (plus de vies). Notifie le serveur, attend
    /// l'input du joueur puis retourne au menu principal.
    /// </summary>
    private void TriggerGameOver()
    {
        isGameOver = true;

        if (spawnManager != null)
            spawnManager.StopSpawning();

        if (cameraState != null)
            cameraState.SetDeathCamera();

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        Debug.Log($"GAME OVER. Vies épuisées. Survie totale : {survivalTime:F2}s");
        Debug.Log("Appuyez sur [ESPACE] ou [ENTRÉE] pour retourner au menu.");

        StartCoroutine(NotifyEndSession());
    }

    /// <summary>POST /end_session — Python écrit ended_at dans SQLite.</summary>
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
    /// Retourne au menu principal après un Game Over (plus de vies).
    /// Réinitialise le flag de session pour que le prochain lancement
    /// soit traité comme un nouveau début (pas un restart).
    /// </summary>
    /// <summary>Ajoute une vie au compteur (limité à maxLives).</summary>
    public void AddLife()
    {
        if (_livesRemaining < maxLives)
            _livesRemaining++;
    }

    /// <summary>Réinitialise le compteur de vies pour la prochaine session complète.</summary>
    public static void ResetLivesForNewSession()
    {
        _livesInitialized = false;
    }

    private void ReturnToMainMenu()
    {
        Debug.Log("[GameManager] Retour au menu principal.");
        PddaApiClient.ResetSessionFlag();
        ResetLivesForNewSession();
        SceneManager.LoadScene("MainMenu");
    }
}
