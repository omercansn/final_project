using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Gestionnaire de l'interface utilisateur en jeu (HUD).
/// Crée dynamiquement tous les éléments UI au démarrage :
///   - Barre de santé animée (bas gauche)
///   - Réticule de visée minimaliste (centre)
///   - Panneau PDDA en temps réel (haut droite)
///   - Écran de mort avec statistiques (superposition plein écran)
///   - Chronomètre de survie (haut gauche)
///
/// Aucun objet Canvas préexistant n'est requis ; le script génère
/// l'intégralité de la hiérarchie UI via code.
/// </summary>
public class GameHUDManager : MonoBehaviour
{
    // ─── Références externes (auto-détectées si non assignées) ───
    [Header("Références (auto-détection si vide)")]
    [SerializeField] private PlayerHealth playerHealth;
    [SerializeField] private GameplayTelemetryCollector telemetryCollector;
    [SerializeField] private SpawnSettingsApplier spawnSettings;

    // ─── Configuration visuelle ───
    [Header("Thème visuel")]
    [SerializeField] private Color accentColor = new Color(0f, 0.85f, 0.65f, 1f);   // Vert néon
    [SerializeField] private Color dangerColor = new Color(1f, 0.25f, 0.2f, 1f);     // Rouge vif
    [SerializeField] private Color warningColor = new Color(1f, 0.75f, 0.1f, 1f);    // Jaune orangé
    [SerializeField] private Color panelBgColor = new Color(0.02f, 0.02f, 0.06f, 0.80f); // Noir profond

    // ─── Éléments UI internes ───
    private Canvas mainCanvas;
    private Image healthBarFill;
    private Image healthBarBg;
    private Text healthText;
    private Text survivalTimerText;
    private Text pddaHeaderText;
    private Text pddaBodyText;
    private Text stressLabelText;
    private Image stressIndicatorFill;
    private GameObject deathPanel;
    private Text deathTitleText;
    private Text deathStatsText;
    private Text deathRestartText;
    private RectTransform pddaPanel;

    // ─── État interne ───
    private float displayedHealth = 100f;
    private float targetHealth = 100f;
    private bool hudInitialized = false;

    // ─────────────────────────────────────────────
    //  INITIALISATION
    // ─────────────────────────────────────────────

    private void Start()
    {
        // Recherche automatique des dépendances
        if (playerHealth == null)
            playerHealth = FindFirstObjectByType<PlayerHealth>();
        if (telemetryCollector == null)
            telemetryCollector = FindFirstObjectByType<GameplayTelemetryCollector>();
        if (spawnSettings == null)
            spawnSettings = FindFirstObjectByType<SpawnSettingsApplier>();

        BuildHUD();

        // S'abonner à l'événement de changement de santé
        if (playerHealth != null)
            playerHealth.OnHealthChanged += OnHealthChanged;

        hudInitialized = true;
    }

    private void OnDestroy()
    {
        if (playerHealth != null)
            playerHealth.OnHealthChanged -= OnHealthChanged;
    }

    // ─────────────────────────────────────────────
    //  MISE À JOUR
    // ─────────────────────────────────────────────

    private void Update()
    {
        if (!hudInitialized) return;

        UpdateSurvivalTimer();
        UpdatePddaPanel();
        UpdateHealthBarSmooth();
        UpdateDeathScreen();

        // Touche Echap : retour au menu
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            ReturnToMenu();
        }
    }

    // ─────────────────────────────────────────────
    //  CONSTRUCTION DU HUD
    // ─────────────────────────────────────────────

    /// <summary>Construit l'intégralité de la hiérarchie UI.</summary>
    private void BuildHUD()
    {
        // Canvas principal (Screen Space - Overlay)
        GameObject canvasObj = new GameObject("HUD_Canvas");
        canvasObj.transform.SetParent(transform);
        mainCanvas = canvasObj.AddComponent<Canvas>();
        mainCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        mainCanvas.sortingOrder = 100;
        canvasObj.AddComponent<CanvasScaler>().uiScaleMode =
            CanvasScaler.ScaleMode.ScaleWithScreenSize;
        canvasObj.GetComponent<CanvasScaler>().referenceResolution =
            new Vector2(1920, 1080);
        canvasObj.AddComponent<GraphicRaycaster>();

        BuildCrosshair(canvasObj.transform);
        BuildHealthBar(canvasObj.transform);
        BuildSurvivalTimer(canvasObj.transform);
        BuildPddaPanel(canvasObj.transform);
        BuildDeathScreen(canvasObj.transform);
        BuildQuitButton(canvasObj.transform);

        // Indicateurs de direction des ennemis (flèches sur les bords)
        if (gameObject.GetComponent<EnemyDirectionIndicator>() == null)
            gameObject.AddComponent<EnemyDirectionIndicator>();
    }

    // ─── RÉTICULE DE VISÉE ───

    /// <summary>Réticule minimaliste en croix fine au centre de l'écran.</summary>
    private void BuildCrosshair(Transform parent)
    {
        GameObject container = CreateUIObject("Crosshair", parent);
        RectTransform rt = container.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(30, 30);

        Color crossColor = new Color(1f, 1f, 1f, 0.7f);
        float thickness = 2f;
        float length = 12f;
        float gap = 4f;

        // Quatre lignes autour du centre (haut, bas, gauche, droite)
        CreateLine(container.transform, "Top",    0, gap,    thickness, length, crossColor);
        CreateLine(container.transform, "Bottom", 0, -gap,   thickness, length, crossColor, true);
        CreateLine(container.transform, "Left",  -gap, 0,    length, thickness, crossColor);
        CreateLine(container.transform, "Right",  gap, 0,    length, thickness, crossColor, false, true);

        // Point central
        GameObject dot = CreateUIObject("Dot", container.transform);
        Image dotImg = dot.AddComponent<Image>();
        dotImg.color = accentColor;
        RectTransform dotRt = dot.GetComponent<RectTransform>();
        dotRt.sizeDelta = new Vector2(3, 3);
    }

    private void CreateLine(Transform parent, string name,
        float offsetX, float offsetY, float width, float height,
        Color color, bool flipY = false, bool flipX = false)
    {
        GameObject line = CreateUIObject(name, parent);
        Image img = line.AddComponent<Image>();
        img.color = color;
        RectTransform rt = line.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(width, height);

        float pivotX = flipX ? 0f : 0.5f;
        float pivotY = flipY ? 1f : 0.5f;

        if (name == "Top")    { rt.anchoredPosition = new Vector2(0, offsetY + height/2f); }
        if (name == "Bottom") { rt.anchoredPosition = new Vector2(0, offsetY - height/2f); }
        if (name == "Left")   { rt.anchoredPosition = new Vector2(offsetX - width/2f, 0); }
        if (name == "Right")  { rt.anchoredPosition = new Vector2(offsetX + width/2f, 0); }
    }

    // ─── BARRE DE SANTÉ ───

    /// <summary>Barre de santé avec dégradé de couleur (bas gauche).</summary>
    private void BuildHealthBar(Transform parent)
    {
        float barWidth = 280f;
        float barHeight = 14f;
        float margin = 30f;

        // Conteneur
        GameObject container = CreateUIObject("HealthBar_Container", parent);
        RectTransform crt = container.GetComponent<RectTransform>();
        crt.anchorMin = new Vector2(0, 0);
        crt.anchorMax = new Vector2(0, 0);
        crt.pivot = new Vector2(0, 0);
        crt.anchoredPosition = new Vector2(margin, margin);
        crt.sizeDelta = new Vector2(barWidth + 20, barHeight + 40);

        // Étiquette « PV »
        healthText = CreateTextElement(container.transform, "HealthLabel",
            "100 / 100", 13, accentColor,
            TextAnchor.MiddleLeft);
        RectTransform htRt = healthText.GetComponent<RectTransform>();
        htRt.anchorMin = new Vector2(0, 1);
        htRt.anchorMax = new Vector2(1, 1);
        htRt.pivot = new Vector2(0, 1);
        htRt.anchoredPosition = new Vector2(0, 0);
        htRt.sizeDelta = new Vector2(barWidth, 20);

        // Fond de la barre
        GameObject bgObj = CreateUIObject("HealthBar_Bg", container.transform);
        healthBarBg = bgObj.AddComponent<Image>();
        healthBarBg.color = new Color(0.15f, 0.15f, 0.2f, 0.85f);
        RectTransform bgRt = bgObj.GetComponent<RectTransform>();
        bgRt.anchorMin = new Vector2(0, 0);
        bgRt.anchorMax = new Vector2(0, 0);
        bgRt.pivot = new Vector2(0, 0);
        bgRt.anchoredPosition = new Vector2(0, 0);
        bgRt.sizeDelta = new Vector2(barWidth, barHeight);

        // Barre de remplissage
        GameObject fillObj = CreateUIObject("HealthBar_Fill", bgObj.transform);
        healthBarFill = fillObj.AddComponent<Image>();
        healthBarFill.color = accentColor;
        RectTransform fillRt = fillObj.GetComponent<RectTransform>();
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = new Vector2(1, 1);
        fillRt.offsetMin = Vector2.zero;
        fillRt.offsetMax = Vector2.zero;
        fillRt.pivot = new Vector2(0, 0.5f);

        // Bordure lumineuse (effet néon)
        GameObject border = CreateUIObject("HealthBar_Border", container.transform);
        Image borderImg = border.AddComponent<Image>();
        borderImg.color = Color.clear;
        Outline outline = border.AddComponent<Outline>();
        outline.effectColor = new Color(accentColor.r, accentColor.g, accentColor.b, 0.3f);
        outline.effectDistance = new Vector2(1, 1);
        RectTransform brt = border.GetComponent<RectTransform>();
        brt.anchorMin = new Vector2(0, 0);
        brt.anchorMax = new Vector2(0, 0);
        brt.pivot = new Vector2(0, 0);
        brt.anchoredPosition = new Vector2(-1, -1);
        brt.sizeDelta = new Vector2(barWidth + 2, barHeight + 2);
    }

    // ─── CHRONOMÈTRE DE SURVIE ───

    /// <summary>Temps de survie affiché en haut à gauche.</summary>
    private void BuildSurvivalTimer(Transform parent)
    {
        GameObject container = CreateUIObject("SurvivalTimer", parent);
        RectTransform crt = container.GetComponent<RectTransform>();
        crt.anchorMin = new Vector2(0, 1);
        crt.anchorMax = new Vector2(0, 1);
        crt.pivot = new Vector2(0, 1);
        crt.anchoredPosition = new Vector2(30, -20);
        crt.sizeDelta = new Vector2(200, 50);

        // Fond semi-transparent
        Image bg = container.AddComponent<Image>();
        bg.color = panelBgColor;

        survivalTimerText = CreateTextElement(container.transform, "TimerText",
            "00:00", 22, accentColor, TextAnchor.MiddleCenter);
        RectTransform trt = survivalTimerText.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(10, 0);
        trt.offsetMax = new Vector2(-10, 0);
    }

    // ─── PANNEAU PDDA ───

    /// <summary>Panneau d'état PDDA (haut droite) avec indicateur de stress.</summary>
    private void BuildPddaPanel(Transform parent)
    {
        float panelWidth = 300f;
        float panelHeight = 170f;

        // Conteneur principal
        GameObject container = CreateUIObject("PDDA_Panel", parent);
        pddaPanel = container.GetComponent<RectTransform>();
        pddaPanel.anchorMin = new Vector2(1, 1);
        pddaPanel.anchorMax = new Vector2(1, 1);
        pddaPanel.pivot = new Vector2(1, 1);
        pddaPanel.anchoredPosition = new Vector2(-15, -15);
        pddaPanel.sizeDelta = new Vector2(panelWidth, panelHeight);

        // Fond semi-transparent
        Image bg = container.AddComponent<Image>();
        bg.color = panelBgColor;

        // Bordure néon
        Outline borderOutline = container.AddComponent<Outline>();
        borderOutline.effectColor = new Color(accentColor.r, accentColor.g, accentColor.b, 0.25f);
        borderOutline.effectDistance = new Vector2(1, 1);

        float yPos = -8f;
        float lineH = 18f;

        // Titre : « PDDA »
        pddaHeaderText = CreateTextElement(container.transform, "Header",
            "PDDA MONITOR", 13, accentColor, TextAnchor.MiddleCenter);
        SetAnchored(pddaHeaderText, 0, yPos, panelWidth, lineH + 2);
        yPos -= lineH + 4;

        // Ligne de séparation
        GameObject sep = CreateUIObject("Separator", container.transform);
        Image sepImg = sep.AddComponent<Image>();
        sepImg.color = new Color(accentColor.r, accentColor.g, accentColor.b, 0.3f);
        RectTransform srt = sep.GetComponent<RectTransform>();
        srt.anchorMin = new Vector2(0, 1);
        srt.anchorMax = new Vector2(1, 1);
        srt.pivot = new Vector2(0.5f, 1);
        srt.anchoredPosition = new Vector2(0, yPos);
        srt.sizeDelta = new Vector2(-20, 1);
        yPos -= 6;

        // Corps du texte (métriques)
        pddaBodyText = CreateTextElement(container.transform, "Body",
            "...", 11, new Color(0.8f, 0.85f, 0.9f, 1f), TextAnchor.UpperLeft);
        SetAnchored(pddaBodyText, 12, yPos, panelWidth - 24, lineH * 3);
        yPos -= lineH * 3 + 4;

        // Barre de stress
        // Label
        stressLabelText = CreateTextElement(container.transform, "StressLabel",
            "STRESS: 0.000 [---]", 12, accentColor, TextAnchor.MiddleLeft);
        SetAnchored(stressLabelText, 12, yPos, panelWidth - 24, lineH);
        yPos -= lineH + 4;

        // Barre de fond
        GameObject stressBg = CreateUIObject("StressBar_Bg", container.transform);
        Image sBgImg = stressBg.AddComponent<Image>();
        sBgImg.color = new Color(0.15f, 0.15f, 0.2f, 0.9f);
        RectTransform sBgRt = stressBg.GetComponent<RectTransform>();
        sBgRt.anchorMin = new Vector2(0, 1);
        sBgRt.anchorMax = new Vector2(1, 1);
        sBgRt.pivot = new Vector2(0, 1);
        sBgRt.anchoredPosition = new Vector2(12, yPos);
        sBgRt.sizeDelta = new Vector2(-24, 8);

        // Barre de remplissage du stress
        GameObject stressFill = CreateUIObject("StressBar_Fill", stressBg.transform);
        stressIndicatorFill = stressFill.AddComponent<Image>();
        stressIndicatorFill.color = accentColor;
        RectTransform sFillRt = stressFill.GetComponent<RectTransform>();
        sFillRt.anchorMin = Vector2.zero;
        sFillRt.anchorMax = new Vector2(0.5f, 1);
        sFillRt.offsetMin = Vector2.zero;
        sFillRt.offsetMax = Vector2.zero;
        sFillRt.pivot = new Vector2(0, 0.5f);
    }

    // ─── ÉCRAN DE MORT ───

    /// <summary>Superposition plein écran affichée à la mort du joueur.</summary>
    private void BuildDeathScreen(Transform parent)
    {
        deathPanel = CreateUIObject("DeathScreen", parent);
        RectTransform drt = deathPanel.GetComponent<RectTransform>();
        drt.anchorMin = Vector2.zero;
        drt.anchorMax = Vector2.one;
        drt.offsetMin = Vector2.zero;
        drt.offsetMax = Vector2.zero;

        // Fond sombre semi-transparent
        Image bg = deathPanel.AddComponent<Image>();
        bg.color = new Color(0.02f, 0f, 0.05f, 0.85f);

        // Titre
        deathTitleText = CreateTextElement(deathPanel.transform, "DeathTitle",
            "SESSION TERMINEE", 36, dangerColor, TextAnchor.MiddleCenter);
        RectTransform ttRt = deathTitleText.GetComponent<RectTransform>();
        ttRt.anchorMin = new Vector2(0.1f, 0.55f);
        ttRt.anchorMax = new Vector2(0.9f, 0.7f);
        ttRt.offsetMin = Vector2.zero;
        ttRt.offsetMax = Vector2.zero;

        // Statistiques
        deathStatsText = CreateTextElement(deathPanel.transform, "DeathStats",
            "", 18, new Color(0.8f, 0.85f, 0.9f, 1f), TextAnchor.MiddleCenter);
        RectTransform dsRt = deathStatsText.GetComponent<RectTransform>();
        dsRt.anchorMin = new Vector2(0.15f, 0.35f);
        dsRt.anchorMax = new Vector2(0.85f, 0.55f);
        dsRt.offsetMin = Vector2.zero;
        dsRt.offsetMax = Vector2.zero;

        // Instruction de redémarrage
        deathRestartText = CreateTextElement(deathPanel.transform, "RestartHint",
            "[ ESPACE ]  ou  [ ENTREE ]  pour recommencer", 14,
            new Color(accentColor.r, accentColor.g, accentColor.b, 0.7f),
            TextAnchor.MiddleCenter);
        RectTransform drRt = deathRestartText.GetComponent<RectTransform>();
        drRt.anchorMin = new Vector2(0.2f, 0.22f);
        drRt.anchorMax = new Vector2(0.8f, 0.32f);
        drRt.offsetMin = Vector2.zero;
        drRt.offsetMax = Vector2.zero;

        deathPanel.SetActive(false);
    }

    // ─────────────────────────────────────────────
    //  MISES À JOUR EN TEMPS RÉEL
    // ─────────────────────────────────────────────

    /// <summary>Callback déclenché par PlayerHealth.OnHealthChanged.</summary>
    private void OnHealthChanged(float current, float max)
    {
        targetHealth = Mathf.Clamp(current, 0f, max);
        float ratio = targetHealth / max;

        // Mettre à jour le texte
        if (healthText != null)
            healthText.text = $"{Mathf.CeilToInt(targetHealth)} / {Mathf.CeilToInt(max)}";
    }

    /// <summary>Animation fluide de la barre de santé.</summary>
    private void UpdateHealthBarSmooth()
    {
        if (healthBarFill == null || playerHealth == null) return;

        displayedHealth = Mathf.Lerp(displayedHealth, targetHealth, Time.deltaTime * 8f);
        float ratio = displayedHealth / playerHealth.maxHealth;

        // Mise à jour de la largeur (via anchorMax.x)
        healthBarFill.rectTransform.anchorMax = new Vector2(ratio, 1);

        // Dégradé de couleur : vert → jaune → rouge
        if (ratio > 0.6f)
            healthBarFill.color = Color.Lerp(warningColor, accentColor, (ratio - 0.6f) / 0.4f);
        else if (ratio > 0.3f)
            healthBarFill.color = Color.Lerp(dangerColor, warningColor, (ratio - 0.3f) / 0.3f);
        else
            healthBarFill.color = dangerColor;
    }

    /// <summary>Met à jour le chronomètre de survie.</summary>
    private void UpdateSurvivalTimer()
    {
        if (survivalTimerText == null) return;

        float time = 0f;
        if (GameManager.Instance != null)
            time = GameManager.Instance.survivalTime;

        int minutes = Mathf.FloorToInt(time / 60f);
        int seconds = Mathf.FloorToInt(time % 60f);
        survivalTimerText.text = $"{minutes:00}:{seconds:00}";
    }

    /// <summary>Met à jour le panneau PDDA avec les métriques en temps réel.</summary>
    private void UpdatePddaPanel()
    {
        if (pddaBodyText == null) return;

        // Lire les métriques de télémétrie
        float acc = 0f, dmg = 0f, ttk = 0f;
        if (telemetryCollector != null)
        {
            acc = telemetryCollector.CurrentAccuracy;
            dmg = telemetryCollector.CurrentDamageTaken;
            ttk = telemetryCollector.CurrentTimeToKill;
        }

        // Lire les paramètres de difficulté
        float spawnInt = 2f;
        int enemies = 6, fronts = 3;
        if (spawnSettings != null)
        {
            spawnInt = spawnSettings.SpawnInterval;
            enemies = spawnSettings.MaxActiveEnemies;
            fronts = spawnSettings.ActiveSpawnPoints;
        }

        // Calculer le stress (sigma)
        float sigma = 0.45f * Mathf.Min(1f, dmg / 50f)
                    + 0.30f * Mathf.Min(1f, ttk / 8f)
                    + 0.25f * Mathf.Max(0f, 1f - acc);

        // Zone de stress
        string zone;
        Color zoneColor;
        if (sigma > 0.80f)      { zone = "CRITIQUE"; zoneColor = dangerColor; }
        else if (sigma > 0.65f) { zone = "ELEVE";    zoneColor = dangerColor; }
        else if (sigma > 0.35f) { zone = "NEUTRE";   zoneColor = accentColor; }
        else                    { zone = "FAIBLE";   zoneColor = warningColor; }

        // Mettre à jour le corps du texte
        pddaBodyText.text =
            $"Accuracy: {acc:F2}    Damage: {dmg:F0}\n" +
            $"TTK: {ttk:F1}s\n" +
            $"Spawn: {spawnInt:F1}s  Enemies: {enemies}  Fronts: {fronts}";

        // Mettre à jour le label de stress
        if (stressLabelText != null)
        {
            stressLabelText.text = $"STRESS: {sigma:F3}  [{zone}]";
            stressLabelText.color = zoneColor;
        }

        // Mettre à jour la barre de stress
        if (stressIndicatorFill != null)
        {
            stressIndicatorFill.rectTransform.anchorMax =
                new Vector2(Mathf.Clamp01(sigma), 1);
            stressIndicatorFill.color = zoneColor;
        }
    }

    /// <summary>Gère l'affichage de l'écran de mort.</summary>
    private void UpdateDeathScreen()
    {
        if (deathPanel == null) return;

        bool isGameOver = GameManager.Instance != null && GameManager.Instance.isGameOver;

        if (isGameOver && !deathPanel.activeSelf)
        {
            deathPanel.SetActive(true);

            float survTime = GameManager.Instance != null
                ? GameManager.Instance.survivalTime : 0f;
            int min = Mathf.FloorToInt(survTime / 60f);
            int sec = Mathf.FloorToInt(survTime % 60f);

            deathStatsText.text =
                $"Temps de survie : {min:00}:{sec:00}\n";
        }
        else if (!isGameOver && deathPanel.activeSelf)
        {
            deathPanel.SetActive(false);
        }

        // Clignotement du texte de redémarrage
        if (deathPanel.activeSelf && deathRestartText != null)
        {
            float alpha = Mathf.PingPong(Time.time * 1.5f, 1f) * 0.6f + 0.3f;
            Color c = deathRestartText.color;
            c.a = alpha;
            deathRestartText.color = c;
        }
    }

    // ─── BOUTON RETOUR AU MENU ───

    /// <summary>Bouton discret en haut à gauche pour quitter et arrêter le serveur.</summary>
    private void BuildQuitButton(Transform parent)
    {
        GameObject btnObj = CreateUIObject("QuitButton", parent);
        RectTransform brt = btnObj.GetComponent<RectTransform>();
        brt.anchorMin = new Vector2(0, 1);
        brt.anchorMax = new Vector2(0, 1);
        brt.pivot = new Vector2(0, 1);
        brt.anchoredPosition = new Vector2(30, -80);
        brt.sizeDelta = new Vector2(120, 32);

        Image btnBg = btnObj.AddComponent<Image>();
        btnBg.color = panelBgColor;

        Outline btnOutline = btnObj.AddComponent<Outline>();
        btnOutline.effectColor = new Color(1f, 0.25f, 0.2f, 0.35f);
        btnOutline.effectDistance = new Vector2(1, 1);

        Button btn = btnObj.AddComponent<Button>();
        ColorBlock cb = btn.colors;
        cb.normalColor = panelBgColor;
        cb.highlightedColor = new Color(1f, 0.25f, 0.2f, 0.15f);
        cb.pressedColor = new Color(1f, 0.25f, 0.2f, 0.3f);
        cb.fadeDuration = 0.1f;
        btn.colors = cb;
        btn.onClick.AddListener(ReturnToMenu);

        Text btnText = CreateTextElement(btnObj.transform, "QuitLabel",
            "ESC  MENU", 12, new Color(1f, 0.4f, 0.35f, 0.8f),
            TextAnchor.MiddleCenter);
        RectTransform trt = btnText.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = Vector2.zero;
        trt.offsetMax = Vector2.zero;
    }

    /// <summary>Arrêter le serveur et retourner au menu principal.</summary>
    private void ReturnToMenu()
    {
        // Arrêter le serveur PDDA
        if (PddaServerLauncher.Instance != null)
        {
            PddaServerLauncher.Instance.StopServer();
            Destroy(PddaServerLauncher.Instance.gameObject);
        }

        // Libérer le curseur
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        // Charger la scène du menu
        SceneManager.LoadScene("MainMenu");
    }

    // ─────────────────────────────────────────────
    //  UTILITAIRES DE CONSTRUCTION UI
    // ─────────────────────────────────────────────

    /// <summary>Crée un GameObject UI avec un RectTransform centré.</summary>
    private GameObject CreateUIObject(string name, Transform parent)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform));
        obj.transform.SetParent(parent, false);
        return obj;
    }

    /// <summary>Crée un élément Text UI avec les paramètres spécifiés.</summary>
    private Text CreateTextElement(Transform parent, string name,
        string content, int fontSize, Color color, TextAnchor alignment)
    {
        GameObject obj = CreateUIObject(name, parent);
        Text txt = obj.AddComponent<Text>();
        txt.text = content;
        txt.font = Font.CreateDynamicFontFromOSFont("Consolas", fontSize);
        txt.fontSize = fontSize;
        txt.color = color;
        txt.alignment = alignment;
        txt.horizontalOverflow = HorizontalWrapMode.Overflow;
        txt.verticalOverflow = VerticalWrapMode.Overflow;
        txt.supportRichText = true;
        return txt;
    }

    /// <summary>Position un RectTransform ancré en haut-gauche de son parent.</summary>
    private void SetAnchored(Text textElement, float x, float y, float w, float h)
    {
        RectTransform rt = textElement.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0, 1);
        rt.anchorMax = new Vector2(0, 1);
        rt.pivot = new Vector2(0, 1);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(w, h);
    }
}
