using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Barre de vie flottante au-dessus d'un ennemi (World Space Canvas).
/// Créé dynamiquement par EnemyController au démarrage.
/// La barre est toujours orientée vers la caméra du joueur (billboard)
/// et affiche le pourcentage de vie restante.
/// </summary>
public class EnemyHealthBar : MonoBehaviour
{
    [Header("Positionnement")]
    [SerializeField] private float heightOffset = 1.8f;
    [SerializeField] private float barWidth = 0.8f;
    [SerializeField] private float barHeight = 0.08f;

    [Header("Couleurs")]
    [SerializeField] private Color healthyColor = new Color(0f, 0.85f, 0.4f, 1f);
    [SerializeField] private Color damagedColor = new Color(1f, 0.75f, 0.1f, 1f);
    [SerializeField] private Color criticalColor = new Color(1f, 0.2f, 0.15f, 1f);
    [SerializeField] private Color bgColor = new Color(0.1f, 0.1f, 0.1f, 0.7f);

    private Canvas worldCanvas;
    private Image fillBar;
    private Text percentText;
    private Transform cameraTransform;
    private float currentRatio = 1f;
    private float displayedRatio = 1f;
    private bool isVisible = false;
    private float hideTimer = 0f;
    private float showDuration = 3f; // Durée d'affichage après un dégât

    /// <summary>
    /// Initialise la barre de vie sur l'ennemi spécifié.
    /// Appelé par EnemyController.Start().
    /// </summary>
    public void Initialize(Transform enemyTransform, float maxHealth)
    {
        cameraTransform = Camera.main?.transform;

        // Créer un Canvas World Space
        GameObject canvasObj = new GameObject("HealthBar_Canvas");
        canvasObj.transform.SetParent(enemyTransform, false);
        canvasObj.transform.localPosition = new Vector3(0, heightOffset, 0);

        worldCanvas = canvasObj.AddComponent<Canvas>();
        worldCanvas.renderMode = RenderMode.WorldSpace;
        worldCanvas.sortingOrder = 50;

        RectTransform canvasRect = canvasObj.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(barWidth, barHeight + 0.05f);
        canvasRect.localScale = Vector3.one;

        // Fond de la barre
        GameObject bgObj = new GameObject("BG", typeof(RectTransform));
        bgObj.transform.SetParent(canvasObj.transform, false);
        Image bgImg = bgObj.AddComponent<Image>();
        bgImg.color = bgColor;
        RectTransform bgRect = bgObj.GetComponent<RectTransform>();
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.offsetMin = Vector2.zero;
        bgRect.offsetMax = Vector2.zero;

        // Barre de remplissage
        GameObject fillObj = new GameObject("Fill", typeof(RectTransform));
        fillObj.transform.SetParent(bgObj.transform, false);
        fillBar = fillObj.AddComponent<Image>();
        fillBar.color = healthyColor;
        RectTransform fillRect = fillObj.GetComponent<RectTransform>();
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = Vector2.one;
        fillRect.offsetMin = Vector2.zero;
        fillRect.offsetMax = Vector2.zero;
        fillRect.pivot = new Vector2(0, 0.5f);

        // Masquer au départ (visible uniquement après un dégât)
        canvasObj.SetActive(false);
        transform.SetParent(enemyTransform, false);
    }

    /// <summary>
    /// Met à jour le ratio de vie. Appelé par EnemyController.TakeDamage().
    /// </summary>
    public void UpdateHealth(float current, float max)
    {
        currentRatio = Mathf.Clamp01(current / max);
        isVisible = true;
        hideTimer = showDuration;

        if (worldCanvas != null && !worldCanvas.gameObject.activeSelf)
            worldCanvas.gameObject.SetActive(true);
    }

    /// <summary>Masquer la barre immédiatement (mort).</summary>
    public void Hide()
    {
        isVisible = false;
        if (worldCanvas != null)
            worldCanvas.gameObject.SetActive(false);
    }

    private void LateUpdate()
    {
        if (worldCanvas == null) return;

        // Mise à jour directe (transition nette)
        displayedRatio = currentRatio;

        if (fillBar != null)
        {
            fillBar.rectTransform.anchorMax = new Vector2(displayedRatio, 1);

            // Dégradé de couleur selon le ratio
            if (displayedRatio > 0.6f)
                fillBar.color = Color.Lerp(
                    damagedColor,
                    healthyColor,
                    (displayedRatio - 0.6f) / 0.4f
                );
            else if (displayedRatio > 0.3f)
                fillBar.color = Color.Lerp(
                    criticalColor,
                    damagedColor,
                    (displayedRatio - 0.3f) / 0.3f
                );
            else
                fillBar.color = criticalColor;
        }

        // Billboard : toujours face à la caméra
        if (cameraTransform != null && worldCanvas != null)
        {
            worldCanvas.transform.LookAt(
                worldCanvas.transform.position + cameraTransform.forward);
        }

        // Timer de masquage automatique
        if (isVisible)
        {
            hideTimer -= Time.deltaTime;
            if (hideTimer <= 0f)
            {
                isVisible = false;
                worldCanvas.gameObject.SetActive(false);
            }
        }
    }
}
