using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Gère l'affichage de l'écran de fin de partie (mort).
/// </summary>
public class HUDDeathScreen : MonoBehaviour
{
    private GameObject deathPanel;
    private Text deathStatsText;
    private Text deathRestartText;
    private Color dangerColor;
    private Color accentColor;

    public void Initialize(Transform parent, Color danger, Color accent)
    {
        dangerColor = danger;
        accentColor = accent;

        deathPanel = new GameObject("DeathScreen", typeof(RectTransform));
        deathPanel.transform.SetParent(parent, false);
        RectTransform drt = deathPanel.GetComponent<RectTransform>();
        drt.anchorMin = Vector2.zero;
        drt.anchorMax = Vector2.one;
        drt.offsetMin = drt.offsetMax = Vector2.zero;

        Image bg = deathPanel.AddComponent<Image>();
        bg.color = new Color(0.02f, 0f, 0.05f, 0.85f);

        Text deathTitleText = CreateTextElement(deathPanel.transform, "DeathTitle", "SESSION TERMINEE", 36, dangerColor, TextAnchor.MiddleCenter);
        RectTransform ttRt = deathTitleText.GetComponent<RectTransform>();
        ttRt.anchorMin = new Vector2(0.1f, 0.55f);
        ttRt.anchorMax = new Vector2(0.9f, 0.7f);
        ttRt.offsetMin = ttRt.offsetMax = Vector2.zero;

        deathStatsText = CreateTextElement(deathPanel.transform, "DeathStats", "", 18, new Color(0.8f, 0.85f, 0.9f, 1f), TextAnchor.MiddleCenter);
        RectTransform dsRt = deathStatsText.GetComponent<RectTransform>();
        dsRt.anchorMin = new Vector2(0.15f, 0.35f);
        dsRt.anchorMax = new Vector2(0.85f, 0.55f);
        dsRt.offsetMin = dsRt.offsetMax = Vector2.zero;

        deathRestartText = CreateTextElement(deathPanel.transform, "RestartHint", "[ ESPACE ]  ou  [ ENTREE ]  pour recommencer", 14, new Color(accentColor.r, accentColor.g, accentColor.b, 0.7f), TextAnchor.MiddleCenter);
        RectTransform drRt = deathRestartText.GetComponent<RectTransform>();
        drRt.anchorMin = new Vector2(0.2f, 0.22f);
        drRt.anchorMax = new Vector2(0.8f, 0.32f);
        drRt.offsetMin = drRt.offsetMax = Vector2.zero;

        deathPanel.SetActive(false);
    }

    private void Update()
    {
        if (deathPanel == null) return;

        bool isGameOver = GameManager.Instance != null && GameManager.Instance.isGameOver;

        if (isGameOver && !deathPanel.activeSelf)
        {
            deathPanel.SetActive(true);

            float survTime = GameManager.Instance != null ? GameManager.Instance.survivalTime : 0f;
            int min = Mathf.FloorToInt(survTime / 60f);
            int sec = Mathf.FloorToInt(survTime % 60f);

            deathStatsText.text = $"Temps de survie : {min:00}:{sec:00}\n";
        }
        else if (!isGameOver && deathPanel.activeSelf)
        {
            deathPanel.SetActive(false);
        }

        if (deathPanel.activeSelf && deathRestartText != null)
        {
            float alpha = Mathf.PingPong(Time.time * 1.5f, 1f) * 0.6f + 0.3f;
            Color c = deathRestartText.color;
            c.a = alpha;
            deathRestartText.color = c;
        }
    }

    private Text CreateTextElement(Transform parent, string name, string content, int fontSize, Color color, TextAnchor alignment)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform));
        obj.transform.SetParent(parent, false);
        Text txt = obj.AddComponent<Text>();
        txt.text = content;
        txt.font = Font.CreateDynamicFontFromOSFont("Consolas", fontSize);
        txt.color = color;
        txt.alignment = alignment;
        txt.horizontalOverflow = HorizontalWrapMode.Overflow;
        txt.verticalOverflow = VerticalWrapMode.Overflow;
        return txt;
    }
}
