using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Gère l'affichage de l'écran de fin de partie (mort).
/// </summary>
public class HUDDeathScreen : MonoBehaviour
{
    private GameObject deathPanel;
    private Text deathTitleLabel;
    private Text deathStatsText;
    private Text deathRestartText;
    private Color dangerColor;
    private Color accentColor;
    private bool _lastGameOverState = false;

    public void Initialize(Transform parent, Color danger, Color accent)
    {
        dangerColor = danger;
        accentColor = accent;

        deathPanel = new GameObject("DeathScreen", typeof(RectTransform));
        deathPanel.transform.SetParent(parent, false);
        RectTransform drt = deathPanel.GetComponent<RectTransform>();
        drt.anchorMin = Vector2.zero;
        drt.anchorMax = Vector2.one;
        drt.offsetMin = drt.offsetMax = Vector2.zero;

        Image bg = deathPanel.AddComponent<Image>();
        bg.color = new Color(0.02f, 0f, 0.05f, 0.85f);

        deathTitleLabel = CreateTextElement(
            deathPanel.transform,
            "DeathTitle",
            LocalizationManager.Get("death.title"),
            36,
            dangerColor,
            TextAnchor.MiddleCenter
        );
        RectTransform ttRt = deathTitleLabel.GetComponent<RectTransform>();
        ttRt.anchorMin = new Vector2(0.1f, 0.55f);
        ttRt.anchorMax = new Vector2(0.9f, 0.7f);
        ttRt.offsetMin = ttRt.offsetMax = Vector2.zero;

        deathStatsText = CreateTextElement(
            deathPanel.transform,
            "DeathStats",
            "",
            18,
            new Color(0.85f, 0.9f, 0.95f, 1f),
            TextAnchor.MiddleCenter
        );
        deathStatsText.supportRichText = true;
        RectTransform dsRt = deathStatsText.GetComponent<RectTransform>();
        // Bande plus large pour accueillir le bloc de stats multi-lignes aligné.
        dsRt.anchorMin = new Vector2(0.20f, 0.30f);
        dsRt.anchorMax = new Vector2(0.80f, 0.55f);
        dsRt.offsetMin = dsRt.offsetMax = Vector2.zero;

        deathRestartText = CreateTextElement(deathPanel.transform, "RestartHint",
            LocalizationManager.Get("death.restart"), 14,
            new Color(accentColor.r, accentColor.g, accentColor.b, 0.7f), TextAnchor.MiddleCenter);

        // Rebuild localized labels when the language changes.
        LocalizationManager.OnLanguageChanged += () =>
        {
            if (deathPanel != null && deathPanel.activeSelf)
            {
                var gm = GameManager.Instance;
                bool go = gm != null && gm.isGameOver;
                RefreshDeathPanel(go, gm);
                if (deathStatsText != null)
                    deathStatsText.text = BuildStatsText();
            }
        };
        RectTransform drRt = deathRestartText.GetComponent<RectTransform>();
        drRt.anchorMin = new Vector2(0.2f, 0.22f);
        drRt.anchorMax = new Vector2(0.8f, 0.32f);
        drRt.offsetMin = drRt.offsetMax = Vector2.zero;

        deathPanel.SetActive(false);
    }

    private void Update()
    {
        if (deathPanel == null) return;

        var gm = GameManager.Instance;
        bool isGameOver = gm != null && gm.isGameOver;
        bool isRespawning = gm != null && gm.IsRespawning;
        bool showPanel = isGameOver || isRespawning;

        if (showPanel && !deathPanel.activeSelf)
        {
            deathPanel.SetActive(true);
            RefreshDeathPanel(isGameOver, gm);
            _lastGameOverState = isGameOver;
        }
        else if (!showPanel && deathPanel.activeSelf)
        {
            deathPanel.SetActive(false);
        }
        else if (deathPanel.activeSelf && isGameOver != _lastGameOverState)
        {
            // State changed from respawn to game over — refresh labels.
            RefreshDeathPanel(isGameOver, gm);
            _lastGameOverState = isGameOver;
        }

        if (deathPanel.activeSelf && deathRestartText != null)
        {
            float alpha = Mathf.PingPong(Time.time * 1.5f, 1f) * 0.6f + 0.3f;
            Color c = deathRestartText.color;
            c.a = alpha;
            deathRestartText.color = c;
        }
    }

    private void RefreshDeathPanel(bool isGameOver, GameManager gm)
    {
        if (deathTitleLabel != null)
        {
            deathTitleLabel.text = isGameOver
                ? LocalizationManager.Get("death.gameover.title")
                : LocalizationManager.Get("death.life.lost");
            deathTitleLabel.color = isGameOver ? dangerColor : new Color(1f, 0.65f, 0f, 1f);
        }

        if (deathStatsText != null)
            deathStatsText.text = BuildStatsText();

        if (deathRestartText != null)
        {
            if (isGameOver)
            {
                deathRestartText.text = LocalizationManager.Get("death.gameover.hint");
            }
            else
            {
                int lives = gm != null ? gm.LivesRemaining : 0;
                deathRestartText.text = LocalizationManager.Format("death.respawn.hint", lives);
            }
        }
    }

    /// <summary>
    /// Build the multi-line summary shown on the death panel. Pulls from
    /// GameplayTelemetryCollector for raw counters and PddaApiClient.LastMeta
    /// for the latest sigma value (used to label the flow zone).
    /// </summary>
    private string BuildStatsText()
    {
        float survTime = GameManager.Instance != null ? GameManager.Instance.survivalTime : 0f;
        int min = Mathf.FloorToInt(survTime / 60f);
        int sec = Mathf.FloorToInt(survTime % 60f);

        var tc = GameplayTelemetryCollector.Instance;
        int kills = tc != null ? tc.SessionKills : 0;
        int shots = tc != null ? tc.SessionShotsFired : 0;
        int hits  = tc != null ? tc.SessionShotsHit : 0;
        float acc = (tc != null && shots > 0) ? (float)hits / shots : 0f;
        float dmg = tc != null ? tc.SessionDamageTaken : 0f;
        float ttk = tc != null ? tc.SessionAvgTtk : 0f;

        // Sigma + zone label come from the last decision returned by Python.
        var meta = PddaApiClient.LastMeta;
        string lblStress = LocalizationManager.Get("death.stress");
        string sigmaLine;
        if (meta != null)
        {
            string zoneKey;
            Color zoneColor;
            if (meta.sigma < 0.35f)
            {
                zoneKey = "stress.zone.low";
                zoneColor = new Color(0.5f, 1f, 0.6f);
            }
            else if (meta.sigma > 0.65f)
            {
                zoneKey = "stress.zone.high";
                zoneColor = new Color(1f, 0.5f, 0.5f);
            }
            else
            {
                zoneKey = "stress.zone.flow";
                zoneColor = new Color(1f, 0.85f, 0.4f);
            }
            string hex = ColorUtility.ToHtmlStringRGB(zoneColor);
            sigmaLine =
                $"{lblStress,-18}: {meta.sigma:F2}   "
                + $"<color=#{hex}>[{LocalizationManager.Get(zoneKey)}]</color>";
        }
        else
        {
            sigmaLine = $"{lblStress,-18}: -";
        }

        // Use rich text so the zone label can be coloured.
        deathStatsText.supportRichText = true;
        string lblSurv  = LocalizationManager.Get("death.survival");
        string lblKills = LocalizationManager.Get("death.kills");
        string lblShots = LocalizationManager.Get("death.shots");
        string lblPrec  = LocalizationManager.Get("death.precision");
        string lblDmg   = LocalizationManager.Get("death.damage");
        string lblTtk   = LocalizationManager.Get("death.ttk");
        string lblLives = LocalizationManager.Get("death.lives");
        var gm = GameManager.Instance;
        int livesLeft = gm != null ? gm.LivesRemaining : 0;
        int maxLives  = gm != null ? gm.maxLives : 3;
        string livesLine = $"{lblLives,-18}: {livesLeft} / {maxLives}";
        return string.Join(
            "\n",
            livesLine,
            $"{lblSurv,-18}: {min:00}:{sec:00}",
            $"{lblKills,-18}: {kills}",
            $"{lblShots,-18}: {hits} / {shots}    ({lblPrec} {acc * 100f:F1}%)",
            $"{lblDmg,-18}: {dmg:F0} HP",
            $"{lblTtk,-18}: {ttk:F2} s",
            sigmaLine
        );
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
        txt.font = UIFont.Get();
        txt.color = color;
        txt.alignment = alignment;
        txt.horizontalOverflow = HorizontalWrapMode.Overflow;
        txt.verticalOverflow = VerticalWrapMode.Overflow;
        return txt;
    }
}
