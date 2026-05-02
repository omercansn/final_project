using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

public class InGameMenuManager : MonoBehaviour
{
    private static InGameMenuManager instance;

    private GameObject pausePanel;
    private bool isPaused = false;

    // PlayerInput référence pour éviter l'erreur "could not pause pControl"
    // quand Time.timeScale passe à 0 (Unity Input System tente de pauser
    // automatiquement, ce qui peut échouer si l'action map n'est pas résolue).
    private PlayerInput playerInput;

    // Webcam components
    private RawImage webcamDisplay;
    private Text webcamErrorText;
    private WebCamTexture webcamTexture;
    private bool isWebcamActive = false;

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(this.gameObject);
            return;
        }
        instance = this;
        DontDestroyOnLoad(this.gameObject);
    }

    private void Start()
    {
        EnsureEventSystem();
        CreatePauseMenuUI();
        // Trouvé après la création de l'UI pour ne pas bloquer l'initialisation
        playerInput = FindFirstObjectByType<PlayerInput>();
    }

    private void EnsureEventSystem()
    {
        if (FindFirstObjectByType<EventSystem>() == null)
        {
            GameObject esObj = new GameObject("EventSystem");
            esObj.AddComponent<EventSystem>();
            esObj.AddComponent<InputSystemUIInputModule>();
            esObj.transform.SetParent(this.transform);
        }
    }

    private void Update()
    {
        // Don't trigger if game over
        if (GameManager.Instance != null && GameManager.Instance.isGameOver)
            return;

        bool escapePressed = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
        if (escapePressed)
        {
            TogglePause();
        }
    }

    public void TogglePause()
    {
        isPaused = !isPaused;
        pausePanel.SetActive(isPaused);

        if (isPaused)
        {
            // ResetHaptics supprime l'erreur "could not pause pControl" :
            // Unity Input System essaie de pauser les haptics du device lors du
            // passage à timeScale=0, et échoue si aucun device n'est connecté.
            InputSystem.ResetHaptics();
            if (playerInput != null) playerInput.DeactivateInput();
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else
        {
            Time.timeScale = 1f;
            if (playerInput != null) playerInput.ActivateInput();
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void ToggleWebcam()
    {
        isWebcamActive = !isWebcamActive;
        webcamDisplay.gameObject.SetActive(isWebcamActive);
        if (webcamErrorText != null) webcamErrorText.text = "";

        if (isWebcamActive)
        {
            if (WebCamTexture.devices.Length == 0)
            {
                ShowWebcamError("Aucune caméra détectée.");
                isWebcamActive = false;
                webcamDisplay.gameObject.SetActive(false);
                return;
            }
            try
            {
                if (webcamTexture == null)
                {
                    webcamTexture = new WebCamTexture(WebCamTexture.devices[0].name, 320, 240, 30);
                    webcamDisplay.texture = webcamTexture;
                }
                webcamTexture.Play();
                StartCoroutine(WaitForWebcamReady());
            }
            catch (System.Exception ex)
            {
                ShowWebcamError($"Erreur caméra : {ex.Message}");
                isWebcamActive = false;
                webcamDisplay.gameObject.SetActive(false);
                webcamTexture = null;
            }
        }
        else
        {
            if (webcamTexture != null)
            {
                webcamTexture.Stop();
                Destroy(webcamTexture);
                webcamTexture = null;
            }
        }
    }

    private IEnumerator WaitForWebcamReady()
    {
        // WebCamTexture.width/height reste 16x16 tant que le device n'a pas démarré.
        // On attend jusqu'à 3 secondes que la résolution soit correcte.
        float timeout = 3f;
        float elapsed = 0f;
        while (elapsed < timeout)
        {
            if (webcamTexture != null && webcamTexture.width > 16)
            {
                // Texture prête : corriger l'orientation si besoin
                webcamDisplay.uvRect = webcamTexture.videoVerticallyMirrored
                    ? new UnityEngine.Rect(0, 1, 1, -1)
                    : new UnityEngine.Rect(0, 0, 1, 1);
                yield break;
            }
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }
        ShowWebcamError("Caméra non prête (timeout 3s).");
    }

    private void ShowWebcamError(string message)
    {
        if (webcamErrorText != null) webcamErrorText.text = message;
        Debug.LogWarning($"[InGameMenu] Webcam : {message}");
    }

    private void CreatePauseMenuUI()
    {
        // 1. Create Canvas
        GameObject canvasObj = new GameObject("InGameMenuCanvas");
        canvasObj.transform.SetParent(this.transform);
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        canvasObj.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        canvasObj.AddComponent<GraphicRaycaster>();

        // 2. Create Pause Panel
        pausePanel = new GameObject("PausePanel");
        pausePanel.transform.SetParent(canvasObj.transform, false);
        RectTransform panelRt = pausePanel.AddComponent<RectTransform>();
        panelRt.anchorMin = Vector2.zero;
        panelRt.anchorMax = Vector2.one;
        panelRt.offsetMin = Vector2.zero;
        panelRt.offsetMax = Vector2.zero;
        Image panelBg = pausePanel.AddComponent<Image>();
        panelBg.color = new Color(0f, 0f, 0f, 0.8f);

        // 3. Create Title
        GameObject titleObj = new GameObject("TitleText");
        titleObj.transform.SetParent(pausePanel.transform, false);
        Text titleText = titleObj.AddComponent<Text>();
        titleText.text = "PAUSED";
        titleText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        titleText.fontSize = 48;
        titleText.alignment = TextAnchor.MiddleCenter;
        titleText.color = Color.white;
        RectTransform titleRt = titleObj.GetComponent<RectTransform>();
        titleRt.anchoredPosition = new Vector2(0, 150);
        titleRt.sizeDelta = new Vector2(300, 60);

        // 4. Create Resume Button
        GameObject resumeBtnObj = CreateButton("ResumeButton", "Resume Game", pausePanel.transform, new Vector2(0, 50));
        resumeBtnObj.GetComponent<Button>().onClick.AddListener(TogglePause);

        // 5. Create Camera Toggle Button
        GameObject camBtnObj = CreateButton("CamToggleButton", "Toggle Camera View", pausePanel.transform, new Vector2(0, -20));
        camBtnObj.GetComponent<Button>().onClick.AddListener(ToggleWebcam);

        // 6. Create Quit Button
        GameObject quitBtnObj = CreateButton("QuitButton", "Back to Main Menu", pausePanel.transform, new Vector2(0, -90));
        quitBtnObj.GetComponent<Button>().onClick.AddListener(() => {
            Time.timeScale = 1f;
            if (webcamTexture != null) { webcamTexture.Stop(); Destroy(webcamTexture); }
            SceneManager.LoadScene(0); // Assuming 0 is Main Menu
        });

        // 7. Create Webcam Display Frame
        GameObject webcamObj = new GameObject("WebcamDisplay");
        webcamObj.transform.SetParent(canvasObj.transform, false);
        webcamDisplay = webcamObj.AddComponent<RawImage>();
        RectTransform camRt = webcamObj.GetComponent<RectTransform>();
        camRt.anchorMin = new Vector2(0, 1);
        camRt.anchorMax = new Vector2(0, 1);
        camRt.pivot = new Vector2(0, 1);
        camRt.anchoredPosition = new Vector2(20, -20);
        camRt.sizeDelta = new Vector2(320, 240); // 4:3 aspect ratio
        webcamDisplay.gameObject.SetActive(false); // Hide by default

        // Outline for webcam
        Outline outline = webcamObj.AddComponent<Outline>();
        outline.effectColor = Color.white;
        outline.effectDistance = new Vector2(2, 2);

        Text camLabel = new GameObject("CamLabel").AddComponent<Text>();
        camLabel.transform.SetParent(webcamObj.transform, false);
        camLabel.text = "Live Affect Analysis";
        camLabel.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        camLabel.alignment = TextAnchor.MiddleCenter;
        camLabel.color = Color.green;
        RectTransform lbRt = camLabel.GetComponent<RectTransform>();
        lbRt.anchorMin = new Vector2(0, 1);
        lbRt.anchorMax = new Vector2(1, 1);
        lbRt.pivot = new Vector2(0.5f, 0f);
        lbRt.anchoredPosition = new Vector2(0, 5);
        lbRt.sizeDelta = new Vector2(0, 30);

        // Label d'erreur caméra
        webcamErrorText = new GameObject("CamError").AddComponent<Text>();
        webcamErrorText.transform.SetParent(canvasObj.transform, false);
        webcamErrorText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        webcamErrorText.fontSize = 14;
        webcamErrorText.color = Color.red;
        webcamErrorText.alignment = TextAnchor.UpperLeft;
        RectTransform errRt = webcamErrorText.GetComponent<RectTransform>();
        errRt.anchorMin = new Vector2(0, 0);
        errRt.anchorMax = new Vector2(0, 0);
        errRt.pivot = new Vector2(0, 0);
        errRt.anchoredPosition = new Vector2(20, 20);
        errRt.sizeDelta = new Vector2(400, 30);

        pausePanel.SetActive(false);
    }

    private GameObject CreateButton(string name, string text, Transform parent, Vector2 position)
    {
        GameObject btnObj = new GameObject(name);
        btnObj.transform.SetParent(parent, false);
        RectTransform rt = btnObj.AddComponent<RectTransform>();
        rt.anchoredPosition = position;
        rt.sizeDelta = new Vector2(250, 50);

        Image bg = btnObj.AddComponent<Image>();
        bg.color = new Color(0.2f, 0.2f, 0.2f, 1f);

        Button btn = btnObj.AddComponent<Button>();

        GameObject txtObj = new GameObject("Text");
        txtObj.transform.SetParent(btnObj.transform, false);
        Text txt = txtObj.AddComponent<Text>();
        txt.text = text;
        txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        txt.fontSize = 20;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.color = Color.white;

        RectTransform txtRt = txtObj.GetComponent<RectTransform>();
        txtRt.anchorMin = Vector2.zero;
        txtRt.anchorMax = Vector2.one;
        txtRt.offsetMin = Vector2.zero;
        txtRt.offsetMax = Vector2.zero;

        return btnObj;
    }
}
