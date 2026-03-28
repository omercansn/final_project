using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;

public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    [Header("Game State")]
    public float sessionStartTime;
    public float survivalTime;
    public bool isGameOver = false;

    [Header("References")]
    public CameraStateController cameraState;
    public EnemySpawnManager spawnManager;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this.gameObject);
            return;
        }

        Instance = this;
    }

    private void Start()
    {
        sessionStartTime = Time.time;
        isGameOver = false;

        if (cameraState == null)
            cameraState = FindFirstObjectByType<CameraStateController>();
        
        if (spawnManager == null)
            spawnManager = FindFirstObjectByType<EnemySpawnManager>();
    }

    private void Update()
    {
        if (!isGameOver)
        {
            survivalTime = Time.time - sessionStartTime;
        }
        else
        {
            // Use New Input System for restarting: wait for Space or Enter
            bool restartPressed = Keyboard.current != null && 
                                 (Keyboard.current.spaceKey.wasPressedThisFrame || 
                                  Keyboard.current.enterKey.wasPressedThisFrame);

            if (restartPressed)
            {
                RestartSession();
            }
        }
    }

    public void PlayerDied()
    {
        if (isGameOver) return; // Prevent double firing
        
        isGameOver = true;
        
        // Stop spawning enemies
        if (spawnManager != null)
        {
            spawnManager.StopSpawning();
        }

        // Switch to death camera
        if (cameraState != null)
        {
            cameraState.SetDeathCamera();
        }

        // Unlock cursor so player can potentially click UI buttons if added later
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        Debug.Log($"SESSION OVER. Total Survival Time: {survivalTime:F2} seconds.");
        Debug.Log("Press [SPACE] or [ENTER] to restart.");
    }

    private void RestartSession()
    {
        Debug.Log("Restarting session...");
        
        // Reload current active scene
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }
}
