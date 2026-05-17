using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

/// <summary>
/// Gère le bouton de sortie vers le menu principal.
/// </summary>
public class HUDQuitButton : MonoBehaviour
{
    public void Initialize(Transform parent, Color panelBgColor)
    {
        GameObject btnObj = new GameObject("QuitButton", typeof(RectTransform));
        btnObj.transform.SetParent(parent, false);
        RectTransform brt = btnObj.GetComponent<RectTransform>();
        brt.anchorMin = brt.anchorMax = new Vector2(0, 1);
        brt.pivot = new Vector2(0, 1);
        brt.anchoredPosition = new Vector2(30, -80);
        brt.sizeDelta = new Vector2(120, 32);

        Image btnBg = btnObj.AddComponent<Image>();
        btnBg.color = panelBgColor;

        Outline btnOutline = btnObj.AddComponent<Outline>();
        btnOutline.effectColor = new Color(1f, 0.25f, 0.2f, 0.35f);
        btnOutline.effectDistance = new Vector2(1, 1);

        Button btn = btnObj.AddComponent<Button>();
        ColorBlock cb = btn.colors;
        cb.normalColor = panelBgColor;
        cb.highlightedColor = new Color(1f, 0.25f, 0.2f, 0.15f);
        cb.pressedColor = new Color(1f, 0.25f, 0.2f, 0.3f);
        cb.fadeDuration = 0.1f;
        btn.colors = cb;
        btn.onClick.AddListener(ReturnToMenu);

        GameObject txtObj = new GameObject("QuitLabel", typeof(RectTransform));
        txtObj.transform.SetParent(btnObj.transform, false);
        Text btnText = txtObj.AddComponent<Text>();
        btnText.text = LocalizationManager.Get("hud.escmenu");
        // Reconstruire l'étiquette lors d'un changement de langue.
        LocalizationManager.OnLanguageChanged += () =>
        {
            if (btnText != null)
            {
                btnText.text = LocalizationManager.Get("hud.escmenu");
            }
        };
        btnText.font = UIFont.Get();
        btnText.fontSize = 12;
        btnText.color = new Color(1f, 0.4f, 0.35f, 0.8f);
        btnText.alignment = TextAnchor.MiddleCenter;
        btnText.horizontalOverflow = HorizontalWrapMode.Overflow;
        btnText.verticalOverflow = VerticalWrapMode.Overflow;

        RectTransform trt = txtObj.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = trt.offsetMax = Vector2.zero;

        // Étiquette de score — juste sous le bouton ESC, mise à jour à chaque frame
        GameObject scoreObj = new GameObject("ScoreLabel", typeof(RectTransform));
        scoreObj.transform.SetParent(parent, false);
        RectTransform srt = scoreObj.GetComponent<RectTransform>();
        srt.anchorMin = srt.anchorMax = new Vector2(0, 1);
        srt.pivot = new Vector2(0, 1);
        srt.anchoredPosition = new Vector2(30, -118);
        srt.sizeDelta = new Vector2(120, 28);

        Image scoreBg = scoreObj.AddComponent<Image>();
        scoreBg.color = panelBgColor;

        GameObject scoreTxtObj = new GameObject("ScoreText", typeof(RectTransform));
        scoreTxtObj.transform.SetParent(scoreObj.transform, false);
        Text scoreText = scoreTxtObj.AddComponent<Text>();
        scoreText.font = UIFont.Get();
        scoreText.fontSize = 12;
        scoreText.color = new Color(1f, 0.85f, 0.3f, 0.9f);
        scoreText.alignment = TextAnchor.MiddleCenter;
        scoreText.text = "SCORE  00000";
        RectTransform strt = scoreTxtObj.GetComponent<RectTransform>();
        strt.anchorMin = Vector2.zero;
        strt.anchorMax = Vector2.one;
        strt.offsetMin = strt.offsetMax = Vector2.zero;

        _scoreText = scoreText;
    }

    private Text _scoreText;
    private int _lastScore = -1;

    private void Update()
    {
        if (_scoreText == null) return;
        var tc = GameplayTelemetryCollector.Instance;
        int score = tc != null ? tc.SessionScore : 0;
        if (score != _lastScore)
        {
            _scoreText.text = $"SCORE  {score:00000}";
            _lastScore = score;
        }
    }

    private void ReturnToMenu()
    {
        if (PddaServerLauncher.Instance != null)
        {
            PddaServerLauncher.Instance.StopServer();
            Destroy(PddaServerLauncher.Instance.gameObject);
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        SceneManager.LoadScene("MainMenu");
    }
}
