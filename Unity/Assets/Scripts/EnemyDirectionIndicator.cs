using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Indicateur de direction des ennemis sur l'écran du joueur.
/// Affiche des triangles (flèches) sur les bords de l'écran
/// pointant vers les ennemis hors du champ de vision.
/// Les ennemis visibles à l'écran ne génèrent pas de flèche.
/// </summary>
public class EnemyDirectionIndicator : MonoBehaviour
{
    [Header("Configuration")]
    [SerializeField] private float edgeMargin = 60f;       // Distance du bord de l'écran
    [SerializeField] private float arrowSize = 24f;        // Taille du triangle
    [SerializeField] private float maxDistance = 50f;       // Au-delà, pas de flèche
    [SerializeField] private Color nearColor = new Color(1f, 0.2f, 0.15f, 0.9f);   // Ennemi proche
    [SerializeField] private Color farColor = new Color(1f, 0.75f, 0.1f, 0.45f);   // Ennemi loin

    private Canvas indicatorCanvas;
    private Camera playerCamera;

    // Pool de flèches réutilisables
    private readonly List<RectTransform> arrowPool = new List<RectTransform>();
    private readonly List<Image> arrowImages = new List<Image>();
    private int activeArrowCount = 0;

    private void Start()
    {
        playerCamera = Camera.main;

        // Créer un Canvas dédié (Screen Space - Overlay)
        GameObject canvasObj = new GameObject("EnemyIndicator_Canvas");
        canvasObj.transform.SetParent(transform);
        indicatorCanvas = canvasObj.AddComponent<Canvas>();
        indicatorCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        indicatorCanvas.sortingOrder = 90;
        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        canvasObj.AddComponent<GraphicRaycaster>();
    }

    private void LateUpdate()
    {
        if (playerCamera == null || indicatorCanvas == null) return;

        // Ne pas afficher si la partie est terminée
        if (GameManager.Instance != null && GameManager.Instance.isGameOver) 
        {
            HideAll();
            return;
        }

        // Trouver tous les ennemis actifs
        EnemyController[] enemies = FindObjectsByType<EnemyController>(
            FindObjectsSortMode.None);

        activeArrowCount = 0;

        foreach (EnemyController enemy in enemies)
        {
            if (enemy == null) continue;

            Vector3 enemyPos = enemy.transform.position;
            float distance = Vector3.Distance(playerCamera.transform.position, enemyPos);

            // Ignorer les ennemis trop loin
            if (distance > maxDistance) continue;

            // Déterminer si l'ennemi est visible à l'écran
            Vector3 screenPosRaw = playerCamera.WorldToScreenPoint(enemyPos);
            bool isOnScreen = screenPosRaw.z > 0 
                && screenPosRaw.x > 0 
                && screenPosRaw.x < Screen.width 
                && screenPosRaw.y > 0 
                && screenPosRaw.y < Screen.height;

            if (isOnScreen) continue;

            // Obtenir la direction vers l'ennemi dans l'espace local de la caméra
            Vector3 dirToEnemy = (enemyPos - playerCamera.transform.position).normalized;
            Vector3 localDir = playerCamera.transform.InverseTransformDirection(dirToEnemy);

            // On projette sur le plan X/Z local (l'orientation horizontale du joueur)
            // X = droite/gauche, Z = devant/derrière
            Vector2 dirOnScreen = new Vector2(localDir.x, localDir.z);
            if (dirOnScreen.sqrMagnitude < 0.001f) continue;
            dirOnScreen.Normalize();

            // Centre de l'écran
            Vector2 screenCenter = new Vector2(Screen.width / 2f, Screen.height / 2f);

            // Calcul des limites de l'écran avec la marge
            float w = (Screen.width / 2f) - edgeMargin;
            float h = (Screen.height / 2f) - edgeMargin;

            // Intersection du rayon (0,0) + t * dirOnScreen avec le rectangle [-w, w] x [-h, h]
            float tX = Mathf.Abs(dirOnScreen.x) > 0.001f
                ? w / Mathf.Abs(dirOnScreen.x)
                : float.MaxValue;
            float tY = Mathf.Abs(dirOnScreen.y) > 0.001f
                ? h / Mathf.Abs(dirOnScreen.y)
                : float.MaxValue;
            float t = Mathf.Min(tX, tY);

            // Position finale de la flèche
            Vector2 posOffset = dirOnScreen * t;
            Vector2 clampedPos = screenCenter + posOffset;

            // Angle de rotation de la flèche sur l'écran
            float angle = Mathf.Atan2(dirOnScreen.y, dirOnScreen.x) * Mathf.Rad2Deg;

            // Couleur basée sur la distance
            float distRatio = Mathf.Clamp01(distance / maxDistance);
            Color arrowColor = Color.Lerp(nearColor, farColor, distRatio);

            // Obtenir ou créer une flèche
            RectTransform arrow = GetOrCreateArrow(activeArrowCount);
            Image arrowImg = arrowImages[activeArrowCount];

            arrow.gameObject.SetActive(true);
            arrow.position = clampedPos;
            
            // -90 pour compenser le fait que le sprite triangle pointe vers le haut par défaut
            arrow.localRotation = Quaternion.Euler(0, 0, angle - 90f);
            arrow.sizeDelta = new Vector2(arrowSize, arrowSize);
            arrowImg.color = arrowColor;

            activeArrowCount++;
        }

        // Masquer les flèches inutilisées
        for (int i = activeArrowCount; i < arrowPool.Count; i++)
        {
            arrowPool[i].gameObject.SetActive(false);
        }
    }

    /// <summary>
    /// Retourne une flèche existante du pool ou en crée une nouvelle.
    /// Chaque flèche est un triangle UI dessiné via un sprite procédural.
    /// </summary>
    private RectTransform GetOrCreateArrow(int index)
    {
        if (index < arrowPool.Count)
            return arrowPool[index];

        // Créer un nouveau triangle
        GameObject arrowObj = new GameObject($"Arrow_{index}", typeof(RectTransform));
        arrowObj.transform.SetParent(indicatorCanvas.transform, false);

        Image img = arrowObj.AddComponent<Image>();
        img.sprite = CreateTriangleSprite();
        img.raycastTarget = false;

        // Ombre pour la lisibilité
        Shadow shadow = arrowObj.AddComponent<Shadow>();
        shadow.effectColor = new Color(0, 0, 0, 0.5f);
        shadow.effectDistance = new Vector2(1, -1);

        RectTransform rt = arrowObj.GetComponent<RectTransform>();
        arrowPool.Add(rt);
        arrowImages.Add(img);

        return rt;
    }

    /// <summary>
    /// Crée un sprite triangulaire (pointe vers le haut) via une texture procédurale.
    /// </summary>
    private Sprite CreateTriangleSprite()
    {
        int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color transparent = new Color(0, 0, 0, 0);

        // Remplir de transparent
        Color[] pixels = new Color[size * size];
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = transparent;

        // Dessiner un triangle (pointe vers le haut)
        for (int y = 0; y < size; y++)
        {
            float progress = (float)y / size;
            int halfWidth = Mathf.RoundToInt(progress * size / 2f);
            int center = size / 2;

            for (int x = center - halfWidth; x <= center + halfWidth; x++)
            {
                if (x >= 0 && x < size)
                    pixels[y * size + x] = Color.white;
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();

        return Sprite.Create(tex,
            new Rect(0, 0, size, size),
            new Vector2(0.5f, 0.5f),
            100f);
    }

    private void HideAll()
    {
        foreach (RectTransform arrow in arrowPool)
        {
            if (arrow != null)
                arrow.gameObject.SetActive(false);
        }
    }
}
