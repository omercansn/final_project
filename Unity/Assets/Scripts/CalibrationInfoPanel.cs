using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Affiche un panneau d'information centré lorsque le mode calibration est actif.
/// Appelé par PddaApiClient.InitializeSession() quand response.calibrating == true.
/// Se ferme uniquement quand le joueur clique sur "Anladım / Got it".
/// </summary>
public class CalibrationInfoPanel : MonoBehaviour
{
    private static CalibrationInfoPanel _instance;

    /// <summary>Crée et affiche le panneau. Sans effet si déjà visible.</summary>
    public static void Show()
    {
        if (_instance != null) return;
        GameObject go = new GameObject("CalibrationInfoPanel");
        _instance = go.AddComponent<CalibrationInfoPanel>();
    }

    private void Start()
    {
        BuildPanel();
    }

    private void OnDestroy()
    {
        if (_instance == this) _instance = null;
    }

    private void BuildPanel()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        // ── Canvas ──
        GameObject canvasObj = new GameObject("CalibInfoCanvas");
        canvasObj.transform.SetParent(transform, false);
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 600;
        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        canvasObj.AddComponent<GraphicRaycaster>();

        // ── Fond semi-transparent ──
        GameObject dimObj = new GameObject("Dim");
        dimObj.transform.SetParent(canvasObj.transform, false);
        Image dimImg = dimObj.AddComponent<Image>();
        dimImg.color = new Color(0f, 0f, 0f, 0.55f);
        RectTransform dimRt = dimObj.GetComponent<RectTransform>();
        dimRt.anchorMin = Vector2.zero;
        dimRt.anchorMax = Vector2.one;
        dimRt.offsetMin = dimRt.offsetMax = Vector2.zero;

        // ── Panneau central ──
        GameObject panelObj = new GameObject("Panel");
        panelObj.transform.SetParent(canvasObj.transform, false);
        Image panelImg = panelObj.AddComponent<Image>();
        panelImg.color = new Color(0.04f, 0.04f, 0.10f, 0.97f);
        Outline panelOutline = panelObj.AddComponent<Outline>();
        panelOutline.effectColor = new Color(0f, 0.85f, 0.65f, 0.55f);
        panelOutline.effectDistance = new Vector2(2, 2);
        RectTransform panelRt = panelObj.GetComponent<RectTransform>();
        panelRt.anchorMin = new Vector2(0.3f, 0.3f);
        panelRt.anchorMax = new Vector2(0.7f, 0.75f);
        panelRt.offsetMin = panelRt.offsetMax = Vector2.zero;

        // ── Ligne décorative en haut ──
        AddDivider(panelObj.transform, new Vector2(0.08f, 0.88f), new Vector2(0.92f, 0.895f));

        // ── Titre ──
        AddText(panelObj.transform, "Title",
            LocalizationManager.Get("calib.panel.title"),
            28, new Color(0f, 0.85f, 0.65f, 1f), FontStyle.Bold,
            new Vector2(0.05f, 0.76f), new Vector2(0.95f, 0.89f));

        // ── Corps ──
        AddText(panelObj.transform, "Body",
            LocalizationManager.Get("calib.panel.body"),
            17, new Color(0.82f, 0.87f, 0.92f, 1f), FontStyle.Normal,
            new Vector2(0.07f, 0.22f), new Vector2(0.93f, 0.75f));

        // ── Ligne décorative en bas ──
        AddDivider(panelObj.transform, new Vector2(0.08f, 0.175f), new Vector2(0.92f, 0.19f));

        // ── Bouton OK ──
        GameObject btnObj = new GameObject("BtnOk");
        btnObj.transform.SetParent(panelObj.transform, false);
        Image btnBg = btnObj.AddComponent<Image>();
        btnBg.color = new Color(0.04f, 0.04f, 0.10f, 1f);
        Outline btnOutline = btnObj.AddComponent<Outline>();
        btnOutline.effectColor = new Color(0f, 0.85f, 0.65f, 0.7f);
        btnOutline.effectDistance = new Vector2(1, 1);
        RectTransform btnRt = btnObj.GetComponent<RectTransform>();
        btnRt.anchorMin = new Vector2(0.25f, 0.04f);
        btnRt.anchorMax = new Vector2(0.75f, 0.155f);
        btnRt.offsetMin = btnRt.offsetMax = Vector2.zero;

        Button btn = btnObj.AddComponent<Button>();
        ColorBlock cb = btn.colors;
        cb.normalColor    = new Color(0.04f, 0.04f, 0.10f, 1f);
        cb.highlightedColor = new Color(0f, 0.85f, 0.65f, 0.18f);
        cb.pressedColor   = new Color(0f, 0.85f, 0.65f, 0.30f);
        cb.fadeDuration   = 0.1f;
        btn.colors = cb;
        btn.onClick.AddListener(OnOkClicked);

        AddText(btnObj.transform, "Label",
            LocalizationManager.Get("calib.panel.ok"),
            18, new Color(0f, 0.85f, 0.65f, 1f), FontStyle.Bold,
            Vector2.zero, Vector2.one);
    }

    private void OnOkClicked()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        Destroy(gameObject);
    }

    // ── Helpers ──

    private static void AddText(Transform parent, string name, string content,
        int size, Color color, FontStyle style, Vector2 anchorMin, Vector2 anchorMax)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        Text t = obj.AddComponent<Text>();
        t.text = content;
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.fontSize = size;
        t.color = color;
        t.fontStyle = style;
        t.alignment = TextAnchor.MiddleCenter;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        RectTransform rt = obj.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    private static void AddDivider(Transform parent, Vector2 anchorMin, Vector2 anchorMax)
    {
        GameObject line = new GameObject("Divider");
        line.transform.SetParent(parent, false);
        Image img = line.AddComponent<Image>();
        img.color = new Color(0f, 0.85f, 0.65f, 0.25f);
        RectTransform rt = line.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }
}
