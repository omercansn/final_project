using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Top-right "KILLS: N" counter. Reads cumulative session kills directly
/// from GameplayTelemetryCollector. Self-bootstraps; no scene wiring needed.
/// </summary>
public class HUDKillCounter : MonoBehaviour
{
    private static readonly string[] _excludedScenes = { "MainMenu", "CalibrationScene" };

    private Text _label;
    private int _lastShown = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoInit()
    {
        string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        foreach (var s in _excludedScenes) if (scene == s) return;
        if (FindFirstObjectByType<HUDKillCounter>() != null) return;
        new GameObject("HUDKillCounter").AddComponent<HUDKillCounter>();
    }

    private void Start()
    {
        BuildUI();
        LocalizationManager.OnLanguageChanged += () => _lastShown = -1;
    }

    private void Update()
    {
        if (_label == null) return;
        var tc = GameplayTelemetryCollector.Instance;
        int kills = tc != null ? tc.SessionKills : 0;
        if (kills != _lastShown)
        {
            _label.text = $"{LocalizationManager.Get("hud.kills")}  {kills:000}";
            _lastShown = kills;
        }
    }

    private void BuildUI()
    {
        GameObject canvasObj = new GameObject("KillCounterCanvas");
        canvasObj.transform.SetParent(transform, false);
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 90;
        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;

        // Subtle background card
        GameObject card = new GameObject("Card", typeof(RectTransform));
        card.transform.SetParent(canvasObj.transform, false);
        Image cardImg = card.AddComponent<Image>();
        cardImg.color = new Color(0f, 0f, 0f, 0.45f);
        RectTransform crt = card.GetComponent<RectTransform>();
        crt.anchorMin = new Vector2(1, 1);
        crt.anchorMax = new Vector2(1, 1);
        crt.pivot = new Vector2(1, 1);
        crt.anchoredPosition = new Vector2(-15, -15);
        crt.sizeDelta = new Vector2(150, 36);

        // Label text
        GameObject txt = new GameObject("Label", typeof(RectTransform));
        txt.transform.SetParent(card.transform, false);
        _label = txt.AddComponent<Text>();
        _label.text = $"{LocalizationManager.Get("hud.kills")}  000";
        _label.font = Font.CreateDynamicFontFromOSFont("Consolas", 18);
        _label.fontSize = 18;
        _label.alignment = TextAnchor.MiddleCenter;
        _label.color = new Color(0.9f, 1f, 0.9f, 0.95f);
        RectTransform trt = txt.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = trt.offsetMax = Vector2.zero;
    }
}
