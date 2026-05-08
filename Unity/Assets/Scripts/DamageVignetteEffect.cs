using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Effet visuel de dégâts : les bords de l'écran s'illuminent brièvement
/// en rouge lorsque le joueur est touché, puis disparaissent par fondu.
/// </summary>
public class DamageVignetteEffect : MonoBehaviour
{
    public static DamageVignetteEffect Instance { get; private set; }

    [Header("Paramètres du flash")]
    [SerializeField] private float peakAlpha   = 0.55f;   // Opacité au pic
    [SerializeField] private float fadeInTime  = 0.07f;   // Secondes pour monter au pic
    [SerializeField] private float holdTime    = 0.05f;   // Secondes au pic
    [SerializeField] private float fadeOutTime = 0.55f;   // Secondes pour disparaître

    private Image _vignetteImage;
    private Coroutine _activeFlash;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    private void Start()
    {
        BuildVignetteUI();
    }

    private void BuildVignetteUI()
    {
        // Canvas overlay dédié (tri élevé pour passer devant le HUD)
        GameObject canvasObj = new GameObject("DamageVignetteCanvas", typeof(RectTransform));
        canvasObj.transform.SetParent(transform, false);
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode  = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 200;
        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        canvasObj.AddComponent<GraphicRaycaster>().blockingMask = 0; // ne bloque pas les clics

        // Image plein-écran rouge foncé, alpha 0 au repos
        GameObject imgObj = new GameObject("VignetteImage", typeof(RectTransform));
        imgObj.transform.SetParent(canvasObj.transform, false);
        _vignetteImage = imgObj.AddComponent<Image>();
        _vignetteImage.color = new Color(0.75f, 0f, 0f, 0f);

        // Étirer sur tout l'écran
        RectTransform rt = imgObj.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        // Désactiver les raycast pour ne pas interférer avec l'UI
        _vignetteImage.raycastTarget = false;
    }

    /// <summary>
    /// Déclencher l'effet de flash (appel statique depuis n'importe quel script).
    /// </summary>
    public static void Flash()
    {
        if (Instance != null) Instance.TriggerFlash();
    }

    public void TriggerFlash()
    {
        if (_vignetteImage == null) return;
        if (_activeFlash != null) StopCoroutine(_activeFlash);
        _activeFlash = StartCoroutine(FlashRoutine());
    }

    private IEnumerator FlashRoutine()
    {
        // Montée rapide
        float elapsed = 0f;
        while (elapsed < fadeInTime)
        {
            elapsed += Time.unscaledDeltaTime;
            SetAlpha(Mathf.Lerp(0f, peakAlpha, elapsed / fadeInTime));
            yield return null;
        }
        SetAlpha(peakAlpha);

        // Maintien
        yield return new WaitForSecondsRealtime(holdTime);

        // Fondu de sortie
        elapsed = 0f;
        while (elapsed < fadeOutTime)
        {
            elapsed += Time.unscaledDeltaTime;
            SetAlpha(Mathf.Lerp(peakAlpha, 0f, elapsed / fadeOutTime));
            yield return null;
        }
        SetAlpha(0f);
        _activeFlash = null;
    }

    private void SetAlpha(float a)
    {
        Color c = _vignetteImage.color;
        c.a = a;
        _vignetteImage.color = c;
    }
}
