using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Minimap sabit (harita sabit, player ve dusmanlar uzerinde hareket eder).
/// Sag alt kose, ~%15 ekran. Player = yesil kare, dusmanlar = kirmizi yuvarlak.
/// Harita sinirlari EnemySpawnManager.spawnPoints'in bounding box'undan + padding
/// olarak otomatik hesaplanir (sahne dizilimi degisirse otomatik adapte olur).
/// M tusu ile aç/kapat.
/// </summary>
public class MinimapController : MonoBehaviour
{
    // Spawn point bounding box'ina eklenen metre cinsinden kenar pay
    [SerializeField] private float arenaPadding = 8f;
    // Spawn point bulunamazsa kullanilan yedek tam genislik (metre)
    [SerializeField] private float fallbackArenaSize = 80f;

    private GameObject _root;
    private RectTransform _mapRect;
    private RectTransform _playerIcon;
    private Transform _playerTf;
    private readonly List<RectTransform> _enemyPool = new List<RectTransform>();

    // Arena dunyada (XZ duzleminde) kapsadigi dortgen — sabit
    private Vector2 _arenaCenter;
    private Vector2 _arenaSize; // genislik (X), derinlik (Z)

    private static Sprite _squareSprite;
    private static Sprite _circleSprite;

    public void Initialize(Transform canvasParent, Color accent)
    {
        // %15 boyut (1080 referans = ~162 px)
        float size = 1080f * 0.15f;

        _root = new GameObject("Minimap", typeof(RectTransform));
        _root.transform.SetParent(canvasParent, false);
        RectTransform rootRt = _root.GetComponent<RectTransform>();
        // Sag alt kose, kose iceriye 15 px margin
        rootRt.anchorMin = rootRt.anchorMax = rootRt.pivot = new Vector2(1, 0);
        rootRt.anchoredPosition = new Vector2(-15, 15);
        rootRt.sizeDelta = new Vector2(size, size);

        Image bg = _root.AddComponent<Image>();
        bg.color = new Color(0.02f, 0.02f, 0.06f, 0.75f);

        Outline border = _root.AddComponent<Outline>();
        border.effectColor = new Color(accent.r, accent.g, accent.b, 0.55f);
        border.effectDistance = new Vector2(2, 2);

        GameObject mapObj = new GameObject("MapArea", typeof(RectTransform));
        mapObj.transform.SetParent(_root.transform, false);
        _mapRect = mapObj.GetComponent<RectTransform>();
        _mapRect.anchorMin = Vector2.zero;
        _mapRect.anchorMax = Vector2.one;
        _mapRect.offsetMin = new Vector2(4, 4);
        _mapRect.offsetMax = new Vector2(-4, -4);

        // Player icon (yesil kare) — pozisyonu Update'te hesaplanir
        _playerIcon = CreateMarker(_mapRect, GetSquareSprite(),
            new Color(0.2f, 0.95f, 0.4f, 1f), new Vector2(11, 11));

        var pc = FindFirstObjectByType<PlayerController>();
        if (pc != null) _playerTf = pc.transform;

        ComputeArenaBounds();
    }

    /// <summary>
    /// Sahnedeki tum spawn point'lerin bounding box'unu hesapla.
    /// Bulunamazsa player merkezli yedek dortgen kullan.
    /// </summary>
    private void ComputeArenaBounds()
    {
        var spawner = FindFirstObjectByType<EnemySpawnManager>();
        if (spawner != null && spawner.spawnPoints != null && spawner.spawnPoints.Count > 0)
        {
            float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
            float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;
            foreach (var sp in spawner.spawnPoints)
            {
                if (sp == null) continue;
                Vector3 p = sp.position;
                if (p.x < minX) minX = p.x;
                if (p.x > maxX) maxX = p.x;
                if (p.z < minZ) minZ = p.z;
                if (p.z > maxZ) maxZ = p.z;
            }
            // Padding'i tum kenarlara ekle
            minX -= arenaPadding; maxX += arenaPadding;
            minZ -= arenaPadding; maxZ += arenaPadding;
            _arenaCenter = new Vector2((minX + maxX) * 0.5f, (minZ + maxZ) * 0.5f);
            _arenaSize = new Vector2(maxX - minX, maxZ - minZ);
        }
        else
        {
            // Fallback: player merkezli kare
            Vector3 c = _playerTf != null ? _playerTf.position : Vector3.zero;
            _arenaCenter = new Vector2(c.x, c.z);
            _arenaSize = new Vector2(fallbackArenaSize, fallbackArenaSize);
        }
    }

    private void Update()
    {
        if (_root != null && Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame)
            _root.SetActive(!_root.activeSelf);

        if (_root == null || !_root.activeSelf) return;

        if (_playerTf == null)
        {
            var pc = FindFirstObjectByType<PlayerController>();
            if (pc == null) return;
            _playerTf = pc.transform;
            // Player ilk kez bulunduysa, arena bounds yedek modundaysa yeniden hesapla
            if (_arenaSize == Vector2.zero) ComputeArenaBounds();
        }

        // World (XZ) -> map UV (-0.5..+0.5) -> map pixel
        Rect r = _mapRect.rect;
        _playerIcon.anchoredPosition = WorldToMap(_playerTf.position, r);

        var enemies = Object.FindObjectsByType<EnemyController>(FindObjectsSortMode.None);
        while (_enemyPool.Count < enemies.Length)
        {
            RectTransform rt = CreateMarker(_mapRect, GetCircleSprite(),
                new Color(1f, 0.25f, 0.2f, 0.95f), new Vector2(9, 9));
            _enemyPool.Add(rt);
        }

        for (int i = 0; i < _enemyPool.Count; i++)
        {
            if (i >= enemies.Length || enemies[i] == null)
            {
                _enemyPool[i].gameObject.SetActive(false);
                continue;
            }
            _enemyPool[i].anchoredPosition = WorldToMap(enemies[i].transform.position, r);
            _enemyPool[i].gameObject.SetActive(true);
        }
    }

    /// <summary>
    /// Dunya pozisyonunu (XZ) minimap'in anchoredPosition'una cevirir.
    /// Arena disindaki noktalar haritanin kenarina clamp edilir.
    /// </summary>
    private Vector2 WorldToMap(Vector3 worldPos, Rect mapRect)
    {
        if (_arenaSize.x <= 0f || _arenaSize.y <= 0f)
            return Vector2.zero;

        float u = (worldPos.x - _arenaCenter.x) / _arenaSize.x; // -0.5..+0.5
        float v = (worldPos.z - _arenaCenter.y) / _arenaSize.y;
        u = Mathf.Clamp(u, -0.5f, 0.5f);
        v = Mathf.Clamp(v, -0.5f, 0.5f);
        return new Vector2(u * mapRect.width, v * mapRect.height);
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
