using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Gère le réticule de visée minimaliste au centre de l'écran.
/// </summary>
public class HUDCrosshair : MonoBehaviour
{
    public void Initialize(Transform parent, Color accentColor)
    {
        GameObject container = new GameObject("Crosshair", typeof(RectTransform));
        container.transform.SetParent(parent, false);
        RectTransform rt = container.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(30, 30);

        Color crossColor = new Color(1f, 1f, 1f, 0.7f);
        float thickness = 2f;
        float length = 12f;
        float gap = 4f;

        CreateLine(container.transform, "Top", 0, gap, thickness, length, crossColor);
        CreateLine(container.transform, "Bottom", 0, -gap, thickness, length, crossColor, true);
        CreateLine(container.transform, "Left", -gap, 0, length, thickness, crossColor);
        CreateLine(
            container.transform,
            "Right",
            gap,
            0,
            length,
            thickness,
            crossColor,
            false,
            true
        );

        GameObject dot = new GameObject("Dot", typeof(RectTransform));
        dot.transform.SetParent(container.transform, false);
        Image dotImg = dot.AddComponent<Image>();
        dotImg.color = accentColor;
        RectTransform dotRt = dot.GetComponent<RectTransform>();
        dotRt.sizeDelta = new Vector2(3, 3);
    }

    private void CreateLine(
        Transform parent,
        string name,
        float offsetX,
        float offsetY,
        float width,
        float height,
        Color color,
        bool flipY = false,
        bool flipX = false
    )
    {
        GameObject line = new GameObject(name, typeof(RectTransform));
        line.transform.SetParent(parent, false);
        Image img = line.AddComponent<Image>();
        img.color = color;
        RectTransform rt = line.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(width, height);

        if (name == "Top")    { rt.anchoredPosition = new Vector2(0, offsetY + height/2f); }
        if (name == "Bottom") { rt.anchoredPosition = new Vector2(0, offsetY - height/2f); }
        if (name == "Left")   { rt.anchoredPosition = new Vector2(offsetX - width/2f, 0); }
        if (name == "Right")  { rt.anchoredPosition = new Vector2(offsetX + width/2f, 0); }
    }
}
