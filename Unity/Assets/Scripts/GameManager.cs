using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;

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
        // Initialiser le chronomètre de survie
        sessionStartTime = Time.time;
        isGameOver = false;

        // Recherche automatique des dépendances si non assignées dans l'inspecteur
        if (cameraState == null)
            cameraState = FindFirstObjectByType<CameraStateController>();
        
        if (spawnManager == null)
            spawnManager = FindFirstObjectByType<EnemySpawnManager>();
    }

    private void Update()
    {
        if (!isGameOver)
        {
            // Mettre à jour le temps de survie tant que la partie est active
            survivalTime = Time.time - sessionStartTime;
        }
        else
        {
            // Attendre l'appui sur Espace ou Entrée pour redémarrer (New Input System)
            bool restartPressed = Keyboard.current != null && 
                                 (Keyboard.current.spaceKey.wasPressedThisFrame || 
                                  Keyboard.current.enterKey.wasPressedThisFrame);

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

        // Déverrouiller le curseur pour permettre d'éventuels boutons UI
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        Debug.Log($"SESSION TERMINÉE. Temps de survie total : {survivalTime:F2} secondes.");
        Debug.Log("Appuyez sur [ESPACE] ou [ENTRÉE] pour redémarrer.");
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
