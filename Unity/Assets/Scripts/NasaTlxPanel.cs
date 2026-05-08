using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

/// <summary>
/// NASA-TLX subjective workload questionnaire. Six 0-100 sliders covering
/// mental, physical, temporal demand, performance, effort, frustration.
/// Submission posts to Python /nasa_tlx; ESC skips. After submit/skip, the
/// optional <see cref="OnComplete"/> callback fires so the caller can chain
/// additional teardown (e.g. stopping the server and loading MainMenu).
///
/// Used to correlate measured sigma with perceived stress (validation of the
/// stress score), as planned in the third intermediate report.
/// </summary>
public class NasaTlxPanel : MonoBehaviour
{
    /// <summary>Invoked once after the panel is dismissed (submit or skip).</summary>
    public Action OnComplete;

    private struct Item
    {
        public string Key;       // payload key sent to backend
        public string LabelKey;  // localization key for the question
        public string LeftKey;   // localization key for low-anchor
        public string RightKey;  // localization key for high-anchor
    }

    // Items use loc keys; actual strings are resolved at BuildUI() time so the
    // panel respects the active language.
    private static readonly Item[] _items = new Item[]
    {
        new Item
        {
            Key = "mental_demand",
            LabelKey = "tlx.mental",
            LeftKey = "tlx.anchor.low",
            RightKey = "tlx.anchor.high",
        },
        new Item
        {
            Key = "physical_demand",
            LabelKey = "tlx.physical",
            LeftKey = "tlx.anchor.low",
            RightKey = "tlx.anchor.high",
        },
        new Item
        {
            Key = "temporal_demand",
            LabelKey = "tlx.temporal",
            LeftKey = "tlx.anchor.low",
            RightKey = "tlx.anchor.high",
        },
        new Item
        {
            Key = "performance",
            LabelKey = "tlx.performance",
            LeftKey = "tlx.anchor.good",
            RightKey = "tlx.anchor.bad",
        },
        new Item
        {
            Key = "effort",
            LabelKey = "tlx.effort",
            LeftKey = "tlx.anchor.low",
            RightKey = "tlx.anchor.high",
        },
        new Item
        {
            Key = "frustration",
            LabelKey = "tlx.frustration",
            LeftKey = "tlx.anchor.low",
            RightKey = "tlx.anchor.high",
        },
    };

    private readonly Dictionary<string, Slider> _sliders = new Dictionary<string, Slider>();
    private GameObject _root;
    private bool _completed;

    private void Start()
    {
        BuildUI();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void Update()
    {
        if (UnityEngine.InputSystem.Keyboard.current != null &&
            UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            Skip();
        }
    }

    private void Submit()
    {
        StringBuilder sb = new StringBuilder("{");
        bool first = true;
        foreach (var kv in _sliders)
        {
            if (!first) sb.Append(",");
            sb.Append('"').Append(kv.Key).Append("\":").Append((int)kv.Value.value);
            first = false;
        }
        sb.Append("}");
        StartCoroutine(PostTlxThenComplete(sb.ToString()));
    }

    private void Skip()
    {
        Complete();
    }

    private IEnumerator PostTlxThenComplete(string json)
    {
        using UnityWebRequest req = new UnityWebRequest(
            PddaApiClient.ServerBaseUrl + "/nasa_tlx",
            "POST"
        );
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

    // --- UI ----------------------------------------------------------------
    //
    // Layout uses anchor-based sizing so the card scales down on small
    // resolutions instead of clipping the bottom buttons. The card is sized
    // as a fraction of the screen with a minimum and a maximum so the
    // sliders don't get unreadable on tiny displays or absurdly wide on 4K.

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

        // Fully-opaque backdrop so any leftover HUD elements are hidden.
        GameObject bg = new GameObject("Backdrop");
        bg.transform.SetParent(_root.transform, false);
        Image bgImg = bg.AddComponent<Image>();
        bgImg.color = new Color(0f, 0f, 0f, 0.97f);
        RectTransform bgRt = bg.GetComponent<RectTransform>();
        bgRt.anchorMin = Vector2.zero;
        bgRt.anchorMax = Vector2.one;
        bgRt.offsetMin = bgRt.offsetMax = Vector2.zero;

        // Card: anchored centre, fixed virtual size that the CanvasScaler shrinks proportionally.
        const float CARD_W = 680f;
        const float CARD_H = 560f;

        GameObject card = new GameObject("Card");
        card.transform.SetParent(_root.transform, false);
        Image cardImg = card.AddComponent<Image>();
        cardImg.color = new Color(0.10f, 0.10f, 0.12f, 1f);
        RectTransform cardRt = card.GetComponent<RectTransform>();
        cardRt.anchorMin = new Vector2(0.5f, 0.5f);
        cardRt.anchorMax = new Vector2(0.5f, 0.5f);
        cardRt.pivot = new Vector2(0.5f, 0.5f);
        cardRt.sizeDelta = new Vector2(CARD_W, CARD_H);

        Outline cardOutline = card.AddComponent<Outline>();
        cardOutline.effectColor = new Color(0.3f, 0.5f, 0.7f, 0.6f);
        cardOutline.effectDistance = new Vector2(1, 1);

        // Header
        AddText(card.transform, "Title", LocalizationManager.Get("tlx.title"),
            26, Color.white, new Vector2(0, CARD_H / 2f - 32f), new Vector2(640, 36),
            TextAnchor.MiddleCenter, FontStyle.Bold);
        AddText(card.transform, "Subtitle",
            LocalizationManager.Get("tlx.subtitle"),
            14, new Color(0.72f, 0.72f, 0.72f), new Vector2(0, CARD_H / 2f - 60f),
            new Vector2(640, 22), TextAnchor.MiddleCenter, FontStyle.Italic);

        // Sliders area
        // Items vertical layout: each row = label (left) + slider + value (right) + anchors below
        float topY  =  CARD_H / 2f - 100f;
        float rowH  =  56f;
        float labelX  = -CARD_W / 2f + 145f;
        float sliderX = 50f;
        float valueX  = CARD_W / 2f - 40f;
        float sliderW = 300f;

        for (int i = 0; i < _items.Length; i++)
        {
            float y = topY - i * rowH;
            AddText(card.transform, $"Lbl{i}", LocalizationManager.Get(_items[i].LabelKey),
                15, Color.white, new Vector2(labelX, y), new Vector2(250, 22),
                TextAnchor.MiddleLeft, FontStyle.Normal);

            Slider slider = AddSlider(card.transform, $"Slider{i}",
                new Vector2(sliderX, y), new Vector2(sliderW, 18));
            _sliders[_items[i].Key] = slider;

            AddText(card.transform, $"L{i}", LocalizationManager.Get(_items[i].LeftKey),
                11, new Color(0.55f, 0.55f, 0.55f),
                new Vector2(sliderX - sliderW / 2f + 20, y - 20),
                new Vector2(80, 14), TextAnchor.MiddleLeft, FontStyle.Italic);
            AddText(card.transform, $"R{i}", LocalizationManager.Get(_items[i].RightKey),
                11, new Color(0.55f, 0.55f, 0.55f),
                new Vector2(sliderX + sliderW / 2f - 20, y - 20),
                new Vector2(80, 14), TextAnchor.MiddleRight, FontStyle.Italic);

            Text valTxt = AddText(card.transform, $"V{i}", "50",
                15, new Color(0.4f, 1f, 0.6f), new Vector2(valueX, y),
                new Vector2(50, 22), TextAnchor.MiddleCenter, FontStyle.Bold);
            slider.onValueChanged.AddListener(v => valTxt.text = ((int)v).ToString());
        }

        // Buttons (always inside card bottom, well above the edge)
        float btnY = -CARD_H / 2f + 45f;
        Button submitBtn = AddButton(
            card.transform,
            "SubmitBtn",
            LocalizationManager.Get("tlx.submit"),
            new Vector2(-90, btnY),
            new Vector2(160, 42),
            new Color(0.20f, 0.50f, 0.30f, 1f)
        );
        submitBtn.onClick.AddListener(Submit);

        Button skipBtn = AddButton(
            card.transform,
            "SkipBtn",
            LocalizationManager.Get("tlx.skip"),
            new Vector2(90, btnY),
            new Vector2(160, 42),
            new Color(0.32f, 0.32f, 0.32f, 1f)
        );
        skipBtn.onClick.AddListener(Skip);
    }

    // --- UI builder helpers ------------------------------------------------

    private static Text AddText(Transform parent, string objName, string content,
        int fontSize, Color color, Vector2 pos, Vector2 size,
        TextAnchor align, FontStyle style)
    {
        GameObject obj = new GameObject(objName);
        obj.transform.SetParent(parent, false);
        Text t = obj.AddComponent<Text>();
        t.text = content;
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.fontSize = fontSize;
        t.alignment = align;
        t.color = color;
        t.fontStyle = style;
        RectTransform rt = obj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return t;
    }

    private static Slider AddSlider(Transform parent, string objName, Vector2 pos, Vector2 size)
    {
        GameObject obj = new GameObject(objName);
        obj.transform.SetParent(parent, false);
        RectTransform rt = obj.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;

        Slider slider = obj.AddComponent<Slider>();
        slider.minValue = 0; slider.maxValue = 100; slider.wholeNumbers = true; slider.value = 50;

        GameObject bg = new GameObject("Background");
        bg.transform.SetParent(obj.transform, false);
        Image bgImg = bg.AddComponent<Image>();
        bgImg.color = new Color(0.25f, 0.25f, 0.27f, 1f);
        RectTransform bgRt = bg.GetComponent<RectTransform>();
        bgRt.anchorMin = new Vector2(0, 0.4f);
        bgRt.anchorMax = new Vector2(1, 0.6f);
        bgRt.offsetMin = bgRt.offsetMax = Vector2.zero;

        GameObject fillArea = new GameObject("FillArea");
        fillArea.transform.SetParent(obj.transform, false);
        RectTransform faRt = fillArea.AddComponent<RectTransform>();
        faRt.anchorMin = new Vector2(0, 0.4f);
        faRt.anchorMax = new Vector2(1, 0.6f);
        faRt.offsetMin = new Vector2(5, 0); faRt.offsetMax = new Vector2(-12, 0);

        GameObject fill = new GameObject("Fill");
        fill.transform.SetParent(fillArea.transform, false);
        Image fillImg = fill.AddComponent<Image>();
        fillImg.color = new Color(0.3f, 0.7f, 0.9f, 1f);
        RectTransform fillRt = fill.GetComponent<RectTransform>();
        fillRt.anchorMin = Vector2.zero; fillRt.anchorMax = Vector2.one;
        fillRt.offsetMin = fillRt.offsetMax = Vector2.zero;
        slider.fillRect = fillRt;

        GameObject handleArea = new GameObject("HandleSlideArea");
        handleArea.transform.SetParent(obj.transform, false);
        RectTransform haRt = handleArea.AddComponent<RectTransform>();
        haRt.anchorMin = new Vector2(0, 0); haRt.anchorMax = new Vector2(1, 1);
        haRt.offsetMin = new Vector2(8, 0); haRt.offsetMax = new Vector2(-8, 0);

        GameObject handle = new GameObject("Handle");
        handle.transform.SetParent(handleArea.transform, false);
        Image handleImg = handle.AddComponent<Image>();
        handleImg.color = Color.white;
        RectTransform handleRt = handle.GetComponent<RectTransform>();
        handleRt.sizeDelta = new Vector2(14, 18);
        slider.handleRect = handleRt;
        slider.targetGraphic = handleImg;
        slider.direction = Slider.Direction.LeftToRight;

        return slider;
    }

    private static Button AddButton(Transform parent, string objName, string label,
        Vector2 pos, Vector2 size, Color bgColor)
    {
        GameObject obj = new GameObject(objName);
        obj.transform.SetParent(parent, false);
        RectTransform rt = obj.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;

        Image img = obj.AddComponent<Image>();
        img.color = bgColor;
        Button btn = obj.AddComponent<Button>();

        GameObject txt = new GameObject("Text");
        txt.transform.SetParent(obj.transform, false);
        Text t = txt.AddComponent<Text>();
        t.text = label;
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.fontSize = 16;
        t.alignment = TextAnchor.MiddleCenter;
        t.color = Color.white;
        RectTransform tRt = txt.GetComponent<RectTransform>();
        tRt.anchorMin = Vector2.zero; tRt.anchorMax = Vector2.one;
        tRt.offsetMin = tRt.offsetMax = Vector2.zero;

        return btn;
    }
}
