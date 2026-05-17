using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Affiche le score cumulé (100 pts par ennemi éliminé) en haut à droite,
/// juste en dessous du compteur de kills. Se crée automatiquement à l'entrée
/// dans toute scène de gameplay.
/// </summary>
public class HUDScoreCounter : MonoBehaviour
{
    private static readonly string[] _excludedScenes = { "MainMenu", "CalibrationScene" };

    private Text _label;
    private int _lastShown = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoInit()
    {
        string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        foreach (var s in _excludedScenes) if (scene == s) return;
        if (FindFirstObjectByType<HUDScoreCounter>() != null) return;
        new GameObject("HUDScoreCounter").AddComponent<HUDScoreCounter>();
    }

    private void Start()
    {
        BuildUI();
    }

    private void Update()
    {
        if (_label == null) return;
        var tc = GameplayTelemetryCollector.Instance;
        int score = tc != null ? tc.SessionScore : 0;
        if (score != _lastShown)
        {
            _label.text = $"SCORE  {score:00000}";
            _lastShown = score;
        }
    }

    private void BuildUI()
    {
        GameObject canvasObj = new GameObject("ScoreCounterCanvas");
        canvasObj.transform.SetParent(transform, false);
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 90;
        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;

        GameObject card = new GameObject("Card", typeof(RectTransform));
        card.transform.SetParent(canvasObj.transform, false);
        Image cardImg = card.AddComponent<Image>();
        cardImg.color = new Color(0f, 0f, 0f, 0.45f);
        RectTransform crt = card.GetComponent<RectTransform>();
        crt.anchorMin = new Vector2(1, 1);
        crt.anchorMax = new Vector2(1, 1);
        crt.pivot = new Vector2(1, 1);
        crt.anchoredPosition = new Vector2(-15, -57);  // juste sous le kill counter
        crt.sizeDelta = new Vector2(150, 36);

        GameObject txt = new GameObject("Label", typeof(RectTransform));
        txt.transform.SetParent(card.transform, false);
        _label = txt.AddComponent<Text>();
        _label.text = "SCORE  00000";
        _label.font = UIFont.Get();
        _label.fontSize = 18;
        _label.alignment = TextAnchor.MiddleCenter;
        _label.color = new Color(1f, 0.85f, 0.3f, 0.95f);
        RectTransform trt = txt.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = trt.offsetMax = Vector2.zero;
    }
}
