using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Gère la CalibrationScene : affiche un compte à rebours de 60 secondes pendant
/// que Python capture le profil facial du joueur, puis charge SampleScene.
/// S'initialise automatiquement via RuntimeInitializeOnLoadMethod — aucune
/// configuration manuelle de scène requise.
/// </summary>
public class CalibrationSceneManager : MonoBehaviour
{
#if UNITY_EDITOR
    private float _timer = 5f;
#else
    private float _timer = 60f;
#endif
    private Text _countdownText;
    private bool _loadingStarted = false;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoInit()
    {
        if (SceneManager.GetActiveScene().name == "CalibrationScene")
        {
            // N'instancier que si absent (gère les rechargements de domaine)
            if (FindFirstObjectByType<CalibrationSceneManager>() == null)
            {
                GameObject go = new GameObject("CalibrationSceneManager");
                go.AddComponent<CalibrationSceneManager>();
            }
        }
    }

    private void Start()
    {
        BuildUI();
    }

    private void Update()
    {
        if (_loadingStarted) return;
        
        _timer -= Time.deltaTime;

        if (_countdownText != null)
            _countdownText.text = Mathf.CeilToInt(Mathf.Max(0f, _timer)).ToString();

        if (_timer <= 0f)
        {
            _loadingStarted = true;
            // Réinitialiser le flag de session pour que SampleScene lance
            // un nouveau /start_session (le visage est déjà enregistré).
            PddaApiClient.ResetSessionFlag();
            SceneManager.LoadScene("SampleScene");
        }
    }

    private void BuildUI()
    {
        GameObject canvasObj = new GameObject("CalibrationCanvas");
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;
        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        canvasObj.AddComponent<GraphicRaycaster>();

        // Fond sombre plein écran
        GameObject bg = new GameObject("Background");
        bg.transform.SetParent(canvasObj.transform, false);
        Image bgImg = bg.AddComponent<Image>();
        bgImg.color = new Color(0.18f, 0.04f, 0.28f, 1f);
        RectTransform bgRt = bg.GetComponent<RectTransform>();
        bgRt.anchorMin = Vector2.zero;
        bgRt.anchorMax = Vector2.one;
        bgRt.offsetMin = bgRt.offsetMax = Vector2.zero;

        // Titre
        AddLabel(canvasObj.transform, "CalibrationTitle",
            LocalizationManager.Get("calib.title"), 36, Color.white,
            new Vector2(0, 120), new Vector2(700, 60));

        // Ligne d'instruction
        AddLabel(canvasObj.transform, "Instruction",
            LocalizationManager.Get("calib.instr1"), 20,
            new Color(0.8f, 0.8f, 0.8f), new Vector2(0, 40), new Vector2(800, 40));

        AddLabel(canvasObj.transform, "Instruction2",
            LocalizationManager.Get("calib.instr2"), 18,
            new Color(0.65f, 0.65f, 0.65f), new Vector2(0, -5), new Vector2(800, 35));

        // Chiffre du compte à rebours
        GameObject cdObj = new GameObject("Countdown");
        cdObj.transform.SetParent(canvasObj.transform, false);
        _countdownText = cdObj.AddComponent<Text>();
        _countdownText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        _countdownText.fontSize = 72;
        _countdownText.alignment = TextAnchor.MiddleCenter;
        _countdownText.color = Color.green;
        RectTransform cdRt = cdObj.GetComponent<RectTransform>();
        cdRt.anchoredPosition = new Vector2(0, -100);
        cdRt.sizeDelta = new Vector2(200, 90);

        // Indication de bas de page
        AddLabel(canvasObj.transform, "Footer",
            LocalizationManager.Get("calib.footer"), 14,
            new Color(0.5f, 0.5f, 0.5f), new Vector2(0, -200), new Vector2(800, 30));
    }

    private static void AddLabel(Transform parent, string objName, string content,
        int fontSize, Color color, Vector2 pos, Vector2 size)
    {
        GameObject obj = new GameObject(objName);
        obj.transform.SetParent(parent, false);
        Text t = obj.AddComponent<Text>();
        t.text = content;
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.fontSize = fontSize;
        t.alignment = TextAnchor.MiddleCenter;
        t.color = color;
        RectTransform rt = obj.GetComponent<RectTransform>();
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }
}
