using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Gère l'affichage du panneau PDDA avec les métriques en temps réel.
/// </summary>
public class HUDPddaPanel : MonoBehaviour
{
    private Text pddaBodyText;
    private Text stressLabelText;
    private Image stressIndicatorFill;
    private GameplayTelemetryCollector telemetryCollector;
    private SpawnSettingsApplier spawnSettings;
    private Color accentColor;
    private Color dangerColor;
    private Color warningColor;

    public void Initialize(
        Transform parent,
        GameplayTelemetryCollector telemetry,
        SpawnSettingsApplier spawn,
        Color accent,
        Color danger,
        Color warning,
        Color panelBg
    )
    {
        telemetryCollector = telemetry;
        spawnSettings = spawn;
        accentColor = accent;
        dangerColor = danger;
        warningColor = warning;

        float panelWidth = 360f;
        float panelHeight = 250f;

        GameObject container = new GameObject("PDDA_Panel", typeof(RectTransform));
        container.transform.SetParent(parent, false);
        RectTransform pddaPanel = container.GetComponent<RectTransform>();
        pddaPanel.anchorMin = pddaPanel.anchorMax = pddaPanel.pivot = new Vector2(1, 1);
        pddaPanel.anchoredPosition = new Vector2(-15, -15);
        pddaPanel.sizeDelta = new Vector2(panelWidth, panelHeight);

        Image bg = container.AddComponent<Image>();
        bg.color = panelBg;

        Outline borderOutline = container.AddComponent<Outline>();
        borderOutline.effectColor = new Color(accentColor.r, accentColor.g, accentColor.b, 0.25f);
        borderOutline.effectDistance = new Vector2(1, 1);

        float yPos = -8f;
        float lineH = 18f;

        Text header = CreateTextElement(
            container.transform,
            "Header",
            LocalizationManager.Get("pdda.title"),
            13,
            accentColor,
            TextAnchor.MiddleCenter
        );
        LocalizationManager.OnLanguageChanged += () =>
        {
            if (header != null)
            {
                header.text = LocalizationManager.Get("pdda.title");
            }
        };
        SetAnchored(header, 0, yPos, panelWidth, lineH + 2);
        yPos -= lineH + 4;

        GameObject sep = new GameObject("Separator", typeof(RectTransform));
        sep.transform.SetParent(container.transform, false);
        Image sepImg = sep.AddComponent<Image>();
        sepImg.color = new Color(accentColor.r, accentColor.g, accentColor.b, 0.3f);
        RectTransform srt = sep.GetComponent<RectTransform>();
        srt.anchorMin = new Vector2(0, 1);
        srt.anchorMax = new Vector2(1, 1);
        srt.pivot = new Vector2(0.5f, 1);
        srt.anchoredPosition = new Vector2(0, yPos);
        srt.sizeDelta = new Vector2(-20, 1);
        yPos -= 6;

        // Body content is six lines: stats (×2), separator, then 3 meta lines.
        // Sized to 6 × lineH so nothing overflows on the bottom edge.
        const int bodyLines = 6;
        pddaBodyText = CreateTextElement(
            container.transform,
            "Body",
            "...",
            11,
            new Color(0.8f, 0.85f, 0.9f, 1f),
            TextAnchor.UpperLeft
        );
        SetAnchored(pddaBodyText, 12, yPos, panelWidth - 24, lineH * bodyLines);
        yPos -= lineH * bodyLines + 4;

        stressLabelText = CreateTextElement(
            container.transform,
            "StressLabel",
            "STRESS: 0.000 [---]",
            12,
            accentColor,
            TextAnchor.MiddleLeft
        );
        SetAnchored(stressLabelText, 12, yPos, panelWidth - 24, lineH);
        yPos -= lineH + 4;

        GameObject stressBg = new GameObject("StressBar_Bg", typeof(RectTransform));
        stressBg.transform.SetParent(container.transform, false);
        Image sBgImg = stressBg.AddComponent<Image>();
        sBgImg.color = new Color(0.15f, 0.15f, 0.2f, 0.9f);
        RectTransform sBgRt = stressBg.GetComponent<RectTransform>();
        sBgRt.anchorMin = sBgRt.anchorMax = new Vector2(0, 1);
        sBgRt.pivot = new Vector2(0, 1);
        sBgRt.anchoredPosition = new Vector2(12, yPos);
        sBgRt.sizeDelta = new Vector2(-24, 8);

        GameObject stressFill = new GameObject("StressBar_Fill", typeof(RectTransform));
        stressFill.transform.SetParent(stressBg.transform, false);
        stressIndicatorFill = stressFill.AddComponent<Image>();
        stressIndicatorFill.color = accentColor;
        RectTransform sFillRt = stressFill.GetComponent<RectTransform>();
        sFillRt.anchorMin = Vector2.zero;
        sFillRt.anchorMax = new Vector2(0.5f, 1);
        sFillRt.offsetMin = sFillRt.offsetMax = Vector2.zero;
        sFillRt.pivot = new Vector2(0, 0.5f);
    }

    private void Update()
    {
        if (pddaBodyText == null) return;

        float acc = 0.5f, dmg = 0f, ttk = 2.5f;
        if (telemetryCollector != null)
        {
            acc = telemetryCollector.CurrentAccuracy;
            dmg = telemetryCollector.CurrentDamageTaken;
            ttk = telemetryCollector.CurrentTimeToKill;
        }

        float spawnInt = 2f;
        int enemies = 6, fronts = 3;
        if (spawnSettings != null)
        {
            spawnInt = spawnSettings.SpawnInterval;
            enemies = spawnSettings.MaxActiveEnemies;
            fronts = spawnSettings.ActiveSpawnPoints;
        }

        // Recuperer la metadata du backend DDA
        string metaInfo = LocalizationManager.Get("pdda.waiting");
        var meta = PddaApiClient.LastMeta;
        if (meta != null)
        {
            bool isCalib = meta.controller == "calibration";
            string modeLabel = isCalib ? LocalizationManager.Get("pdda.calib") : meta.controller;
            metaInfo = string.Join(
                "\n",
                $"{LocalizationManager.Get("pdda.qstate")}: {meta.state_idx} | "
                + $"{LocalizationManager.Get("pdda.diffidx")}: {meta.diff_idx}",
                $"{LocalizationManager.Get("pdda.reward")}: {meta.reward:F2} | "
                + $"{LocalizationManager.Get("pdda.action")}: {meta.action}",
                $"{LocalizationManager.Get("pdda.bsigma")}: {meta.sigma:F3} | "
                + $"{LocalizationManager.Get("pdda.mode")}: {modeLabel}"
            );
        }

        // Stress instantané basé sur la fenêtre glissante
        // HUD ağırlıklarını güncelleyerek Backend ile senkronize ediyoruz
        // (Hasara ağırlık veriyoruz: %50 Dmg, %28.5 TTK, %21.5 Acc)
                float sigma = meta != null
                        ? meta.sigma
                        : 0.50f * Mathf.Min(1f, dmg / 50f)
                            + 0.285f * Mathf.Min(1f, ttk / 8f)
                            + 0.215f * Mathf.Max(0f, 1f - acc);

        string zoneKey;
        Color zoneColor;
        if (sigma > 0.80f)      { zoneKey = "stress.zone.critical"; zoneColor = dangerColor; }
        else if (sigma > 0.65f) { zoneKey = "stress.zone.high";     zoneColor = dangerColor; }
        else if (sigma > 0.35f) { zoneKey = "stress.zone.neutral";  zoneColor = accentColor; }
        else                    { zoneKey = "stress.zone.low";      zoneColor = warningColor; }
        string zone = LocalizationManager.Get(zoneKey);

        pddaBodyText.text = string.Join(
            "\n",
            $"{LocalizationManager.Get("pdda.acc")}: {acc:F2} | "
            + $"{LocalizationManager.Get("pdda.dmg")}: {dmg:F0} | "
            + $"{LocalizationManager.Get("pdda.ttk")}: {ttk:F1}s",
            $"{LocalizationManager.Get("pdda.spawn")}: {spawnInt:F1}s | "
            + $"{LocalizationManager.Get("pdda.enemies")}: {enemies} | "
            + $"{LocalizationManager.Get("pdda.fronts")}: {fronts}",
            "---",
            metaInfo
        );

        if (stressLabelText != null)
        {
            stressLabelText.text =
                $"{LocalizationManager.Get("pdda.stress.prefix")}: {sigma:F3}  [{zone}]";
            stressLabelText.color = zoneColor;
        }

        if (stressIndicatorFill != null)
        {
            stressIndicatorFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(sigma), 1);
            stressIndicatorFill.color = zoneColor;
        }
    }

    private Text CreateTextElement(
        Transform parent,
        string name,
        string content,
        int fontSize,
        Color color,
        TextAnchor alignment
    )
    {
        GameObject obj = new GameObject(name, typeof(RectTransform));
        obj.transform.SetParent(parent, false);
        Text txt = obj.AddComponent<Text>();
        txt.text = content;
        txt.font = Font.CreateDynamicFontFromOSFont("Consolas", fontSize);
        txt.color = color;
        txt.alignment = alignment;
        txt.horizontalOverflow = HorizontalWrapMode.Overflow;
        txt.verticalOverflow = VerticalWrapMode.Overflow;
        return txt;
    }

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
