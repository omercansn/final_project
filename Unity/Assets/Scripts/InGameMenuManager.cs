using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Networking;

public class InGameMenuManager : MonoBehaviour
{
    public static InGameMenuManager Instance { get; private set; }

    private GameObject pausePanel;
    private bool isPaused = false;

    // PlayerInput référence pour éviter l'erreur "could not pause pControl"
    // quand Time.timeScale passe à 0 (Unity Input System tente de pauser
    // automatiquement, ce qui peut échouer si l'action map n'est pas résolue).
    private PlayerInput playerInput;

    // Affichage webcam — alimenté par Python /webcam_frame, sans accès direct à la caméra
    private RawImage webcamDisplay;
    private Text webcamErrorText;
    private Texture2D webcamTex;
    private bool isWebcamActive = false;
    private Coroutine _pollCoroutine;
    private static string WebcamFrameUrl => PddaApiClient.ServerBaseUrl + "/webcam_frame";

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this.gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(this.gameObject);
    }

    private void Start()
    {
        EnsureEventSystem();
        CreatePauseMenuUI();
        LocalizationManager.OnLanguageChanged += RebuildOnLanguageChange;
    }

    private void OnDestroy()
    {
        LocalizationManager.OnLanguageChanged -= RebuildOnLanguageChange;
    }

    /// <summary>Détruit l'UI de pause et la reconstruit dans la nouvelle langue.</summary>
    private void RebuildOnLanguageChange()
    {
        // Le canvas est enfant direct du singleton ; on supprime tous les enfants.
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform child = transform.GetChild(i);
            if (child.GetComponent<Canvas>() != null) Destroy(child.gameObject);
        }
        pausePanel = null;
        webcamDisplay = null;
        webcamErrorText = null;
        CreatePauseMenuUI();
        if (isPaused) pausePanel.SetActive(true);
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
        if (GameManager.Instance != null && GameManager.Instance.isGameOver)
            return;

        if (Keyboard.current == null) return;

        if (Keyboard.current.escapeKey.wasPressedThisFrame)
            TogglePause();

        // Touche C : basculer la webcam pendant le jeu (pas en pause)
        if (!isPaused && Keyboard.current.cKey.wasPressedThisFrame)
            ToggleWebcam();
    }

    public void TogglePause()
    {
        if (pausePanel == null)
        {
            Debug.LogWarning("[InGameMenu] pausePanel null — reconstruction de l'UI.");
            CreatePauseMenuUI();
            if (pausePanel == null) return;
        }

        isPaused = !isPaused;
        pausePanel.SetActive(isPaused);

        // Récupérer à chaque fois : InGameMenuManager survit aux rechargements de scène,
        // mais PlayerInput vit dans la scène et est détruit, rendant la référence
        // en cache un objet détruit fantôme qui provoque "could not pause pControl"
        // lorsque la mise en pause automatique d'Unity se déclenche.
        playerInput = FindFirstObjectByType<PlayerInput>();

        if (isPaused)
        {
            if (playerInput != null)
            {
                // DeactivateInput() signale au système d'entrée que ce PlayerInput
                // ne gère plus les événements. enabled=false empêche ensuite Unity
                // d'envoyer des messages de pause automatique au composant.
                // Les deux sont nécessaires — l'un seul autorise encore "could not pause pControl".
                playerInput.DeactivateInput();
                playerInput.enabled = false;
            }
            InputSystem.ResetHaptics();
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else
        {
            if (playerInput != null)
            {
                playerInput.enabled = true;
                playerInput.ActivateInput();
            }
            Time.timeScale = 1f;
            bool isTopDown = GameManager.Instance != null
                && GameManager.Instance.cameraState != null
                && GameManager.Instance.cameraState.IsTopDownActive;
            if (isTopDown)
            {
                Cursor.lockState = CursorLockMode.Confined;
                Cursor.visible = false;
            }
            else
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }
    }

    private void ToggleWebcam()
    {
        // Après un rechargement de scène (MainMenu → jeu), le singleton InGameMenuManager
        // survit, mais ses enfants Canvas peuvent être détruits lors du déchargement
        // si Unity a collecté la racine persistante. Reconstruire l'UI si une référence
        // critique manque ou si son GameObject sous-jacent est détruit.
        if (webcamDisplay == null || pausePanel == null)
        {
            Debug.LogWarning("[InGameMenu] UI references invalides — reconstruction.");
            CreatePauseMenuUI();
            if (webcamDisplay == null) return; // abandonner si la reconstruction échoue
        }

        isWebcamActive = !isWebcamActive;
        webcamDisplay.gameObject.SetActive(isWebcamActive);
        if (webcamErrorText != null) webcamErrorText.text = "";

        if (isWebcamActive)
        {
            if (webcamTex == null)
                webcamTex = new Texture2D(2, 2);
            webcamDisplay.texture = webcamTex;
            _pollCoroutine = StartCoroutine(PollWebcamFrame());
        }
        else
        {
            if (_pollCoroutine != null) { StopCoroutine(_pollCoroutine); _pollCoroutine = null; }
        }
    }

    private IEnumerator SendEndSession()
    {
        using UnityWebRequest req = new UnityWebRequest(
            PddaApiClient.ServerBaseUrl + "/end_session",
            "POST"
        );
        req.uploadHandler = new UploadHandlerRaw(new byte[0]);
        req.downloadHandler = new DownloadHandlerBuffer();
        req.SetRequestHeader("Content-Type", "application/json");
        req.SetRequestHeader(PddaApiClient.TokenHeader, PddaApiClient.SessionToken);
        req.timeout = 1;
        yield return req.SendWebRequest();
    }

    /// <summary>
    /// Affiche le panneau NASA-TLX ; une fois fermé (envoi ou ignore),
    /// clôture la session, arrête le serveur Python et retourne au menu principal.
    /// C'est le seul endroit où le TLX est collecté — pas à chaque mort.
    /// </summary>
    public void ShowTlxThenQuitToMainMenu()
    {
        // Réutiliser un panneau existant s'il est déjà ouvert
        NasaTlxPanel existing = FindFirstObjectByType<NasaTlxPanel>();
        if (existing == null)
        {
            GameObject tlxObj = new GameObject("NasaTlxPanel");
            existing = tlxObj.AddComponent<NasaTlxPanel>();
        }

        existing.OnComplete = () =>
        {
            // Réinitialiser les vies pour la prochaine partie
            GameManager.ResetLivesForNewSession();
            StartCoroutine(FinalizeQuitToMainMenu());
        };
    }

    private IEnumerator FinalizeQuitToMainMenu()
    {
        // Fermer la ligne de session dans SQLite (définit ended_at). Au mieux.
        yield return SendEndSession();

        // Libérer la caméra navigateur pour que le voyant d'enregistrement s'éteigne
        // dès que le joueur retourne au menu.
        PddaWebCamera.StopCapture();

        if (PddaServerLauncher.Instance != null)
        {
            PddaServerLauncher.Instance.StopServer();
            Destroy(PddaServerLauncher.Instance.gameObject);
        }

        // Restaurer l'échelle de temps avant le chargement de scène pour que le menu principal fonctionne normalement.
        Time.timeScale = 1f;
        isPaused = false;
        SceneManager.LoadScene("MainMenu");
    }

    private IEnumerator PollWebcamFrame()
    {
        // Récupérer les images JPEG depuis l'endpoint Python /webcam_frame.
        // Python possède déjà la caméra ; on affiche uniquement ce qu'elle voit.
        while (isWebcamActive)
        {
            using UnityWebRequest req = UnityWebRequest.Get(WebcamFrameUrl);
            req.SetRequestHeader(PddaApiClient.TokenHeader, PddaApiClient.SessionToken);
            yield return req.SendWebRequest();

            // Le code 204 (No Content) vient avec result=Success mais data=null.
            // On capture explicitement le cas pour ne pas dereferencer null sur
            // les premieres secondes (le pipeline cote serveur charge le modele
            // + warm-up cv2 avant d'avoir une premiere frame disponible).
            byte[] data = req.downloadHandler != null ? req.downloadHandler.data : null;
            bool hasData = data != null && data.Length > 0;

            if (req.responseCode == 204 || !hasData)
            {
                if (req.result == UnityWebRequest.Result.Success)
                    ShowWebcamError(LocalizationManager.Get("pause.cam.error.notactive"));
            }
            else if (req.result == UnityWebRequest.Result.Success)
            {
                webcamTex.LoadImage(data);
                webcamDisplay.texture = webcamTex;
                if (webcamErrorText != null) webcamErrorText.text = "";
            }

            yield return new WaitForSecondsRealtime(0.1f); // ~10 FPS
        }
    }

    private void ShowWebcamError(string message)
    {
        if (webcamErrorText != null) webcamErrorText.text = message;
        Debug.LogWarning($"[InGameMenu] Webcam : {message}");
    }

    private void CreatePauseMenuUI()
    {
        // 1. Créer le Canvas
        GameObject canvasObj = new GameObject("InGameMenuCanvas");
        canvasObj.transform.SetParent(this.transform);
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        canvasObj.AddComponent<GraphicRaycaster>();

        // 2. Créer le panneau de pause
        pausePanel = new GameObject("PausePanel");
        pausePanel.transform.SetParent(canvasObj.transform, false);
        RectTransform panelRt = pausePanel.AddComponent<RectTransform>();
        panelRt.anchorMin = Vector2.zero;
        panelRt.anchorMax = Vector2.one;
        panelRt.offsetMin = Vector2.zero;
        panelRt.offsetMax = Vector2.zero;
        Image panelBg = pausePanel.AddComponent<Image>();
        panelBg.color = new Color(0f, 0f, 0f, 0.8f);

        // 3. Créer le titre
        GameObject titleObj = new GameObject("TitleText");
        titleObj.transform.SetParent(pausePanel.transform, false);
        Text titleText = titleObj.AddComponent<Text>();
        titleText.text = LocalizationManager.Get("pause.title");
        titleText.font = UIFont.Get();
        titleText.fontSize = 38;
        titleText.alignment = TextAnchor.MiddleCenter;
        titleText.color = Color.white;
        RectTransform titleRt = titleObj.GetComponent<RectTransform>();
        titleRt.anchoredPosition = new Vector2(0, 175);
        titleRt.sizeDelta = new Vector2(300, 50);

        // 4. Créer le bouton Reprendre (compact)
        GameObject resumeBtnObj = CreateButton(
            "ResumeButton",
            LocalizationManager.Get("pause.resume"),
            pausePanel.transform,
            new Vector2(0, 105),
            new Vector2(220, 38)
        );
        resumeBtnObj.GetComponent<Button>().onClick.AddListener(TogglePause);

        // 5. Create volume sliders (Master / Music / SFX) — espacement serré
        CreateVolumeSlider(
            LocalizationManager.Get("pause.master"),
            new Vector2(0, 45),
            AudioManager.Instance != null ? AudioManager.Instance.MasterVolume : 1f,
            v =>
            {
                if (AudioManager.Instance != null)
                {
                    AudioManager.Instance.SetMasterVolume(v);
                }
            }
        );
        CreateVolumeSlider(
            LocalizationManager.Get("pause.music"),
            new Vector2(0, 5),
            AudioManager.Instance != null ? AudioManager.Instance.MusicVolume : 0.6f,
            v =>
            {
                if (AudioManager.Instance != null)
                {
                    AudioManager.Instance.SetMusicVolume(v);
                }
            }
        );
        CreateVolumeSlider(
            LocalizationManager.Get("pause.sfx"),
            new Vector2(0, -35),
            AudioManager.Instance != null ? AudioManager.Instance.SfxVolume : 0.9f,
            v =>
            {
                if (AudioManager.Instance != null)
                {
                    AudioManager.Instance.SetSfxVolume(v);
                }
            }
        );

        // 6. Créer le bouton Quitter (compact)
        GameObject quitBtnObj = CreateButton(
            "QuitButton",
            LocalizationManager.Get("pause.quit"),
            pausePanel.transform,
            new Vector2(0, -100),
            new Vector2(220, 38)
        );
        quitBtnObj.GetComponent<Button>().onClick.AddListener(() => {
            // Garder le jeu gelé (timeScale=0) pendant que le TLX est affiché pour que
            // le joueur ne soit pas sous pression avec des ennemis qui bougent en arrière-plan.
            // Le temps sera restauré juste avant le chargement du menu principal.
            if (_pollCoroutine != null)
            {
                StopCoroutine(_pollCoroutine);
                _pollCoroutine = null;
            }
            if (webcamTex != null)
            {
                Destroy(webcamTex);
                webcamTex = null;
            }
            pausePanel.SetActive(false);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            // Afficher le NASA-TLX une seule fois à la sortie ; tout démonter uniquement
            // après fermeture du panneau (envoi ou ignorer). Le panneau lui-même envoie
            // les scores en POST, puis OnComplete enchaîne end_session + arrêt serveur + chargement de scène.
            ShowTlxThenQuitToMainMenu();
        });

        // 6b. Indice HUD — toujours visible, coin inférieur droit
        GameObject hintObj = new GameObject("CamHint");
        hintObj.transform.SetParent(canvasObj.transform, false);
        Text hintText = hintObj.AddComponent<Text>();
        hintText.text = LocalizationManager.Get("pause.cam.hint");
        hintText.font = UIFont.Get();
        hintText.fontSize = 16;
        hintText.color = new Color(1f, 1f, 1f, 0.55f);
        hintText.alignment = TextAnchor.LowerRight;
        RectTransform hintRt = hintObj.GetComponent<RectTransform>();
        hintRt.anchorMin = new Vector2(1, 0);
        hintRt.anchorMax = new Vector2(1, 0);
        hintRt.pivot = new Vector2(1, 0);
        hintRt.anchoredPosition = new Vector2(-15, 15);
        hintRt.sizeDelta = new Vector2(120, 25);

        // 7. Créer le cadre d'affichage webcam
        GameObject webcamObj = new GameObject("WebcamDisplay");
        webcamObj.transform.SetParent(canvasObj.transform, false);
        webcamDisplay = webcamObj.AddComponent<RawImage>();
        RectTransform camRt = webcamObj.GetComponent<RectTransform>();
        camRt.anchorMin = new Vector2(0, 1);
        camRt.anchorMax = new Vector2(0, 1);
        camRt.pivot = new Vector2(0, 1);
        camRt.anchoredPosition = new Vector2(20, -20);
        camRt.sizeDelta = new Vector2(320, 240); // ratio 4:3
        webcamDisplay.gameObject.SetActive(false); // Masqué par défaut

        // Contour pour la webcam
        Outline outline = webcamObj.AddComponent<Outline>();
        outline.effectColor = Color.white;
        outline.effectDistance = new Vector2(2, 2);

        Text camLabel = new GameObject("CamLabel").AddComponent<Text>();
        camLabel.transform.SetParent(webcamObj.transform, false);
        camLabel.text = LocalizationManager.Get("pause.cam.label");
        camLabel.font = UIFont.Get();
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
        webcamErrorText.font = UIFont.Get();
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

    private void CreateVolumeSlider(
        string label,
        Vector2 anchoredPos,
        float initialValue,
        System.Action<float> onChanged
    )
    {
        // Conteneur
        GameObject row = new GameObject(label.Replace(' ', '_'));
        row.transform.SetParent(pausePanel.transform, false);
        RectTransform rrt = row.AddComponent<RectTransform>();
        rrt.anchoredPosition = anchoredPos;
        rrt.sizeDelta = new Vector2(360, 32);

        // Label
        GameObject lblObj = new GameObject("Label");
        lblObj.transform.SetParent(row.transform, false);
        Text lbl = lblObj.AddComponent<Text>();
        lbl.text = label;
        lbl.font = UIFont.Get();
        lbl.fontSize = 14;
        lbl.alignment = TextAnchor.MiddleLeft;
        lbl.color = Color.white;
        RectTransform lblRt = lblObj.GetComponent<RectTransform>();
        lblRt.anchorMin = new Vector2(0, 0);
        lblRt.anchorMax = new Vector2(0.45f, 1f);
        lblRt.offsetMin = Vector2.zero;
        lblRt.offsetMax = Vector2.zero;

        // Slider
        GameObject sliderObj = new GameObject("Slider");
        sliderObj.transform.SetParent(row.transform, false);
        RectTransform srt = sliderObj.AddComponent<RectTransform>();
        srt.anchorMin = new Vector2(0.45f, 0.25f);
        srt.anchorMax = new Vector2(1f, 0.75f);
        srt.offsetMin = Vector2.zero;
        srt.offsetMax = Vector2.zero;

        // Background
        GameObject bgObj = new GameObject("Background");
        bgObj.transform.SetParent(sliderObj.transform, false);
        Image bgImg = bgObj.AddComponent<Image>();
        bgImg.color = new Color(0.15f, 0.15f, 0.15f, 1f);
        RectTransform bgRt = bgObj.GetComponent<RectTransform>();
        bgRt.anchorMin = Vector2.zero; bgRt.anchorMax = Vector2.one;
        bgRt.offsetMin = Vector2.zero; bgRt.offsetMax = Vector2.zero;

        // Fill
        GameObject fillArea = new GameObject("Fill Area");
        fillArea.transform.SetParent(sliderObj.transform, false);
        RectTransform faRt = fillArea.AddComponent<RectTransform>();
        faRt.anchorMin = Vector2.zero; faRt.anchorMax = Vector2.one;
        faRt.offsetMin = new Vector2(5, 5); faRt.offsetMax = new Vector2(-5, -5);

        GameObject fillObj = new GameObject("Fill");
        fillObj.transform.SetParent(fillArea.transform, false);
        Image fillImg = fillObj.AddComponent<Image>();
        fillImg.color = new Color(0f, 0.7f, 0.55f, 1f);
        RectTransform fillRt = fillObj.GetComponent<RectTransform>();
        fillRt.anchorMin = Vector2.zero; fillRt.anchorMax = Vector2.one;
        fillRt.offsetMin = Vector2.zero; fillRt.offsetMax = Vector2.zero;

        // Handle
        GameObject handleArea = new GameObject("Handle Slide Area");
        handleArea.transform.SetParent(sliderObj.transform, false);
        RectTransform haRt = handleArea.AddComponent<RectTransform>();
        haRt.anchorMin = Vector2.zero; haRt.anchorMax = Vector2.one;
        haRt.offsetMin = new Vector2(10, 0); haRt.offsetMax = new Vector2(-10, 0);

        GameObject handleObj = new GameObject("Handle");
        handleObj.transform.SetParent(handleArea.transform, false);
        Image handleImg = handleObj.AddComponent<Image>();
        handleImg.color = Color.white;
        RectTransform hRt = handleObj.GetComponent<RectTransform>();
        hRt.sizeDelta = new Vector2(14, 0);

        Slider slider = sliderObj.AddComponent<Slider>();
        slider.targetGraphic = handleImg;
        slider.fillRect = fillRt;
        slider.handleRect = hRt;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.value = initialValue;
        slider.onValueChanged.AddListener(v => onChanged?.Invoke(v));
    }

    private GameObject CreateButton(
        string name,
        string text,
        Transform parent,
        Vector2 position,
        Vector2? size = null
    )
    {
        GameObject btnObj = new GameObject(name);
        btnObj.transform.SetParent(parent, false);
        RectTransform rt = btnObj.AddComponent<RectTransform>();
        rt.anchoredPosition = position;
        rt.sizeDelta = size ?? new Vector2(250, 50);

        Image bg = btnObj.AddComponent<Image>();
        bg.color = new Color(0.2f, 0.2f, 0.2f, 1f);

        Button btn = btnObj.AddComponent<Button>();
        btn.onClick.AddListener(() => AudioManager.Play("ui_click"));

        GameObject txtObj = new GameObject("Text");
        txtObj.transform.SetParent(btnObj.transform, false);
        Text txt = txtObj.AddComponent<Text>();
        txt.text = text;
        txt.font = UIFont.Get();
        txt.fontSize = 17;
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
