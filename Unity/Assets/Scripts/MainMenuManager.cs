using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Gestionnaire de l'écran de menu principal.
/// 
/// Construit dynamiquement une interface de menu moderne (thème sci-fi)
/// avec les options suivantes :
///   - Jouer avec caméra (analyse émotionnelle activée)
///   - Jouer sans caméra (télémétrie seule)
///   - Quitter
///
/// Le script démarre le serveur Python PDDA via PddaServerLauncher
/// et charge la scène de jeu une fois le serveur prêt.
/// 
/// Aucun Canvas préexistant n'est requis : tout est généré par code.
/// </summary>
public class MainMenuManager : MonoBehaviour
{
    [Header("Configuration")]
    [SerializeField] private string gameSceneName = "CalibrationScene";

    // ─── Thème visuel ───
    private readonly Color _bgColor = new Color(0.01f, 0.01f, 0.03f, 1f);
    private readonly Color _accentColor = new Color(0f, 0.85f, 0.65f, 1f);
    private readonly Color _accentDim = new Color(0f, 0.55f, 0.42f, 1f);
    private readonly Color _dangerColor = new Color(1f, 0.25f, 0.2f, 1f);
    private readonly Color _panelBg = new Color(0.04f, 0.04f, 0.08f, 0.92f);
    private readonly Color _textColor = new Color(0.85f, 0.9f, 0.95f, 1f);
    private readonly Color _subtitleColor = new Color(0.5f, 0.55f, 0.6f, 1f);

    // ─── Éléments UI ───
    private Canvas _canvas;
    private Text _statusText;
    private Text _consentText;
    private GameObject _buttonContainer;
    private Button _btnPlay;
    private Button _btnQuit;
    
    // ─── Toggles Paramètres DDA ───
    private Toggle _tglCamera;
    private Toggle _tglAccuracy;
    private Toggle _tglDamage;
    private Toggle _tglTTK;
    private InputField _inputNickname;
    
    private bool _isLoading = false;

    // ─────────────────────────────────────────────
    //  INITIALISATION
    // ─────────────────────────────────────────────

    private void Start()
    {
        // Garantir un curseur visible au menu
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        // Créer un EventSystem s'il n'en existe pas (requis pour les clics UI)
        if (FindFirstObjectByType<EventSystem>() == null)
        {
            GameObject esObj = new GameObject("EventSystem");
            esObj.AddComponent<EventSystem>();
            esObj.AddComponent<InputSystemUIInputModule>();
        }

        BuildMenu();

        // Vérifier le PddaServerLauncher
        if (PddaServerLauncher.Instance == null)
        {
            GameObject launcherObj = new GameObject("PddaServerLauncher");
            launcherObj.AddComponent<PddaServerLauncher>();
        }
    }

    // ─────────────────────────────────────────────
    //  CONSTRUCTION DU MENU
    // ─────────────────────────────────────────────

    private void BuildMenu()
    {
        // Canvas
        GameObject canvasObj = new GameObject("MenuCanvas");
        canvasObj.transform.SetParent(transform);
        _canvas = canvasObj.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 200;
        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        canvasObj.AddComponent<GraphicRaycaster>();

        // Fond d'écran sombre
        GameObject bgObj = CreateUIObj("Background", canvasObj.transform);
        Image bgImg = bgObj.AddComponent<Image>();
        bgImg.color = _bgColor;
        RectTransform bgRt = bgObj.GetComponent<RectTransform>();
        bgRt.anchorMin = Vector2.zero;
        bgRt.anchorMax = Vector2.one;
        bgRt.offsetMin = Vector2.zero;
        bgRt.offsetMax = Vector2.zero;

        // ─── Titre ───
        BuildTitle(canvasObj.transform);

        // ─── Boutons ───
        BuildButtons(canvasObj.transform);

        // ─── Barre de statut ───
        BuildStatusBar(canvasObj.transform);

        // ─── Texte de consentement caméra ───
        BuildConsentNotice(canvasObj.transform);

        // ─── Crédits / Version ───
        BuildFooter(canvasObj.transform);
    }

    // ─── TITRE ───

    private void BuildTitle(Transform parent)
    {
        // Titre principal
        Text title = CreateText(parent, "Title", "FPS ARENA",
            52, _accentColor, TextAnchor.MiddleCenter);
        RectTransform trt = title.GetComponent<RectTransform>();
        trt.anchorMin = new Vector2(0.1f, 0.72f);
        trt.anchorMax = new Vector2(0.9f, 0.88f);
        trt.offsetMin = Vector2.zero;
        trt.offsetMax = Vector2.zero;
        title.fontStyle = FontStyle.Bold;

        // Sous-titre
        Text subtitle = CreateText(parent, "Subtitle",
            "Dynamic Difficulty Adjustment  ·  Q-Learning  ·  Emotion Analysis",
            16, _subtitleColor, TextAnchor.MiddleCenter);
        RectTransform srt = subtitle.GetComponent<RectTransform>();
        srt.anchorMin = new Vector2(0.15f, 0.66f);
        srt.anchorMax = new Vector2(0.85f, 0.73f);
        srt.offsetMin = Vector2.zero;
        srt.offsetMax = Vector2.zero;

        // Ligne décorative sous le titre
        GameObject line = CreateUIObj("TitleLine", parent);
        Image lineImg = line.AddComponent<Image>();
        lineImg.color = new Color(_accentColor.r, _accentColor.g, _accentColor.b, 0.3f);
        RectTransform lrt = line.GetComponent<RectTransform>();
        lrt.anchorMin = new Vector2(0.3f, 0.655f);
        lrt.anchorMax = new Vector2(0.7f, 0.658f);
        lrt.offsetMin = Vector2.zero;
        lrt.offsetMax = Vector2.zero;
    }

    // ─── BOUTONS ET TOGGLES ───

    private void BuildButtons(Transform parent)
    {
        _buttonContainer = CreateUIObj("ButtonContainer", parent);
        RectTransform crt = _buttonContainer.GetComponent<RectTransform>();
        crt.anchorMin = new Vector2(0.3f, 0.23f);
        crt.anchorMax = new Vector2(0.7f, 0.65f);
        crt.offsetMin = Vector2.zero;
        crt.offsetMax = Vector2.zero;

        // --- Nickname Input ---
        string defaultNick = PlayerPrefs.GetString("PlayerNickname", "");
        
        GameObject nickPanel = CreateUIObj("NickPanel", _buttonContainer.transform);
        RectTransform nRt = nickPanel.GetComponent<RectTransform>();
        nRt.anchorMin = new Vector2(0.05f, 0.85f);
        nRt.anchorMax = new Vector2(0.95f, 0.98f);
        nRt.offsetMin = Vector2.zero;
        nRt.offsetMax = Vector2.zero;
        
        Image nickBg = nickPanel.AddComponent<Image>();
        nickBg.color = _panelBg;

        _inputNickname = nickPanel.AddComponent<InputField>();
        _inputNickname.targetGraphic = nickBg;
        
        Text nickText = CreateText(nickPanel.transform, "NickText", "", 18, _textColor, TextAnchor.MiddleLeft);
        RectTransform ntRt = nickText.GetComponent<RectTransform>();
        ntRt.anchorMin = Vector2.zero; ntRt.anchorMax = Vector2.one;
        ntRt.offsetMin = new Vector2(15, 0); ntRt.offsetMax = new Vector2(-15, 0);
        
        Text nickPlaceholder = CreateText(nickPanel.transform, "NickPlaceholder", "Entrez un Nickname... (Optionnel)", 18, _subtitleColor, TextAnchor.MiddleLeft);
        RectTransform npRt = nickPlaceholder.GetComponent<RectTransform>();
        npRt.anchorMin = Vector2.zero; npRt.anchorMax = Vector2.one;
        npRt.offsetMin = new Vector2(15, 0); npRt.offsetMax = new Vector2(-15, 0);
        
        _inputNickname.textComponent = nickText;
        _inputNickname.placeholder = nickPlaceholder;
        _inputNickname.text = defaultNick;

        // --- Panel des Toggles ---
        GameObject togglesPanel = CreateUIObj("TogglesPanel", _buttonContainer.transform);
        RectTransform tpRt = togglesPanel.GetComponent<RectTransform>();
        tpRt.anchorMin = new Vector2(0.05f, 0.40f);
        tpRt.anchorMax = new Vector2(0.95f, 0.82f);
        tpRt.offsetMin = Vector2.zero;
        tpRt.offsetMax = Vector2.zero;

        // Texte d'en-tête pour les paramètres
        Text paramTitle = CreateText(togglesPanel.transform, "ParamTitle", "ACTIVER LES PARAMÈTRES POUR LE DDA :", 16, _accentColor, TextAnchor.MiddleLeft);
        RectTransform ptRt = paramTitle.GetComponent<RectTransform>();
        ptRt.anchorMin = new Vector2(0f, 0.8f);
        ptRt.anchorMax = new Vector2(1f, 1f);
        ptRt.offsetMin = new Vector2(10, 0);
        ptRt.offsetMax = Vector2.zero;

        // Toggles
        _tglCamera = CreateToggle(togglesPanel.transform, "TglCamera", "Analyse Faciale (Caméra / Valence)", 0.6f);
        _tglAccuracy = CreateToggle(togglesPanel.transform, "TglAccuracy", "Précision (Accuracy)", 0.4f);
        _tglDamage = CreateToggle(togglesPanel.transform, "TglDamage", "Dégâts subis (Damage)", 0.2f);
        _tglTTK = CreateToggle(togglesPanel.transform, "TglTTK", "Style de jeu (Time-To-Kill)", 0.0f);

        // Bouton 1 : Jouer
        _btnPlay = CreateButton(_buttonContainer.transform, "BtnPlay",
            "▶  JOUER", _accentColor, 0.18f, 0.35f);
        _btnPlay.onClick.AddListener(OnPlayClicked);

        // Bouton 2 : Quitter
        _btnQuit = CreateButton(_buttonContainer.transform, "BtnQuit",
            "✕  QUITTER", _dangerColor, 0.02f, 0.15f);
        _btnQuit.onClick.AddListener(OnQuit);
    }

    // ─── BARRE DE STATUT ───

    private void BuildStatusBar(Transform parent)
    {
        GameObject statusPanel = CreateUIObj("StatusPanel", parent);
        Image panelBg = statusPanel.AddComponent<Image>();
        panelBg.color = _panelBg;
        RectTransform prt = statusPanel.GetComponent<RectTransform>();
        prt.anchorMin = new Vector2(0.2f, 0.14f);
        prt.anchorMax = new Vector2(0.8f, 0.22f);
        prt.offsetMin = Vector2.zero;
        prt.offsetMax = Vector2.zero;

        // Bordure néon
        Outline outline = statusPanel.AddComponent<Outline>();
        outline.effectColor = new Color(_accentColor.r, _accentColor.g, _accentColor.b, 0.15f);
        outline.effectDistance = new Vector2(1, 1);

        _statusText = CreateText(statusPanel.transform, "StatusText",
            "Prêt. Sélectionnez un mode de jeu.",
            15, _subtitleColor, TextAnchor.MiddleCenter);
        RectTransform strt = _statusText.GetComponent<RectTransform>();
        strt.anchorMin = Vector2.zero;
        strt.anchorMax = Vector2.one;
        strt.offsetMin = new Vector2(20, 0);
        strt.offsetMax = new Vector2(-20, 0);
    }

    // ─── CONSENTEMENT CAMÉRA (KVKK / GDPR) ───

    private void BuildConsentNotice(Transform parent)
    {
        _consentText = CreateText(parent, "ConsentNotice",
            "ⓘ  La caméra analyse uniquement les expressions faciales en temps réel.\n" +
            "    Aucune image n'est enregistrée, stockée ou transmise.",
            12, new Color(0.45f, 0.5f, 0.55f, 0.8f), TextAnchor.MiddleCenter);
        RectTransform crt = _consentText.GetComponent<RectTransform>();
        crt.anchorMin = new Vector2(0.15f, 0.06f);
        crt.anchorMax = new Vector2(0.85f, 0.13f);
        crt.offsetMin = Vector2.zero;
        crt.offsetMax = Vector2.zero;
    }

    // ─── PIED DE PAGE ───

    private void BuildFooter(Transform parent)
    {
        Text footer = CreateText(parent, "Footer",
            "PDDA v3.0  ·  Bitirme Projesi 2025-2026",
            11, new Color(0.3f, 0.32f, 0.35f, 0.6f), TextAnchor.MiddleCenter);
        RectTransform frt = footer.GetComponent<RectTransform>();
        frt.anchorMin = new Vector2(0.3f, 0.01f);
        frt.anchorMax = new Vector2(0.7f, 0.05f);
        frt.offsetMin = Vector2.zero;
        frt.offsetMax = Vector2.zero;
    }

    // ─────────────────────────────────────────────
    //  ÉVÉNEMENTS DES BOUTONS
    // ─────────────────────────────────────────────

    private void OnPlayClicked()
    {
        if (_isLoading) return;

        if (_inputNickname != null && !string.IsNullOrEmpty(_inputNickname.text))
        {
            PlayerPrefs.SetString("PlayerNickname", _inputNickname.text);
            PlayerPrefs.SetString("TempNickname", _inputNickname.text);
        }
        else
        {
            PlayerPrefs.DeleteKey("TempNickname");
        }

        // Persist camera consent so PddaApiClient knows whether to fire up
        // getUserMedia after /start_session returns its token.
        PlayerPrefs.SetInt("CameraConsent", _tglCamera != null && _tglCamera.isOn ? 1 : 0);
        PlayerPrefs.Save();

        StartGame(_tglCamera.isOn, _tglAccuracy.isOn, _tglDamage.isOn, _tglTTK.isOn);
    }

    private void OnQuit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ─────────────────────────────────────────────
    //  DÉMARRAGE DU JEU
    // ─────────────────────────────────────────────

    private void StartGame(bool withCamera, bool withAccuracy, bool withDamage, bool withTTK)
    {
        _isLoading = true;
        SetButtonsInteractable(false);

        string mode = withCamera ? "caméra activée" : "sans caméra";
        UpdateStatus($"Démarrage du serveur PDDA ({mode})...", _accentColor);

        PddaServerLauncher launcher = PddaServerLauncher.Instance;
        if (launcher == null)
        {
            GameObject launcherObj = new GameObject("PddaServerLauncher");
            launcher = launcherObj.AddComponent<PddaServerLauncher>();
        }

        // S'abonner aux événements
        launcher.OnServerReady += OnServerReady;
        launcher.OnServerError += OnServerStartError;

        // Lancer le serveur
        launcher.StartServer(withCamera, withAccuracy, withDamage, withTTK);
    }

    private void OnServerReady()
    {
        if (PddaServerLauncher.Instance != null)
        {
            PddaServerLauncher.Instance.OnServerReady -= OnServerReady;
            PddaServerLauncher.Instance.OnServerError -= OnServerStartError;
        }

        UpdateStatus("Serveur prêt ! Chargement de la partie...", _accentColor);

        // Charger la scène de jeu
        StartCoroutine(LoadGameScene());
    }

    private void OnServerStartError(string error)
    {
        if (PddaServerLauncher.Instance != null)
        {
            PddaServerLauncher.Instance.OnServerReady -= OnServerReady;
            PddaServerLauncher.Instance.OnServerError -= OnServerStartError;
        }

        UpdateStatus($"Erreur : {error}", _dangerColor);
        _isLoading = false;
        SetButtonsInteractable(true);
    }

    private IEnumerator LoadGameScene()
    {
        yield return new WaitForSecondsRealtime(0.5f);
        SceneManager.LoadScene(gameSceneName);
    }

    // ─────────────────────────────────────────────
    //  UTILITAIRES
    // ─────────────────────────────────────────────

    private void UpdateStatus(string message, Color color)
    {
        if (_statusText != null)
        {
            _statusText.text = message;
            _statusText.color = color;
        }
    }

    private void SetButtonsInteractable(bool interactable)
    {
        if (_btnPlay != null) _btnPlay.interactable = interactable;
        if (_btnQuit != null) _btnQuit.interactable = interactable;
        if (_tglCamera != null) _tglCamera.interactable = interactable;
        if (_tglAccuracy != null) _tglAccuracy.interactable = interactable;
        if (_tglDamage != null) _tglDamage.interactable = interactable;
        if (_tglTTK != null) _tglTTK.interactable = interactable;
    }

    // ─── FABRIQUE UI ───

    private Toggle CreateToggle(Transform parent, string name, string label, float anchorY)
    {
        GameObject toggleObj = CreateUIObj(name, parent);
        RectTransform rt = toggleObj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.1f, anchorY);
        rt.anchorMax = new Vector2(0.9f, anchorY + 0.15f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        Toggle toggle = toggleObj.AddComponent<Toggle>();
        toggle.isOn = true; // Default ON

        // Background
        GameObject bgObj = CreateUIObj("Background", toggleObj.transform);
        Image bgImg = bgObj.AddComponent<Image>();
        bgImg.color = new Color(_panelBg.r, _panelBg.g, _panelBg.b, 1f);
        RectTransform bgRt = bgObj.GetComponent<RectTransform>();
        bgRt.anchorMin = new Vector2(0f, 0.2f);
        bgRt.anchorMax = new Vector2(0f, 0.8f);
        bgRt.sizeDelta = new Vector2(24, 0); // width=24
        bgRt.anchoredPosition = new Vector2(12, 0);

        Outline outline = bgObj.AddComponent<Outline>();
        outline.effectColor = new Color(_accentDim.r, _accentDim.g, _accentDim.b, 0.5f);

        // Checkmark
        GameObject checkObj = CreateUIObj("Checkmark", bgObj.transform);
        Image checkImg = checkObj.AddComponent<Image>();
        checkImg.color = _accentColor;
        RectTransform checkRt = checkObj.GetComponent<RectTransform>();
        checkRt.anchorMin = new Vector2(0.2f, 0.2f);
        checkRt.anchorMax = new Vector2(0.8f, 0.8f);
        checkRt.offsetMin = Vector2.zero;
        checkRt.offsetMax = Vector2.zero;

        toggle.targetGraphic = bgImg;
        toggle.graphic = checkImg;

        // Label
        Text txt = CreateText(toggleObj.transform, "Label", label, 16, _textColor, TextAnchor.MiddleLeft);
        RectTransform txtRt = txt.GetComponent<RectTransform>();
        txtRt.anchorMin = new Vector2(0f, 0f);
        txtRt.anchorMax = new Vector2(1f, 1f);
        txtRt.offsetMin = new Vector2(40, 0);
        txtRt.offsetMax = Vector2.zero;

        return toggle;
    }

    private GameObject CreateUIObj(string name, Transform parent)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform));
        obj.transform.SetParent(parent, false);
        return obj;
    }

    private Text CreateText(Transform parent, string name,
        string content, int fontSize, Color color, TextAnchor anchor)
    {
        GameObject obj = CreateUIObj(name, parent);
        Text txt = obj.AddComponent<Text>();
        txt.text = content;
        txt.font = Font.CreateDynamicFontFromOSFont("Consolas", fontSize);
        txt.fontSize = fontSize;
        txt.color = color;
        txt.alignment = anchor;
        txt.horizontalOverflow = HorizontalWrapMode.Overflow;
        txt.verticalOverflow = VerticalWrapMode.Overflow;
        txt.supportRichText = true;
        return txt;
    }

    private Button CreateButton(Transform parent, string name,
        string label, Color borderColor, float anchorMinY, float anchorMaxY)
    {
        // Conteneur du bouton
        GameObject btnObj = CreateUIObj(name, parent);
        RectTransform brt = btnObj.GetComponent<RectTransform>();
        brt.anchorMin = new Vector2(0.05f, anchorMinY);
        brt.anchorMax = new Vector2(0.95f, anchorMaxY);
        brt.offsetMin = Vector2.zero;
        brt.offsetMax = Vector2.zero;

        // Fond
        Image btnBg = btnObj.AddComponent<Image>();
        btnBg.color = _panelBg;

        // Bordure néon
        Outline btnOutline = btnObj.AddComponent<Outline>();
        btnOutline.effectColor = new Color(borderColor.r, borderColor.g, borderColor.b, 0.4f);
        btnOutline.effectDistance = new Vector2(1, 1);

        // Composant Button avec transition de couleur
        Button btn = btnObj.AddComponent<Button>();
        ColorBlock cb = btn.colors;
        cb.normalColor = _panelBg;
        cb.highlightedColor = new Color(borderColor.r, borderColor.g, borderColor.b, 0.15f);
        cb.pressedColor = new Color(borderColor.r, borderColor.g, borderColor.b, 0.25f);
        cb.disabledColor = new Color(0.1f, 0.1f, 0.1f, 0.5f);
        cb.fadeDuration = 0.1f;
        btn.colors = cb;

        // Texte du bouton
        Text btnText = CreateText(btnObj.transform, "Label",
            label, 18, _textColor, TextAnchor.MiddleCenter);
        RectTransform trt = btnText.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = Vector2.zero;
        trt.offsetMax = Vector2.zero;

        return btn;
    }
}
