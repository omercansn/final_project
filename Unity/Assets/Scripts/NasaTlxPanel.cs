using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

/// <summary>
/// NASA-TLX subjective workload questionnaire. Seven 3-point items (Low/Medium/High)
/// covering mental, physical, temporal demand, performance, effort, frustration,
/// and music/sound effect on experience. Submission posts to Python /nasa_tlx;
/// ESC skips. OnComplete fires after submit or skip.
/// </summary>
public class NasaTlxPanel : MonoBehaviour
{
    /// <summary>Invoked once after the panel is dismissed (submit or skip).</summary>
    public Action OnComplete;

    private struct Item
    {
        public string Key;
        public string LabelKey;
    }

    private static readonly Item[] _items = new Item[]
    {
        new Item { Key = "mental_demand",   LabelKey = "tlx.mental" },
        new Item { Key = "physical_demand", LabelKey = "tlx.physical" },
        new Item { Key = "temporal_demand", LabelKey = "tlx.temporal" },
        new Item { Key = "performance",     LabelKey = "tlx.performance" },
        new Item { Key = "effort",          LabelKey = "tlx.effort" },
        new Item { Key = "frustration",     LabelKey = "tlx.frustration" },
        new Item { Key = "music_effect",    LabelKey = "tlx.music_effect" },
    };

    // 1 = Low, 2 = Medium, 3 = High. Default: 2 (Medium).
    private readonly Dictionary<string, int> _ratings = new Dictionary<string, int>();
    private GameObject _root;
    private bool _completed;

    private void Start()
    {
        foreach (var item in _items)
            _ratings[item.Key] = 2;
        BuildUI();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void Update()
    {
        if (UnityEngine.InputSystem.Keyboard.current != null &&
            UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame)
            Skip();
    }

    private void Submit()
    {
        StringBuilder sb = new StringBuilder("{");
        bool first = true;
        foreach (var kv in _ratings)
        {
            if (!first) sb.Append(",");
            sb.Append('"').Append(kv.Key).Append("\":").Append(kv.Value);
            first = false;
        }
        sb.Append("}");
        StartCoroutine(PostTlxThenComplete(sb.ToString()));
    }

    private void Skip() => Complete();

    private IEnumerator PostTlxThenComplete(string json)
    {
        using UnityWebRequest req = new UnityWebRequest(
            PddaApiClient.ServerBaseUrl + "/nasa_tlx", "POST");
        byte[] body = Encoding.UTF8.GetBytes(json);
        req.uploadHandler = new UploadHandlerRaw(body);
        req.downloadHandler = new DownloadHandlerBuffer();
        req.SetRequestHeader("Content-Type", "application/json");
        req.SetRequestHeader(PddaApiClient.TokenHeader, PddaApiClient.SessionToken);
        req.timeout = 3;
        yield return req.SendWebRequest();
        if (req.result != UnityWebRequest.Result.Success)
            Debug.LogWarning($"[NASA-TLX] POST failed: {req.error}");
        else
            Debug.Log("[NASA-TLX] Reponses enregistrees.");
        Complete();
    }

    private void Complete()
    {
        if (_completed) return;
        _completed = true;
        var cb = OnComplete;
        OnComplete = null;
        Destroy(gameObject);
        cb?.Invoke();
    }

    // -----------------------------------------------------------------------
    //  UI
    // -----------------------------------------------------------------------

    private void BuildUI()
    {
        _root = new GameObject("NasaTlxCanvas");
        _root.transform.SetParent(transform, false);
        Canvas canvas = _root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 300;
        var scaler = _root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        _root.AddComponent<GraphicRaycaster>();

        GameObject bg = new GameObject("Backdrop");
        bg.transform.SetParent(_root.transform, false);
        Image bgImg = bg.AddComponent<Image>();
        bgImg.color = new Color(0f, 0f, 0f, 0.97f);
        RectTransform bgRt = bg.GetComponent<RectTransform>();
        bgRt.anchorMin = Vector2.zero;
        bgRt.anchorMax = Vector2.one;
        bgRt.offsetMin = bgRt.offsetMax = Vector2.zero;

        const float CARD_W = 720f;
        const float CARD_H = 600f;

        GameObject card = new GameObject("Card");
        card.transform.SetParent(_root.transform, false);
        card.AddComponent<Image>().color = new Color(0.10f, 0.10f, 0.12f, 1f);
        RectTransform cardRt = card.GetComponent<RectTransform>();
        cardRt.anchorMin = new Vector2(0.5f, 0.5f);
        cardRt.anchorMax = new Vector2(0.5f, 0.5f);
        cardRt.pivot = new Vector2(0.5f, 0.5f);
        cardRt.sizeDelta = new Vector2(CARD_W, CARD_H);
        Outline cardOutline = card.AddComponent<Outline>();
        cardOutline.effectColor = new Color(0.3f, 0.5f, 0.7f, 0.6f);
        cardOutline.effectDistance = new Vector2(1, 1);

        AddText(card.transform, "Title", LocalizationManager.Get("tlx.title"),
            26, Color.white, new Vector2(0, CARD_H / 2f - 32f), new Vector2(680, 36),
            TextAnchor.MiddleCenter, FontStyle.Bold);
        AddText(card.transform, "Subtitle", LocalizationManager.Get("tlx.subtitle"),
            13, new Color(0.72f, 0.72f, 0.72f), new Vector2(0, CARD_H / 2f - 60f),
            new Vector2(680, 22), TextAnchor.MiddleCenter, FontStyle.Italic);

        float topY     = CARD_H / 2f - 100f;
        float rowH     = 68f;   // enough for label + optional second line
        float labelX   = -CARD_W / 2f + 170f;
        float groupCX  = 155f;
        float btnW     = 112f;
        float btnH     = 32f;
        float btnGap   = 6f;

        string[] btnLabels = {
            LocalizationManager.Get("tlx.anchor.low"),
            LocalizationManager.Get("tlx.anchor.medium"),
            LocalizationManager.Get("tlx.anchor.high"),
        };

        // Horizontal separator before music question
        int musicIdx = _items.Length - 1;

        for (int i = 0; i < _items.Length; i++)
        {
            float y = topY - i * rowH;

            // Thin separator before the music question
            if (i == musicIdx)
            {
                GameObject sep = new GameObject("Sep");
                sep.transform.SetParent(card.transform, false);
                Image sepImg = sep.AddComponent<Image>();
                sepImg.color = new Color(0.4f, 0.4f, 0.5f, 0.3f);
                RectTransform sepRt = sep.GetComponent<RectTransform>();
                sepRt.anchorMin = new Vector2(0.5f, 0.5f);
                sepRt.anchorMax = new Vector2(0.5f, 0.5f);
                sepRt.pivot = new Vector2(0.5f, 0.5f);
                sepRt.anchoredPosition = new Vector2(0, y + rowH / 2f + 6f);
                sepRt.sizeDelta = new Vector2(CARD_W - 60f, 1f);
            }

            string key = _items[i].Key;
            AddText(card.transform, $"Lbl{i}", LocalizationManager.Get(_items[i].LabelKey),
                14, Color.white, new Vector2(labelX, y), new Vector2(290, 40),
                TextAnchor.MiddleLeft, FontStyle.Normal);

            AddThreeButtons(card.transform, key, y, groupCX, btnW, btnH, btnGap, btnLabels);
        }

        float btnY = -CARD_H / 2f + 46f;
        Button submitBtn = AddButton(card.transform, "SubmitBtn",
            LocalizationManager.Get("tlx.submit"),
            new Vector2(-90, btnY), new Vector2(160, 42),
            new Color(0.20f, 0.50f, 0.30f, 1f));
        submitBtn.onClick.AddListener(Submit);

        Button skipBtn = AddButton(card.transform, "SkipBtn",
            LocalizationManager.Get("tlx.skip"),
            new Vector2(90, btnY), new Vector2(160, 42),
            new Color(0.32f, 0.32f, 0.32f, 1f));
        skipBtn.onClick.AddListener(Skip);
    }

    private void AddThreeButtons(Transform parent, string key, float y,
        float groupCenterX, float btnW, float btnH, float btnGap, string[] labels)
    {
        Color selColor   = new Color(0.18f, 0.52f, 0.78f, 1f);
        Color unselColor = new Color(0.20f, 0.20f, 0.23f, 1f);
        Color txtSel     = Color.white;
        Color txtUnsel   = new Color(0.60f, 0.60f, 0.60f);

        float step = btnW + btnGap;
        float[] offsets = { -step, 0f, step };
        int[]   values  = { 1, 2, 3 };

        Image[] imgs = new Image[3];
        Text[]  txts = new Text[3];

        for (int b = 0; b < 3; b++)
        {
            int   val = values[b];
            float x   = groupCenterX + offsets[b];

            GameObject obj = new GameObject($"{key}_Btn{val}");
            obj.transform.SetParent(parent, false);
            RectTransform rt = obj.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot     = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(btnW, btnH);

            Image img = obj.AddComponent<Image>();
            img.color = (val == 2) ? selColor : unselColor;
            imgs[b] = img;

            obj.AddComponent<Button>();

            GameObject txtObj = new GameObject("Lbl");
            txtObj.transform.SetParent(obj.transform, false);
            Text t = txtObj.AddComponent<Text>();
            t.text      = labels[b];
            t.font      = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize  = 14;
            t.alignment = TextAnchor.MiddleCenter;
            t.color     = (val == 2) ? txtSel : txtUnsel;
            txts[b] = t;
            RectTransform tRt = txtObj.GetComponent<RectTransform>();
            tRt.anchorMin = Vector2.zero;
            tRt.anchorMax = Vector2.one;
            tRt.offsetMin = tRt.offsetMax = Vector2.zero;

            int capturedB = b;
            obj.GetComponent<Button>().onClick.AddListener(() =>
            {
                _ratings[key] = val;
                for (int j = 0; j < 3; j++)
                {
                    bool sel = (j == capturedB);
                    imgs[j].color = sel ? selColor : unselColor;
                    txts[j].color = sel ? txtSel   : txtUnsel;
                }
            });
        }
    }

    // -----------------------------------------------------------------------
    //  Helpers
    // -----------------------------------------------------------------------

    private static Text AddText(Transform parent, string objName, string content,
        int fontSize, Color color, Vector2 pos, Vector2 size,
        TextAnchor align, FontStyle style)
    {
        GameObject obj = new GameObject(objName);
        obj.transform.SetParent(parent, false);
        Text t = obj.AddComponent<Text>();
        t.text      = content;
        t.font      = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.fontSize  = fontSize;
        t.alignment = align;
        t.color     = color;
        t.fontStyle = style;
        RectTransform rt = obj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot     = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return t;
    }

    private static Button AddButton(Transform parent, string objName, string label,
        Vector2 pos, Vector2 size, Color bgColor)
    {
        GameObject obj = new GameObject(objName);
        obj.transform.SetParent(parent, false);
        RectTransform rt = obj.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot     = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;

        obj.AddComponent<Image>().color = bgColor;
        Button btn = obj.AddComponent<Button>();

        GameObject txtObj = new GameObject("Text");
        txtObj.transform.SetParent(obj.transform, false);
        Text t = txtObj.AddComponent<Text>();
        t.text      = label;
        t.font      = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.fontSize  = 16;
        t.alignment = TextAnchor.MiddleCenter;
        t.color     = Color.white;
        RectTransform tRt = txtObj.GetComponent<RectTransform>();
        tRt.anchorMin = Vector2.zero;
        tRt.anchorMax = Vector2.one;
        tRt.offsetMin = tRt.offsetMax = Vector2.zero;

        return btn;
    }
}
