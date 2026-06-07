using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Petit panneau d'instructions affiche en bas a droite, sous le panneau PDDA.
/// Liste les raccourcis runtime et met en surbrillance le mode σ actif.
/// Reagit a PddaApiClient.OnModeChanged pour rafraichir l'indicateur.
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

        float width = 230f;
        float height = 108f;

        GameObject container = new GameObject("InstructionsPanel", typeof(RectTransform));
        container.transform.SetParent(parent, false);
        RectTransform rt = container.GetComponent<RectTransform>();
        // Ancrage en bas a droite — au-dessus du bouton "quitter" qui est en bas
        // a droite extreme. On laisse 15 px de marge a droite et 70 px en bas
        // pour ne pas masquer le bouton de pause.
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 0);
        rt.anchoredPosition = new Vector2(-15, 70);
        rt.sizeDelta = new Vector2(width, height);

        Image bg = container.AddComponent<Image>();
        bg.color = panelBg;

        Outline border = container.AddComponent<Outline>();
        border.effectColor = new Color(accent.r, accent.g, accent.b, 0.25f);
        border.effectDistance = new Vector2(1, 1);

        float y = -6f;
        float lineH = 18f;

        // Titre
        Text title = CreateLine(container.transform, "Raccourcis", 11, accent,
            TextAnchor.MiddleCenter, y, width);
        y -= lineH;

        // 3 lignes de mode (la ligne active sera coloree en accent)
        _modeLines[0] = CreateLine(container.transform, "[1] Camera", 12, _dim,
            TextAnchor.MiddleLeft, y, width);
        y -= lineH;
        _modeLines[1] = CreateLine(container.transform, "[2] Comportement", 12, _dim,
            TextAnchor.MiddleLeft, y, width);
        y -= lineH;
        _modeLines[2] = CreateLine(container.transform, "[3] Combine", 12, _dim,
            TextAnchor.MiddleLeft, y, width);
        y -= lineH;

        // Touche M pour la minimap
        CreateLine(container.transform, "[M] Carte", 11, _dim,
            TextAnchor.MiddleLeft, y, width);

        RefreshActiveMode(PddaApiClient.CurrentMode);
        PddaApiClient.OnModeChanged += RefreshActiveMode;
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

    private Text CreateLine(Transform parent, string txt, int size, Color color,
                            TextAnchor anchor, float y, float width)
    {
        GameObject obj = new GameObject("Line", typeof(RectTransform));
        obj.transform.SetParent(parent, false);
        Text t = obj.AddComponent<Text>();
        t.font = UIFont.Get();
        t.text = txt;
        t.fontSize = size;
        t.color = color;
        t.alignment = anchor;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        RectTransform rt = obj.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 1);
        rt.anchoredPosition = new Vector2(-10, y);
        rt.sizeDelta = new Vector2(width - 20, 16);
        return t;
    }
}
