using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Effet de pulsation plein-écran rouge déclenché lorsque la santé du joueur
/// passe sous le seuil critique (25 PV).
///
/// Comportement :
///   • PV &gt; 25         → invisible.
///   • PV ≤ 25          → l'écran clignote en rouge.
///   • Plus la santé baisse, plus le rouge est saturé et plus le pouls est rapide.
///   • L'opacité pulse entre 0 et 0.4 (saydamlık %40).
///
/// Conçu comme un overlay plein-écran indépendant du DamageVignetteEffect
/// (qui ne flashe que ponctuellement à chaque hit). Ce composant se gère
/// tout seul : il s'auto-bootstrappe sur les scènes de gameplay et trouve
/// le PlayerHealth dynamiquement.
/// </summary>
public class LowHealthPulseEffect : MonoBehaviour
{
    public static LowHealthPulseEffect Instance { get; private set; }

    private static readonly string[] _excludedScenes = { "MainMenu", "CalibrationScene" };

    // ─── Paramètres ───
    private const float CriticalHealth = 25f;     // Seuil sous lequel le pouls démarre
    private const float MaxAlpha       = 0.40f;   // Opacité au pic du pouls (saydamlık %40)
    // Cadence type « battement de cœur » : 0,55 Hz à PV = 25 (pouls lent, calme)
    // → 1,2 Hz à PV = 0 (rapide mais pas saccadé). Évite l'effet stroboscope
    // qu'on avait avec 2.6 Hz.
    private const float MinPulseHz     = 0.55f;
    private const float MaxPulseHz     = 1.20f;
    // Lissage de l'intensité quand les PV bougent (ex. régénération passive
    // qui ramène brutalement σ vers 0). Sans ce lissage la fréquence du
    // pouls saute d'un coup au moment où la régen démarre.
    private const float IntensitySmoothing = 4.0f;

    // Tons de rouge interpolés selon l'intensité.
    private static readonly Color LightRed = new Color(1.00f, 0.30f, 0.30f);
    private static readonly Color DeepRed  = new Color(0.55f, 0.00f, 0.00f);

    private Image _overlay;
    private PlayerHealth _player;
    private float _smoothedIntensity;
    // Phase entretenue manuellement : permet de faire varier la fréquence du
    // pouls sans introduire de saut visible (sin(Time*Hz) sauterait quand Hz change).
    private float _phase;

    // Bootstrap : on s'abonne au chargement de scène pour pouvoir
    // (re-)spawner l'effet à chaque arrivée sur une scène de gameplay.
    // RuntimeInitializeOnLoadMethod(AfterSceneLoad) ne tire qu'à la
    // première scène — insuffisant pour le flux MainMenu → Calib → SampleScene.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Subscribe()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        // Cas où la scène initiale n'est pas exclue.
        TrySpawn(SceneManager.GetActiveScene().name);
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        TrySpawn(scene.name);
    }

    private static void TrySpawn(string sceneName)
    {
        foreach (var s in _excludedScenes) if (sceneName == s) return;
        if (Instance != null) return;
        new GameObject("LowHealthPulseEffect").AddComponent<LowHealthPulseEffect>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        BuildUI();
    }

    private void BuildUI()
    {
        // Canvas dédié (sortingOrder < DamageVignetteCanvas pour que le flash de hit
        // reste lisible par-dessus la pulsation de santé basse).
        GameObject canvasObj = new GameObject("LowHealthPulseCanvas", typeof(RectTransform));
        canvasObj.transform.SetParent(transform, false);
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 180;
        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        GraphicRaycaster gr = canvasObj.AddComponent<GraphicRaycaster>();
        gr.blockingMask = 0;

        GameObject imgObj = new GameObject("PulseImage", typeof(RectTransform));
        imgObj.transform.SetParent(canvasObj.transform, false);
        _overlay = imgObj.AddComponent<Image>();
        _overlay.color = new Color(LightRed.r, LightRed.g, LightRed.b, 0f);
        _overlay.raycastTarget = false;

        RectTransform rt = imgObj.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    private void Update()
    {
        if (_overlay == null) return;

        // Trouver le PlayerHealth (peut spawner après nous).
        if (_player == null)
        {
            _player = FindFirstObjectByType<PlayerHealth>();
            if (_player == null) { SetAlpha(0f); return; }
        }

        float hp = _player.CurrentHealth;
        float dt = Time.unscaledDeltaTime;

        // Intensité cible [0..1] : 0 à PV = 25, 1 à PV = 0.
        // Si on est mort ou au-dessus du seuil, on tend vers 0 sans saut net.
        float targetIntensity = (hp > CriticalHealth || hp <= 0f)
            ? 0f
            : Mathf.Clamp01((CriticalHealth - hp) / CriticalHealth);

        _smoothedIntensity = Mathf.MoveTowards(
            _smoothedIntensity, targetIntensity, IntensitySmoothing * dt);

        // Si l'intensité lissée est négligeable, on coupe entièrement.
        if (_smoothedIntensity <= 0.001f)
        {
            SetAlpha(0f);
            return;
        }

        // Avancer la phase manuellement à la fréquence courante. De cette façon,
        // la fréquence peut changer sans provoquer de saut visible dans le sinus.
        float pulseHz = Mathf.Lerp(MinPulseHz, MaxPulseHz, _smoothedIntensity);
        _phase += pulseHz * dt;
        if (_phase > 1f) _phase -= Mathf.Floor(_phase);

        // Sinus 0..1 (pic propre, pas de plancher rouge permanent).
        float pulse01 = (Mathf.Sin(_phase * 2f * Mathf.PI) + 1f) * 0.5f;

        // Couleur : du rouge clair vers un rouge profond selon l'intensité.
        Color baseColor = Color.Lerp(LightRed, DeepRed, _smoothedIntensity);

        // Opacité : pulse pur 0 → 0.4. Pas de plancher : effet "battement de cœur",
        // pas "écran teinté avec scintillement".
        baseColor.a = MaxAlpha * pulse01;
        _overlay.color = baseColor;
    }

    private void SetAlpha(float a)
    {
        if (_overlay == null) return;
        Color c = _overlay.color;
        c.a = a;
        _overlay.color = c;
    }
}
