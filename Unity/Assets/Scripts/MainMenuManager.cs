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
    [SerializeField] private string gameSceneName = "SampleScene";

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
    private Button _btnHowTo;
    private Button _btnQuit;
    private GameObject _howToOverlay;

    // ─── Toggles Paramètres DDA (internes, non affichés) ───
    private Toggle _tglCamera;
    private Toggle _tglAccuracy;
    private Toggle _tglDamage;
    private Toggle _tglTTK;
    private Toggle _tglNewPlayer;
    private Toggle _tglTopDown;
    private InputField _inputNickname;
    private Text _nickWarningText;
    private const int MaxNicknameLength = 32;

    // 0 = Émotion, 1 = Comportement, 2 = Combiné
    private int _selectedGroup = 2;
    private Button[] _groupBtns = new Button[3];
    private Image[]  _groupBtnImgs = new Image[3];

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

        // Reconstruire l'UI quand la langue change (sélecteur en haut à droite).
        LocalizationManager.OnLanguageChanged += RebuildMenu;

        // Vérifier le PddaServerLauncher
        if (PddaServerLauncher.Instance == null)
        {
            GameObject launcherObj = new GameObject("PddaServerLauncher");
            launcherObj.AddComponent<PddaServerLauncher>();
        }
    }

    private void OnDestroy()
    {
        LocalizationManager.OnLanguageChanged -= RebuildMenu;
    }

    /// <summary>
    /// Reconstruit toute la hiérarchie du menu après un changement de langue.
    /// Plus simple que de garder une référence sur chaque Text : on détruit
    /// le canvas existant et on relance BuildMenu().
    /// </summary>
    private void RebuildMenu()
    {
        if (_canvas != null) Destroy(_canvas.gameObject);
        BuildMenu();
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

        // ─── Sélecteur de langue (haut-droite) ───
        BuildLanguageSwitcher(canvasObj.transform);

        // ─── Overlay « Comment jouer » ───
        BuildHowToOverlay(canvasObj.transform);
    }

    // ─── SÉLECTEUR DE LANGUE ───

    private void BuildLanguageSwitcher(Transform parent)
    {
        GameObject row = CreateUIObj("LangSwitcher", parent);
        RectTransform rt = row.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.78f, 0.93f);
        rt.anchorMax = new Vector2(0.99f, 0.985f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        BuildLangButton(row.transform, "FR", LocalizationManager.Language.French,  0.00f, 0.30f);
        BuildLangButton(row.transform, "EN", LocalizationManager.Language.English, 0.35f, 0.65f);
        BuildLangButton(row.transform, "TR", LocalizationManager.Language.Turkish, 0.70f, 1.00f);
    }

    private void BuildLangButton(Transform parent, string label, LocalizationManager.Language lang,
                                 float anchorMinX, float anchorMaxX)
    {
        GameObject obj = CreateUIObj("Lang_" + label, parent);
        RectTransform rt = obj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(anchorMinX, 0f);
        rt.anchorMax = new Vector2(anchorMaxX, 1f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        bool isActive = LocalizationManager.CurrentLanguage == lang;
        Image bg = obj.AddComponent<Image>();
        bg.color = isActive
            ? new Color(_accentColor.r, _accentColor.g, _accentColor.b, 0.25f)
            : new Color(_panelBg.r, _panelBg.g, _panelBg.b, 0.85f);

        Outline outline = obj.AddComponent<Outline>();
        outline.effectColor = new Color(
            _accentColor.r,
            _accentColor.g,
            _accentColor.b,
            isActive ? 0.85f : 0.35f
        );
        outline.effectDistance = new Vector2(1, 1);

        Button btn = obj.AddComponent<Button>();
        btn.onClick.AddListener(() => {
            AudioManager.Play("ui_click");
            LocalizationManager.SetLanguage(lang);
        });

        Text txt = CreateText(obj.transform, "Lbl", label, 14,
            isActive ? _accentColor : _textColor, TextAnchor.MiddleCenter);
        txt.fontStyle = FontStyle.Bold;
        RectTransform trt = txt.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = Vector2.zero;
        trt.offsetMax = Vector2.zero;
    }

    // ─── TITRE ───

    private void BuildTitle(Transform parent)
    {
        // Titre principal
        Text title = CreateText(
            parent,
            "Title",
            LocalizationManager.Get("menu.title"),
            52,
            _accentColor,
            TextAnchor.MiddleCenter
        );
        RectTransform trt = title.GetComponent<RectTransform>();
        trt.anchorMin = new Vector2(0.1f, 0.72f);
        trt.anchorMax = new Vector2(0.9f, 0.88f);
        trt.offsetMin = Vector2.zero;
        trt.offsetMax = Vector2.zero;
        title.fontStyle = FontStyle.Bold;

        // Sous-titre
        Text subtitle = CreateText(parent, "Subtitle",
            LocalizationManager.Get("menu.subtitle"),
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
        
        Text nickText = CreateText(
            nickPanel.transform,
            "NickText",
            "",
            18,
            _textColor,
            TextAnchor.MiddleLeft
        );
        RectTransform ntRt = nickText.GetComponent<RectTransform>();
        ntRt.anchorMin = Vector2.zero; ntRt.anchorMax = Vector2.one;
        ntRt.offsetMin = new Vector2(15, 0); ntRt.offsetMax = new Vector2(-15, 0);
        
        Text nickPlaceholder = CreateText(
            nickPanel.transform,
            "NickPlaceholder",
            LocalizationManager.Get("menu.nickname.placeholder"),
            18,
            _subtitleColor,
            TextAnchor.MiddleLeft
        );
        RectTransform npRt = nickPlaceholder.GetComponent<RectTransform>();
        npRt.anchorMin = Vector2.zero; npRt.anchorMax = Vector2.one;
        npRt.offsetMin = new Vector2(15, 0); npRt.offsetMax = new Vector2(-15, 0);
        
        _inputNickname.textComponent = nickText;
        _inputNickname.placeholder = nickPlaceholder;
        _inputNickname.text = defaultNick;
        _inputNickname.characterLimit = MaxNicknameLength;
        _inputNickname.onValueChanged.AddListener(OnNicknameChanged);

        // Uyarı metni — karakter sınırına yaklaşılınca gösterilir
        _nickWarningText = CreateText(
            _buttonContainer.transform,
            "NickWarning",
            "",
            13,
            new Color(1f, 0.45f, 0.2f, 1f),
            TextAnchor.MiddleCenter
        );
        RectTransform nwRt = _nickWarningText.GetComponent<RectTransform>();
        nwRt.anchorMin = new Vector2(0.05f, 0.81f);
        nwRt.anchorMax = new Vector2(0.95f, 0.87f);
        nwRt.offsetMin = Vector2.zero;
        nwRt.offsetMax = Vector2.zero;

        // --- Panel Groupe Expérimental ---
        // Panel élargi vers le bas pour contenir les 3 boutons + 2 toggles
        GameObject groupPanel = CreateUIObj("GroupPanel", _buttonContainer.transform);
        RectTransform gpRt = groupPanel.GetComponent<RectTransform>();
        gpRt.anchorMin = new Vector2(0.05f, 0.28f);
        gpRt.anchorMax = new Vector2(0.95f, 0.82f);
        gpRt.offsetMin = Vector2.zero;
        gpRt.offsetMax = Vector2.zero;

        Text groupTitle = CreateText(groupPanel.transform, "GroupTitle",
            LocalizationManager.Get("menu.dda.title"), 14, _accentColor, TextAnchor.MiddleLeft);
        RectTransform gtRt = groupTitle.GetComponent<RectTransform>();
        gtRt.anchorMin = new Vector2(0f, 0.89f);
        gtRt.anchorMax = new Vector2(1f, 1f);
        gtRt.offsetMin = new Vector2(6, 0);
        gtRt.offsetMax = Vector2.zero;

        // 3 preset group buttons — occupent la moitié haute du panel
        string[] groupKeys = { "menu.group.emotion", "menu.group.behavior", "menu.group.combined" };
        float[] btnMinX = { 0.01f, 0.34f, 0.67f };
        float[] btnMaxX = { 0.32f, 0.65f, 0.99f };

        for (int g = 0; g < 3; g++)
        {
            int groupIdx = g;
            GameObject btnObj = CreateUIObj($"GroupBtn{g}", groupPanel.transform);
            RectTransform bRt = btnObj.GetComponent<RectTransform>();
            bRt.anchorMin = new Vector2(btnMinX[g], 0.50f);
            bRt.anchorMax = new Vector2(btnMaxX[g], 0.87f);
            bRt.offsetMin = bRt.offsetMax = Vector2.zero;

            bool isSel = g == _selectedGroup;
            Image bImg = btnObj.AddComponent<Image>();
            bImg.color = isSel
                ? new Color(_accentColor.r, _accentColor.g, _accentColor.b, 0.20f)
                : _panelBg;
            _groupBtnImgs[g] = bImg;

            Outline bOut = btnObj.AddComponent<Outline>();
            bOut.effectColor = new Color(_accentColor.r, _accentColor.g, _accentColor.b,
                isSel ? 0.85f : 0.25f);
            bOut.effectDistance = new Vector2(1, 1);

            Button btn = btnObj.AddComponent<Button>();
            btn.onClick.AddListener(() => AudioManager.Play("ui_click"));
            btn.onClick.AddListener(() => SelectGroup(groupIdx));
            _groupBtns[g] = btn;

            Text bTxt = CreateText(btnObj.transform, "Lbl",
                LocalizationManager.Get(groupKeys[g]),
                12, isSel ? _accentColor : _subtitleColor,
                TextAnchor.MiddleCenter);
            RectTransform tRt2 = bTxt.GetComponent<RectTransform>();
            tRt2.anchorMin = Vector2.zero; tRt2.anchorMax = Vector2.one;
            tRt2.offsetMin = new Vector2(4, 4); tRt2.offsetMax = new Vector2(-4, -4);
        }

        // Toggles internes — non affichés, contrôlés par SelectGroup()
        _tglCamera   = CreateHiddenToggle();
        _tglAccuracy = CreateHiddenToggle();
        _tglDamage   = CreateHiddenToggle();
        _tglTTK      = CreateHiddenToggle();
        SelectGroup(_selectedGroup);

        // TopDown et NewPlayer dans la moitié basse du panel
        _tglTopDown = CreateToggle(groupPanel.transform, "TglTopDown",
            LocalizationManager.Get("menu.topdown"), 0.26f);
        _tglTopDown.isOn = false;

        _tglNewPlayer = CreateToggle(groupPanel.transform, "TglNewPlayer",
            LocalizationManager.Get("menu.newplayer"), 0.10f);
        _tglNewPlayer.isOn = false;

        // Bouton 1 : Jouer
        _btnPlay = CreateButton(_buttonContainer.transform, "BtnPlay",
            LocalizationManager.Get("menu.play"), _accentColor, 0.17f, 0.27f);
        _btnPlay.onClick.AddListener(OnPlayClicked);

        // Bouton 2 : Comment jouer
        _btnHowTo = CreateButton(_buttonContainer.transform, "BtnHowTo",
            LocalizationManager.Get("menu.howto"), _accentDim, 0.09f, 0.16f);
        _btnHowTo.onClick.AddListener(OnHowToClicked);

        // Bouton 3 : Quitter
        _btnQuit = CreateButton(_buttonContainer.transform, "BtnQuit",
            LocalizationManager.Get("menu.quit"), _dangerColor, 0.01f, 0.08f);
        _btnQuit.onClick.AddListener(OnQuit);
    }

    // ─── HOW-TO-PLAY OVERLAY ───

    private void BuildHowToOverlay(Transform parent)
    {
        _howToOverlay = CreateUIObj("HowToOverlay", parent);
        Image dim = _howToOverlay.AddComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.85f);
        RectTransform ort = _howToOverlay.GetComponent<RectTransform>();
        ort.anchorMin = Vector2.zero;
        ort.anchorMax = Vector2.one;
        ort.offsetMin = Vector2.zero;
        ort.offsetMax = Vector2.zero;

        // Panneau central
        GameObject panel = CreateUIObj("Panel", _howToOverlay.transform);
        Image panelImg = panel.AddComponent<Image>();
        panelImg.color = _panelBg;
        RectTransform prt = panel.GetComponent<RectTransform>();
        prt.anchorMin = new Vector2(0.18f, 0.12f);
        prt.anchorMax = new Vector2(0.82f, 0.88f);
        prt.offsetMin = Vector2.zero;
        prt.offsetMax = Vector2.zero;

        Outline panelOutline = panel.AddComponent<Outline>();
        panelOutline.effectColor = new Color(_accentColor.r, _accentColor.g, _accentColor.b, 0.4f);
        panelOutline.effectDistance = new Vector2(2, 2);

        // Titre
        Text title = CreateText(panel.transform, "Title",
            LocalizationManager.Get("howto.title"),
            38, _accentColor, TextAnchor.MiddleCenter);
        title.fontStyle = FontStyle.Bold;
        RectTransform trt = title.GetComponent<RectTransform>();
        trt.anchorMin = new Vector2(0.05f, 0.85f);
        trt.anchorMax = new Vector2(0.95f, 0.96f);
        trt.offsetMin = Vector2.zero;
        trt.offsetMax = Vector2.zero;

        // Sous-titre
        Text sub = CreateText(panel.transform, "Sub",
            LocalizationManager.Get("howto.subtitle"),
            15, _subtitleColor, TextAnchor.MiddleCenter);
        RectTransform srt = sub.GetComponent<RectTransform>();
        srt.anchorMin = new Vector2(0.05f, 0.79f);
        srt.anchorMax = new Vector2(0.95f, 0.84f);
        srt.offsetMin = Vector2.zero;
        srt.offsetMax = Vector2.zero;

        // Liste de contrôles
        AddControlRow(
            panel.transform,
            "WASD",
            LocalizationManager.Get("howto.move"),
            0.66f
        );
        AddControlRow(
            panel.transform,
            "MOUSE",
            LocalizationManager.Get("howto.look"),
            0.57f
        );
        AddControlRow(
            panel.transform,
            LocalizationManager.Get("howto.key.leftclick"),
            LocalizationManager.Get("howto.fire"),
            0.48f
        );
        AddControlRow(
            panel.transform,
            "SPACE",
            LocalizationManager.Get("howto.jump"),
            0.39f
        );
        AddControlRow(
            panel.transform,
            "C",
            LocalizationManager.Get("howto.cam"),
            0.30f
        );
        AddControlRow(
            panel.transform,
            "ESC",
            LocalizationManager.Get("howto.pause"),
            0.21f
        );
        AddControlRow(
            panel.transform,
            "F3",
            LocalizationManager.Get("howto.debug"),
            0.12f
        );

        // Bouton Fermer
        Button btnClose = CreateButton(panel.transform, "BtnClose",
            LocalizationManager.Get("howto.close"), _accentColor, 0.02f, 0.09f);
        RectTransform crt = btnClose.GetComponent<RectTransform>();
        crt.anchorMin = new Vector2(0.32f, 0.02f);
        crt.anchorMax = new Vector2(0.68f, 0.09f);
        crt.offsetMin = Vector2.zero;
        crt.offsetMax = Vector2.zero;
        btnClose.onClick.AddListener(() => _howToOverlay.SetActive(false));

        _howToOverlay.SetActive(false);
    }

    private void AddControlRow(Transform parent, string keyLabel, string action, float anchorY)
    {
        // Touche (badge à gauche)
        GameObject keyObj = CreateUIObj("Key_" + keyLabel, parent);
        Image keyBg = keyObj.AddComponent<Image>();
        keyBg.color = new Color(_accentColor.r, _accentColor.g, _accentColor.b, 0.12f);
        Outline keyOutline = keyObj.AddComponent<Outline>();
        keyOutline.effectColor = new Color(_accentColor.r, _accentColor.g, _accentColor.b, 0.5f);
        keyOutline.effectDistance = new Vector2(1, 1);
        RectTransform krt = keyObj.GetComponent<RectTransform>();
        krt.anchorMin = new Vector2(0.10f, anchorY);
        krt.anchorMax = new Vector2(0.34f, anchorY + 0.06f);
        krt.offsetMin = Vector2.zero;
        krt.offsetMax = Vector2.zero;

        Text keyTxt = CreateText(keyObj.transform, "Lbl", keyLabel,
            18, _accentColor, TextAnchor.MiddleCenter);
        keyTxt.fontStyle = FontStyle.Bold;
        RectTransform ktRt = keyTxt.GetComponent<RectTransform>();
        ktRt.anchorMin = Vector2.zero;
        ktRt.anchorMax = Vector2.one;
        ktRt.offsetMin = Vector2.zero;
        ktRt.offsetMax = Vector2.zero;

        // Description (à droite)
        Text desc = CreateText(parent, "Desc_" + keyLabel, action,
            18, _textColor, TextAnchor.MiddleLeft);
        RectTransform drt = desc.GetComponent<RectTransform>();
        drt.anchorMin = new Vector2(0.38f, anchorY);
        drt.anchorMax = new Vector2(0.92f, anchorY + 0.06f);
        drt.offsetMin = Vector2.zero;
        drt.offsetMax = Vector2.zero;
    }

    private void OnNicknameChanged(string value)
    {
        if (_nickWarningText == null) return;
        int len = value.Length;
        if (len >= MaxNicknameLength)
        {
            _nickWarningText.text = LocalizationManager.Get("menu.nickname.limit");
        }
        else if (len >= MaxNicknameLength - 5)
        {
            _nickWarningText.text = LocalizationManager.Format("menu.nickname.near", MaxNicknameLength - len);
        }
        else
        {
            _nickWarningText.text = "";
        }
    }

    private void OnHowToClicked()
    {
        if (_howToOverlay == null) return;
        _howToOverlay.SetActive(true);
        _howToOverlay.transform.SetAsLastSibling();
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
            LocalizationManager.Get("menu.status.ready"),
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
            LocalizationManager.Get("menu.consent"),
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
            LocalizationManager.Get("menu.footer"),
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

        // Persist top-down camera mode — read by CameraStateController on scene load.
        PlayerPrefs.SetInt("TopDownMode", _tglTopDown != null && _tglTopDown.isOn ? 1 : 0);

        // Persist experiment group for reference (0=Emotion, 1=Behavior, 2=Combined).
        PlayerPrefs.SetInt("ExperimentGroup", _selectedGroup);

        // "Demarrer comme nouveau joueur" : flag one-shot lu par PddaApiClient
        // a la prochaine /start_session pour regenerer le device_id local et
        // forcer la creation cote serveur (force_new=true).
        bool isNewPlayer = _tglNewPlayer != null && _tglNewPlayer.isOn;
        PlayerPrefs.SetInt("ForceNewPlayer", isNewPlayer ? 1 : 0);
        PlayerPrefs.Save();

        // _sessionInitialized persists across scene loads. Reset it so the next
        // /start_session is NOT treated as is_restart — otherwise force_new is
        // ignored and calibration never triggers for the second new-player test.
        if (isNewPlayer)
            PddaApiClient.ResetSessionFlag();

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

        string statusKey = withCamera ? "status.starting.cam" : "status.starting.nocam";
        UpdateStatus(LocalizationManager.Get(statusKey), _accentColor);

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

        UpdateStatus(LocalizationManager.Get("status.ready"), _accentColor);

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

        UpdateStatus(LocalizationManager.Format("status.error", error), _dangerColor);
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
        if (_btnHowTo != null) _btnHowTo.interactable = interactable;
        if (_btnQuit != null) _btnQuit.interactable = interactable;
        if (_tglNewPlayer != null) _tglNewPlayer.interactable = interactable;
        if (_tglTopDown  != null) _tglTopDown.interactable  = interactable;
        for (int i = 0; i < _groupBtns.Length; i++)
            if (_groupBtns[i] != null) _groupBtns[i].interactable = interactable;
    }

    // ─── FABRIQUE UI ───

    /// <summary>Applique le preset de groupe et met à jour les boutons visuellement.</summary>
    private void SelectGroup(int groupIdx)
    {
        _selectedGroup = groupIdx;

        // Émotion=0 : caméra ON, stats OFF
        // Comportement=1 : caméra OFF, stats ON
        // Combiné=2 : tout ON
        bool cam = groupIdx != 1;
        bool stats = groupIdx != 0;
        if (_tglCamera   != null) _tglCamera.isOn   = cam;
        if (_tglAccuracy != null) _tglAccuracy.isOn  = stats;
        if (_tglDamage   != null) _tglDamage.isOn    = stats;
        if (_tglTTK      != null) _tglTTK.isOn       = stats;

        // Mettre à jour les couleurs des boutons
        Color selBg   = new Color(_accentColor.r, _accentColor.g, _accentColor.b, 0.25f);
        Color unselBg = _panelBg;
        for (int i = 0; i < 3; i++)
        {
            if (_groupBtnImgs[i] == null) continue;
            bool sel = i == groupIdx;
            _groupBtnImgs[i].color = sel ? selBg : unselBg;
            Outline o = _groupBtnImgs[i].GetComponent<Outline>();
            if (o != null)
                o.effectColor = new Color(_accentColor.r, _accentColor.g, _accentColor.b,
                    sel ? 0.85f : 0.25f);
            Text lbl = _groupBtnImgs[i].GetComponentInChildren<Text>();
            if (lbl != null) lbl.color = sel ? _accentColor : _subtitleColor;
        }
    }

    /// <summary>Crée un Toggle invisible (pas de parent UI) utilisé uniquement comme valeur.</summary>
    private Toggle CreateHiddenToggle()
    {
        GameObject obj = new GameObject("HiddenToggle");
        obj.transform.SetParent(transform, false);
        obj.SetActive(false);
        return obj.AddComponent<Toggle>();
    }

    private Toggle CreateToggle(Transform parent, string name, string label, float anchorY)
    {
        GameObject toggleObj = CreateUIObj(name, parent);
        RectTransform rt = toggleObj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.1f, anchorY);
        rt.anchorMax = new Vector2(0.9f, anchorY + 0.12f);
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
        Text txt = CreateText(
            toggleObj.transform,
            "Label",
            label,
            16,
            _textColor,
            TextAnchor.MiddleLeft
        );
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
        txt.font = UIFont.Get();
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
        btn.onClick.AddListener(() => AudioManager.Play("ui_click"));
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
