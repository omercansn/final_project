using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Retour visuel du réticule sur impact. Deux variantes :
///   Flash(false) → petite pulsation blanche "X" sur impact de balle
///   Flash(true)  → grande pulsation rouge "X" + flash sur élimination ennemie
///
/// S'initialise automatiquement dans toute scène de jeu. Appel statique possible
/// depuis n'importe où. Abonné à EnemyController.OnEnemyDied pour les flashes
/// d'élimination sans modifier WeaponController.
/// </summary>
public class HitMarkerEffect : MonoBehaviour
{
    public static HitMarkerEffect Instance { get; private set; }

    private static readonly string[] _excludedScenes = { "MainMenu", "CalibrationScene" };

    private GameObject _root;
    private Image[] _ticks = new Image[4];
    private Coroutine _active;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoInit()
    {
        string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        foreach (var s in _excludedScenes) if (scene == s) return;
        if (Instance != null) return;
        new GameObject("HitMarkerEffect").AddComponent<HitMarkerEffect>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    private void OnEnable()
    {
        EnemyController.OnEnemyDied += OnKill;
    }

    private void OnDisable()
    {
        EnemyController.OnEnemyDied -= OnKill;
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        BuildUI();
    }

    private void OnKill()
    {
        Flash(true);
    }

    public static void FlashHit() { Instance?.Flash(false); }
    public static void FlashKill() { Instance?.Flash(true); }

    private void Flash(bool kill)
    {
        if (_root == null) return;
        if (_active != null) StopCoroutine(_active);
        _active = StartCoroutine(FlashCo(kill));
        // SFX feedback : "hit" pour un impact, "kill" pour une mort d'ennemi.
        AudioManager.Play(kill ? "kill" : "hit");
    }

    private IEnumerator FlashCo(bool kill)
    {
        Color c = kill ? new Color(1f, 0.25f, 0.25f, 1f) : new Color(1f, 1f, 1f, 1f);
        float startScale = kill ? 1.45f : 1.1f;
        float endScale   = kill ? 1.85f : 1.4f;
        float duration   = kill ? 0.30f : 0.15f;

        _root.transform.localScale = Vector3.one * startScale;
        for (int i = 0; i < 4; i++)
            if (_ticks[i] != null) _ticks[i].color = c;

        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / duration);
            float scale = Mathf.Lerp(startScale, endScale, k);
            float alpha = 1f - k;
            _root.transform.localScale = Vector3.one * scale;
            Color cc = c; cc.a = alpha;
            for (int i = 0; i < 4; i++)
                if (_ticks[i] != null) _ticks[i].color = cc;
            yield return null;
        }

        for (int i = 0; i < 4; i++)
            if (_ticks[i] != null)
            {
                Color cc = _ticks[i].color; cc.a = 0f; _ticks[i].color = cc;
            }
        _active = null;
    }

    private void BuildUI()
    {
        GameObject canvasObj = new GameObject("HitMarkerCanvas");
        canvasObj.transform.SetParent(transform, false);
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 150;
        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;

        _root = new GameObject("Marks", typeof(RectTransform));
        _root.transform.SetParent(canvasObj.transform, false);
        RectTransform rrt = _root.GetComponent<RectTransform>();
        rrt.anchorMin = rrt.anchorMax = new Vector2(0.5f, 0.5f);
        rrt.sizeDelta = new Vector2(40, 40);

        // 4 traits diagonaux courts comme les hit markers classiques
        Vector2[] offsets = {
            new Vector2( 10,  10),  // haut-droite
            new Vector2(-10,  10),  // haut-gauche
            new Vector2( 10, -10),  // bas-droite
            new Vector2(-10, -10),  // bas-gauche
        };
        float[] rotations = { 45f, -45f, -45f, 45f };
        for (int i = 0; i < 4; i++)
        {
            GameObject tick = new GameObject($"T{i}", typeof(RectTransform));
            tick.transform.SetParent(_root.transform, false);
            Image img = tick.AddComponent<Image>();
            img.color = new Color(1, 1, 1, 0f);
            RectTransform trt = tick.GetComponent<RectTransform>();
            trt.anchorMin = trt.anchorMax = new Vector2(0.5f, 0.5f);
            trt.sizeDelta = new Vector2(2.5f, 8f);
            trt.anchoredPosition = offsets[i];
            trt.localRotation = Quaternion.Euler(0, 0, rotations[i]);
            _ticks[i] = img;
        }
    }
}
