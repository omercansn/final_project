using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Bandeau d'instructions horizontal centré en haut de l'écran.
/// Liste les raccourcis runtime (1/2/3 + M) et met en surbrillance le mode σ
/// actif. Réagit à PddaApiClient.OnModeChanged pour rafraîchir l'indicateur.
/// </summary>
public class HUDInstructionsPanel : MonoBehaviour
{
    private Text[] _modeLines = new Text[3];
    private Color _accent;
    private Color _dim;

    public void Initialize(Transform parent, Color accent, Color panelBg)
    {
        _accent = accent;
        _dim = new Color(0.65f, 0.68f, 0.72f, 1f);

        // Panneau horizontal centré en haut : 4 raccourcis sur une seule ligne
        // pour rester compact et ne pas masquer le crosshair.
        float width = 520f;
        float height = 32f;

        GameObject container = new GameObject("InstructionsPanel", typeof(RectTransform));
        container.transform.SetParent(parent, false);
        RectTransform rt = container.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0, -12);
        rt.sizeDelta = new Vector2(width, height);

        Image bg = container.AddComponent<Image>();
        bg.color = panelBg;

        Outline border = container.AddComponent<Outline>();
        border.effectColor = new Color(accent.r, accent.g, accent.b, 0.25f);
        border.effectDistance = new Vector2(1, 1);

        // Disposition horizontale : 4 segments egaux occupent la barre
        // [1] Camera | [2] Comportement | [3] Combine | [M] Carte
        float segW = width / 4f;
        _modeLines[0] = CreateSegment(container.transform, "[1] Camera",        0 * segW, segW);
        _modeLines[1] = CreateSegment(container.transform, "[2] Comportement",  1 * segW, segW);
        _modeLines[2] = CreateSegment(container.transform, "[3] Combine",       2 * segW, segW);
        CreateSegment(container.transform, "[M] Carte",                         3 * segW, segW);

        RefreshActiveMode(PddaApiClient.CurrentMode);
        PddaApiClient.OnModeChanged += RefreshActiveMode;
    }

    private Text CreateSegment(Transform parent, string txt, float x, float w)
    {
        GameObject obj = new GameObject("Seg", typeof(RectTransform));
        obj.transform.SetParent(parent, false);
        Text t = obj.AddComponent<Text>();
        t.font = UIFont.Get();
        t.text = txt;
        t.fontSize = 13;
        t.color = _dim;
        t.alignment = TextAnchor.MiddleCenter;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        RectTransform rt = obj.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 0.5f);
        rt.anchoredPosition = new Vector2(x, 0);
        rt.sizeDelta = new Vector2(w, 24);
        return t;
    }

    private void OnDestroy()
    {
        PddaApiClient.OnModeChanged -= RefreshActiveMode;
    }

    private void RefreshActiveMode(int mode)
    {
        for (int i = 0; i < _modeLines.Length; i++)
        {
            if (_modeLines[i] == null) continue;
            _modeLines[i].color = (i == mode) ? _accent : _dim;
            _modeLines[i].fontStyle = (i == mode) ? FontStyle.Bold : FontStyle.Normal;
        }
    }

}
