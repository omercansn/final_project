using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;

/// <summary>
/// Gère le réticule de visée.
/// En mode FPS     : centré à l'écran.
/// En mode top-down: suit le curseur souris.
/// </summary>
public class HUDCrosshair : MonoBehaviour
{
    private RectTransform _container;
    private Canvas        _canvas;

    public void Initialize(Transform parent, Color accentColor)
    {
        GameObject container = new GameObject("Crosshair", typeof(RectTransform));
        container.transform.SetParent(parent, false);
        _container = container.GetComponent<RectTransform>();
        _container.anchorMin = _container.anchorMax = new Vector2(0.5f, 0.5f);
        _container.sizeDelta = new Vector2(30, 30);

        _canvas = GetComponentInParent<Canvas>();
        if (_canvas == null)
            _canvas = parent.GetComponentInParent<Canvas>();

        Color crossColor = new Color(1f, 1f, 1f, 0.7f);
        float thickness = 2f;
        float length    = 12f;
        float gap       = 4f;

        CreateLine(container.transform, "Top",    0,    gap,  thickness, length, crossColor);
        CreateLine(container.transform, "Bottom", 0,   -gap,  thickness, length, crossColor, true);
        CreateLine(container.transform, "Left",  -gap,   0,   length, thickness, crossColor);
        CreateLine(container.transform, "Right",  gap,   0,   length, thickness, crossColor, false, true);

        GameObject dot = new GameObject("Dot", typeof(RectTransform));
        dot.transform.SetParent(container.transform, false);
        Image dotImg = dot.AddComponent<Image>();
        dotImg.color = accentColor;
        dot.GetComponent<RectTransform>().sizeDelta = new Vector2(3, 3);
    }

    private void Update()
    {
        if (_container == null) return;

        bool isTopDown = GameManager.Instance != null
            && GameManager.Instance.cameraState != null
            && GameManager.Instance.cameraState.IsTopDownActive;

        if (!isTopDown)
        {
            _container.anchoredPosition = Vector2.zero;
            return;
        }

        if (Mouse.current == null || _canvas == null) return;

        Vector2 mouseScreen = Mouse.current.position.ReadValue();
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _canvas.GetComponent<RectTransform>(),
                mouseScreen,
                _canvas.worldCamera,
                out Vector2 localPos))
        {
            _container.anchoredPosition = localPos;
        }
    }

    private void CreateLine(
        Transform parent, string name,
        float offsetX, float offsetY,
        float width, float height,
        Color color, bool flipY = false, bool flipX = false)
    {
        GameObject line = new GameObject(name, typeof(RectTransform));
        line.transform.SetParent(parent, false);
        line.AddComponent<Image>().color = color;
        RectTransform rt = line.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(width, height);

        if (name == "Top")    rt.anchoredPosition = new Vector2(0, offsetY + height / 2f);
        if (name == "Bottom") rt.anchoredPosition = new Vector2(0, offsetY - height / 2f);
        if (name == "Left")   rt.anchoredPosition = new Vector2(offsetX - width  / 2f, 0);
        if (name == "Right")  rt.anchoredPosition = new Vector2(offsetX + width  / 2f, 0);
    }
}
