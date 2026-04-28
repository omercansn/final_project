using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Gère l'affichage du chronomètre de survie.
/// </summary>
public class HUDSurvivalTimer : MonoBehaviour
{
    private Text survivalTimerText;

    public void Initialize(Transform parent, Color accentColor, Color panelBgColor)
    {
        GameObject container = new GameObject("SurvivalTimer", typeof(RectTransform));
        container.transform.SetParent(parent, false);
        RectTransform crt = container.GetComponent<RectTransform>();
        crt.anchorMin = crt.anchorMax = new Vector2(0, 1);
        crt.pivot = new Vector2(0, 1);
        crt.anchoredPosition = new Vector2(30, -20);
        crt.sizeDelta = new Vector2(200, 50);

        Image bg = container.AddComponent<Image>();
        bg.color = panelBgColor;

        GameObject txtObj = new GameObject("TimerText", typeof(RectTransform));
        txtObj.transform.SetParent(container.transform, false);
        survivalTimerText = txtObj.AddComponent<Text>();
        survivalTimerText.text = "00:00";
        survivalTimerText.font = Font.CreateDynamicFontFromOSFont("Consolas", 22);
        survivalTimerText.fontSize = 22;
        survivalTimerText.color = accentColor;
        survivalTimerText.alignment = TextAnchor.MiddleCenter;
        survivalTimerText.horizontalOverflow = HorizontalWrapMode.Overflow;
        survivalTimerText.verticalOverflow = VerticalWrapMode.Overflow;

        RectTransform trt = txtObj.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(10, 0);
        trt.offsetMax = new Vector2(-10, 0);
    }

    private void Update()
    {
        if (survivalTimerText == null) return;

        float time = 0f;
        if (GameManager.Instance != null)
            time = GameManager.Instance.survivalTime;

        int minutes = Mathf.FloorToInt(time / 60f);
        int seconds = Mathf.FloorToInt(time % 60f);
        survivalTimerText.text = $"{minutes:00}:{seconds:00}";
    }
}
