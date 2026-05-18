using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Overlay développeur affichant l'état PDDA en direct : sigma, action du contrôleur,
/// paramètres de difficulté, précision, dégâts, valence. Basculé avec F3.
///
/// S'initialise automatiquement dans toute scène de jeu (pas dans MainMenu /
/// CalibrationScene) pour pouvoir être consulté en cours de test sans câblage manuel.
/// Masqué par défaut ; seul l'indicateur "[F3] Debug" en bas à droite est visible.
/// </summary>
public class SigmaDebugOverlay : MonoBehaviour
{
    private static readonly string[] _excludedScenes = { "MainMenu", "CalibrationScene" };

    private GameObject _panel;
    private Text _textBig;
    private Text _hint;
    private bool _visible = false;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoInit()
    {
        string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        foreach (var s in _excludedScenes) if (scene == s) return;

        if (FindFirstObjectByType<SigmaDebugOverlay>() != null) return;

        GameObject go = new GameObject("SigmaDebugOverlay");
        go.AddComponent<SigmaDebugOverlay>();
    }

    private void Start()
    {
        BuildUI();
    }

    private void Update()
    {
        if (Keyboard.current != null && Keyboard.current.f3Key.wasPressedThisFrame)
        {
            _visible = !_visible;
            if (_panel != null) _panel.SetActive(_visible);
        }

        if (!_visible || _textBig == null) return;
        _textBig.text = BuildText();
    }

    private string BuildText()
    {
        var meta = PddaApiClient.LastMeta;
        var tc = GameplayTelemetryCollector.Instance;

        string sigmaStr = meta != null ? meta.sigma.ToString("F3") : "n/a";
        string actStr = "-";
        string ctrlStr = "-";
        string diffStr = "-";
        string rewStr = "-";
        if (meta != null)
        {
            if (!string.IsNullOrEmpty(meta.action))
            {
                actStr = meta.action;
            }
            if (!string.IsNullOrEmpty(meta.controller))
            {
                ctrlStr = meta.controller;
            }
            diffStr = $"d_idx={meta.diff_idx} s_idx={meta.state_idx}";
            rewStr = meta.reward.ToString("F2");
        }

        // Bandes σ : <0.35 verte (low), 0.35-0.65 jaune (flow), >0.65 rouge (high)
        string zone = "-";
        if (meta != null)
        {
            if (meta.sigma < 0.35f)
            {
                zone = $"<color=#80FF80>{LocalizationManager.Get("stress.zone.low")}</color>";
            }
            else if (meta.sigma > 0.65f)
            {
                zone = $"<color=#FF8080>{LocalizationManager.Get("stress.zone.high")}</color>";
            }
            else
            {
                zone = $"<color=#FFD060>{LocalizationManager.Get("stress.zone.flow")}</color>";
            }
        }

        string acc = tc != null ? (tc.SessionAccuracy * 100f).ToString("F1") + "%" : "-";
        string shots = tc != null ? $"{tc.SessionShotsHit}/{tc.SessionShotsFired}" : "-";
        string dmg = tc != null ? tc.SessionDamageTaken.ToString("F0") : "-";
        string ttk = tc != null ? tc.SessionAvgTtk.ToString("F2") + "s" : "-";
        string kills = tc != null ? tc.SessionKills.ToString() : "-";
        string surv = tc != null ? tc.TotalSurvivalTime.ToString("F0") + "s" : "-";

        return string.Join(
            "\n",
            $"<b>{LocalizationManager.Get("debug.title")}</b>  [{ctrlStr}]",
            $"{LocalizationManager.Get("debug.sigma")} = {sigmaStr}   "
            + $"{LocalizationManager.Get("debug.zone")} = {zone}",
            $"{LocalizationManager.Get("debug.action")} = {actStr}   "
            + $"{LocalizationManager.Get("debug.reward")} = {rewStr}",
            diffStr,
            $"",
            $"<b>{LocalizationManager.Get("debug.session")}</b>",
            $"{LocalizationManager.Get("debug.acc")} = {acc}   "
            + $"{LocalizationManager.Get("debug.shots")} = {shots}",
            $"{LocalizationManager.Get("debug.kills")} = {kills}   "
            + $"{LocalizationManager.Get("debug.ttk")} = {ttk}",
            $"{LocalizationManager.Get("debug.dmg")} = {dmg}   "
            + $"{LocalizationManager.Get("debug.surv")} = {surv}"
        );
    }

    private void BuildUI()
    {
        GameObject canvasObj = new GameObject("DebugCanvas");
        canvasObj.transform.SetParent(transform, false);
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 200;
        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        canvasObj.AddComponent<GraphicRaycaster>();

        // Indicateur toujours visible (bas à droite, discret)
        GameObject hintObj = new GameObject("DebugHint");
        hintObj.transform.SetParent(canvasObj.transform, false);
        _hint = hintObj.AddComponent<Text>();
        _hint.text = LocalizationManager.Get("debug.hint");
        LocalizationManager.OnLanguageChanged += () =>
        {
            if (_hint != null)
            {
                _hint.text = LocalizationManager.Get("debug.hint");
            }
        };
        _hint.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        _hint.fontSize = 14;
        _hint.alignment = TextAnchor.UpperRight;
        _hint.color = new Color(1f, 1f, 1f, 0.45f);
        RectTransform hRt = hintObj.GetComponent<RectTransform>();
        hRt.anchorMin = new Vector2(1, 1);
        hRt.anchorMax = new Vector2(1, 1);
        hRt.pivot = new Vector2(1, 1);
        hRt.anchoredPosition = new Vector2(-15, -15);
        hRt.sizeDelta = new Vector2(120, 22);

        // Panneau masqué (basculé par F3)
        _panel = new GameObject("DebugPanel");
        _panel.transform.SetParent(canvasObj.transform, false);
        Image bg = _panel.AddComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.65f);
        RectTransform pRt = _panel.GetComponent<RectTransform>();
        pRt.anchorMin = new Vector2(1, 1);
        pRt.anchorMax = new Vector2(1, 1);
        pRt.pivot = new Vector2(1, 1);
        pRt.anchoredPosition = new Vector2(-15, -45);
        pRt.sizeDelta = new Vector2(360, 230);

        GameObject txtObj = new GameObject("Text");
        txtObj.transform.SetParent(_panel.transform, false);
        _textBig = txtObj.AddComponent<Text>();
        _textBig.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        _textBig.fontSize = 14;
        _textBig.alignment = TextAnchor.UpperLeft;
        _textBig.supportRichText = true;
        _textBig.color = Color.white;
        RectTransform tRt = txtObj.GetComponent<RectTransform>();
        tRt.anchorMin = Vector2.zero;
        tRt.anchorMax = Vector2.one;
        tRt.offsetMin = new Vector2(10, 8);
        tRt.offsetMax = new Vector2(-10, -8);

        _panel.SetActive(false);
    }
}
