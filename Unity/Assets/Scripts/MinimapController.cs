using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Minimap GTA SA tarzi : sabit kuzey-yukari, sol ust kose, ~%15 ekran genisligi.
/// Player merkezde sabit (yesil kare), dusmanlar etrafindaki dairede (kirmizi yuvarlak).
/// Goruntu, RenderTexture/Camera kullanmadan tamamen UI uzerinden ciziliyor —
/// her karede dusman pozisyonlari world'den minimap UV'sine cevriliyor.
/// M tusu paneli ac/kapat eder.
/// </summary>
public class MinimapController : MonoBehaviour
{
    // Minimap'in world'de yarici (metre). Bu mesafenin disindaki dusmanlar
    // minimap kenarina sabitlenir (clamp) — yine de yondelik bir ipucu verir.
    [SerializeField] private float worldRadius = 35f;

    private GameObject _root;       // Aç/kapat toggle'i icin kapsayici
    private RectTransform _mapRect; // Daire bolgesi (dusman noktalari bunun cocugu)
    private RectTransform _playerIcon;
    private Transform _playerTf;
    private readonly List<RectTransform> _enemyPool = new List<RectTransform>();

    private static Sprite _squareSprite;
    private static Sprite _circleSprite;

    public void Initialize(Transform canvasParent, Color accent)
    {
        // %15 boyut : referans cozunurluk 1920x1080 -> ~288 px kare
        float size = 1080f * 0.15f;  // 162 px (CanvasScaler ScaleWithScreenSize)

        _root = new GameObject("Minimap", typeof(RectTransform));
        _root.transform.SetParent(canvasParent, false);
        RectTransform rootRt = _root.GetComponent<RectTransform>();
        rootRt.anchorMin = rootRt.anchorMax = rootRt.pivot = new Vector2(0, 1);
        rootRt.anchoredPosition = new Vector2(15, -15);
        rootRt.sizeDelta = new Vector2(size, size);

        // Arka plan (yari saydam koyu)
        Image bg = _root.AddComponent<Image>();
        bg.color = new Color(0.02f, 0.02f, 0.06f, 0.75f);

        Outline border = _root.AddComponent<Outline>();
        border.effectColor = new Color(accent.r, accent.g, accent.b, 0.55f);
        border.effectDistance = new Vector2(2, 2);

        // Markerlar ic bolgeye yerlestirilir (kucuk padding)
        GameObject mapObj = new GameObject("MapArea", typeof(RectTransform));
        mapObj.transform.SetParent(_root.transform, false);
        _mapRect = mapObj.GetComponent<RectTransform>();
        _mapRect.anchorMin = Vector2.zero;
        _mapRect.anchorMax = Vector2.one;
        _mapRect.offsetMin = new Vector2(4, 4);
        _mapRect.offsetMax = new Vector2(-4, -4);

        // Player icon (yesil kare, ortali)
        _playerIcon = CreateMarker(_mapRect, GetSquareSprite(),
            new Color(0.2f, 0.95f, 0.4f, 1f), new Vector2(10, 10));
        _playerIcon.anchoredPosition = Vector2.zero;

        // Player Transform'unu yakala (PlayerController bazlidir)
        var pc = FindFirstObjectByType<PlayerController>();
        if (pc != null) _playerTf = pc.transform;
    }

    private void Update()
    {
        // M tusu : aç/kapat
        if (_root != null && Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame)
            _root.SetActive(!_root.activeSelf);

        if (_root == null || !_root.activeSelf) return;

        // Player referansi kaybolduysa (sahne degisikligi sonrasi vs.) yeniden bul
        if (_playerTf == null)
        {
            var pc = FindFirstObjectByType<PlayerController>();
            if (pc == null) return;
            _playerTf = pc.transform;
        }

        // Tum dusmanlari topla. EnemyController.OnEnemyDied event'i listeyi
        // korumayi karmasiklastirir — minimap saniyede 30 kez calisir, find
        // maliyeti kabul edilebilir (genelde N<20).
        var enemies = Object.FindObjectsByType<EnemyController>(FindObjectsSortMode.None);

        // Markerlari ihtiyaca gore buyut
        while (_enemyPool.Count < enemies.Length)
        {
            RectTransform rt = CreateMarker(_mapRect, GetCircleSprite(),
                new Color(1f, 0.25f, 0.2f, 0.95f), new Vector2(8, 8));
            _enemyPool.Add(rt);
        }

        // Pixel/metre orani : map yariyari = worldRadius metre
        float halfPx = _mapRect.rect.width * 0.5f;
        float pxPerMeter = halfPx / worldRadius;

        Vector3 pPos = _playerTf.position;

        for (int i = 0; i < _enemyPool.Count; i++)
        {
            if (i >= enemies.Length || enemies[i] == null)
            {
                _enemyPool[i].gameObject.SetActive(false);
                continue;
            }

            // World delta -> minimap koordinati. Sabit kuzey-yukari : Z ekseni
            // map'in Y'sine, X ekseni map'in X'ine.
            Vector3 d = enemies[i].transform.position - pPos;
            Vector2 mp = new Vector2(d.x, d.z) * pxPerMeter;

            // Daire seklinde clamp (kose noktalari yanil tasitmasin)
            float r = mp.magnitude;
            if (r > halfPx) mp *= (halfPx / r);

            _enemyPool[i].anchoredPosition = mp;
            _enemyPool[i].gameObject.SetActive(true);
        }

        // Fazla pool elemanlarini gizle (dusman olduyse)
        for (int i = enemies.Length; i < _enemyPool.Count; i++)
            _enemyPool[i].gameObject.SetActive(false);
    }

    private RectTransform CreateMarker(RectTransform parent, Sprite sprite, Color color, Vector2 size)
    {
        GameObject obj = new GameObject("Marker", typeof(RectTransform));
        obj.transform.SetParent(parent, false);
        Image img = obj.AddComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = false;
        RectTransform rt = obj.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = size;
        return rt;
    }

    private static Sprite GetSquareSprite()
    {
        if (_squareSprite != null) return _squareSprite;
        Texture2D tex = new Texture2D(8, 8, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[64];
        for (int i = 0; i < 64; i++) pixels[i] = Color.white;
        tex.SetPixels(pixels);
        tex.Apply();
        _squareSprite = Sprite.Create(tex, new Rect(0, 0, 8, 8), new Vector2(0.5f, 0.5f));
        return _squareSprite;
    }

    private static Sprite GetCircleSprite()
    {
        if (_circleSprite != null) return _circleSprite;
        const int size = 32;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[size * size];
        Vector2 c = new Vector2(size * 0.5f, size * 0.5f);
        float r = size * 0.45f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), c);
                pixels[y * size + x] = (d <= r)
                    ? Color.white
                    : new Color(1f, 1f, 1f, 0f);
            }
        }
        tex.SetPixels(pixels);
        tex.Apply();
        _circleSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        return _circleSprite;
    }
}
