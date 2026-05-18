using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Affiche les vies restantes (♥ ♥ ♥) dans le HUD principal,
/// sous le bouton ECHAP MENU, en haut à gauche.
/// Initialisé par GameHUDManager comme tous les autres composants HUD.
/// </summary>
public class HUDLivesDisplay : MonoBehaviour
{
    private Text _label;
    private int _lastShown = -1;

    /// <summary>Appelé par GameHUDManager — injecte le canvas parent commun.</summary>
    public void Initialize(Transform parent)
    {
        // Carte de fond — alignée avec HUDQuitButton (x=30) juste en dessous (y=-130)
        GameObject card = new GameObject("LivesCard", typeof(RectTransform));
        card.transform.SetParent(parent, false);
        Image cardImg = card.AddComponent<Image>();
        cardImg.color = new Color(0.02f, 0.02f, 0.06f, 0.80f);
        Outline cardOutline = card.AddComponent<Outline>();
        cardOutline.effectColor = new(1f, 0.25f, 0.25f, 0.5f);
        cardOutline.effectDistance = new(1, 1);
        RectTransform crt = card.GetComponent<RectTransform>();
        crt.anchorMin = new Vector2(0, 1);
        crt.anchorMax = new Vector2(0, 1);
        crt.pivot = new Vector2(0, 1);
        crt.anchoredPosition = new Vector2(30, -170);
        crt.sizeDelta = new Vector2(120, 32);

        GameObject txt = new GameObject("LivesLabel", typeof(RectTransform));
        txt.transform.SetParent(card.transform, false);
        _label = txt.AddComponent<Text>();
        _label.text = "♥ ♥ ♥";
        _label.font = UIFont.Get();
        _label.fontSize = 22;
        _label.alignment = TextAnchor.MiddleCenter;
        _label.color = new Color(1f, 0.3f, 0.3f, 0.95f);
        RectTransform trt = txt.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = trt.offsetMax = Vector2.zero;
    }

    private void Update()
    {
        if (_label == null) return;
        var gm = GameManager.Instance;
        int lives = gm != null ? gm.LivesRemaining : 0;
        if (lives == _lastShown) return;
        _lastShown = lives;
        int max = gm != null ? gm.maxLives : 3;
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < max; i++)
            sb.Append(i < lives ? "♥ " : "♡ ");
        _label.text = sb.ToString().TrimEnd();
    }
}
