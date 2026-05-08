using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Gère l'affichage et l'animation de la barre de vie du joueur.
/// </summary>
public class HUDHealthBar : MonoBehaviour
{
    private Image healthBarFill;
    private Text healthText;
    private float displayedHealth = 100f;
    private float targetHealth = 100f;
    private PlayerHealth playerHealth;
    private Color accentColor;
    private Color warningColor;
    private Color dangerColor;

    public void Initialize(
        Transform parent,
        PlayerHealth healthRef,
        Color accent,
        Color warning,
        Color danger
    )
    {
        playerHealth = healthRef;
        accentColor = accent;
        warningColor = warning;
        dangerColor = danger;

        float barWidth = 280f;
        float barHeight = 14f;
        float margin = 30f;

        GameObject container = new GameObject("HealthBar_Container", typeof(RectTransform));
        container.transform.SetParent(parent, false);
        RectTransform crt = container.GetComponent<RectTransform>();
        crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0, 0);
        crt.anchoredPosition = new Vector2(margin, margin);
        crt.sizeDelta = new Vector2(barWidth + 20, barHeight + 40);

        healthText = CreateTextElement(
            container.transform,
            "HealthLabel",
            "100 / 100",
            13,
            accentColor,
            TextAnchor.MiddleLeft
        );
        RectTransform htRt = healthText.GetComponent<RectTransform>();
        htRt.anchorMin = htRt.anchorMax = new Vector2(0, 1);
        htRt.pivot = new Vector2(0, 1);
        htRt.anchoredPosition = new Vector2(0, 0);
        htRt.sizeDelta = new Vector2(barWidth, 20);

        GameObject bgObj = new GameObject("HealthBar_Bg", typeof(RectTransform));
        bgObj.transform.SetParent(container.transform, false);
        Image healthBarBg = bgObj.AddComponent<Image>();
        healthBarBg.color = new Color(0.15f, 0.15f, 0.2f, 0.85f);
        RectTransform bgRt = bgObj.GetComponent<RectTransform>();
        bgRt.anchorMin = bgRt.anchorMax = bgRt.pivot = new Vector2(0, 0);
        bgRt.anchoredPosition = new Vector2(0, 0);
        bgRt.sizeDelta = new Vector2(barWidth, barHeight);

        GameObject fillObj = new GameObject("HealthBar_Fill", typeof(RectTransform));
        fillObj.transform.SetParent(bgObj.transform, false);
        healthBarFill = fillObj.AddComponent<Image>();
        healthBarFill.color = accentColor;
        RectTransform fillRt = fillObj.GetComponent<RectTransform>();
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = new Vector2(1, 1);
        fillRt.offsetMin = fillRt.offsetMax = Vector2.zero;
        fillRt.pivot = new Vector2(0, 0.5f);

        GameObject border = new GameObject("HealthBar_Border", typeof(RectTransform));
        border.transform.SetParent(container.transform, false);
        Image borderImg = border.AddComponent<Image>();
        borderImg.color = Color.clear;
        Outline outline = border.AddComponent<Outline>();
        outline.effectColor = new Color(
            accentColor.r,
            accentColor.g,
            accentColor.b,
            0.3f
        );
        outline.effectDistance = new Vector2(1, 1);
        RectTransform brt = border.GetComponent<RectTransform>();
        brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0, 0);
        brt.anchoredPosition = new Vector2(-1, -1);
        brt.sizeDelta = new Vector2(barWidth + 2, barHeight + 2);

        if (playerHealth != null)
            playerHealth.OnHealthChanged += UpdateHealthTarget;
    }

    private void OnDestroy()
    {
        if (playerHealth != null)
            playerHealth.OnHealthChanged -= UpdateHealthTarget;
    }

    private void UpdateHealthTarget(float current, float max)
    {
        targetHealth = Mathf.Clamp(current, 0f, max);
        if (healthText != null)
            healthText.text = $"{Mathf.CeilToInt(targetHealth)} / {Mathf.CeilToInt(max)}";
    }

    private void Update()
    {
        if (healthBarFill == null || playerHealth == null) return;

        displayedHealth = Mathf.Lerp(displayedHealth, targetHealth, Time.deltaTime * 8f);
        float ratio = displayedHealth / playerHealth.maxHealth;

        healthBarFill.rectTransform.anchorMax = new Vector2(ratio, 1);

        if (ratio > 0.6f)
            healthBarFill.color = Color.Lerp(warningColor, accentColor, (ratio - 0.6f) / 0.4f);
        else if (ratio > 0.3f)
            healthBarFill.color = Color.Lerp(dangerColor, warningColor, (ratio - 0.3f) / 0.3f);
        else
            healthBarFill.color = dangerColor;
    }

    private Text CreateTextElement(
        Transform parent,
        string name,
        string content,
        int fontSize,
        Color color,
        TextAnchor alignment
    )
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
