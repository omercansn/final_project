using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Mini-carte style GTA SA : orientation fixe (Nord vers le haut), coin
/// inférieur droit, ~15 % de l'écran. Joueur = carré vert, ennemis = ronds
/// rouges. Le rendu est entièrement à base d'UI (pas de Camera + RenderTexture)
/// — chaque frame, les positions monde sont converties en UV de la mini-carte.
/// Les bornes de l'arène sont calculées automatiquement à partir de la
/// bounding box des spawn points + padding, donc s'adaptent au layout de scène.
/// La touche M bascule l'affichage.
/// </summary>
public class MinimapController : MonoBehaviour
{
    // Padding ajouté autour de la bounding box des spawn points (mètres).
    [SerializeField] private float arenaPadding = 8f;
    // Largeur de repli si aucun spawn point n'est disponible (mètres).
    [SerializeField] private float fallbackArenaSize = 80f;

    private GameObject _root;
    private RectTransform _mapRect;
    private RectTransform _playerIcon;
    private RectTransform _dirPivot;   // pivot tournant portant la flèche de direction
    private Transform _playerTf;
    private Transform _cameraTf;
    private readonly List<RectTransform> _enemyPool = new List<RectTransform>();
    private readonly List<RectTransform> _lifePool = new List<RectTransform>();

    // Rectangle XZ que l'arène occupe dans le monde — fixe pendant la session.
    private Vector2 _arenaCenter;
    private Vector2 _arenaSize; // largeur (X), profondeur (Z)

    private static Sprite _squareSprite;
    private static Sprite _circleSprite;
    private static Sprite _arrowSprite;

    public void Initialize(Transform canvasParent, Color accent)
    {
        // Taille 15 % (référence 1080 = ~162 px).
        float size = 1080f * 0.15f;

        _root = new GameObject("Minimap", typeof(RectTransform));
        _root.transform.SetParent(canvasParent, false);
        RectTransform rootRt = _root.GetComponent<RectTransform>();
        // Coin inférieur droit, marge de 15 px par rapport au bord.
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

        // Icône du joueur (carré vert) — position calculée à chaque Update.
        Color playerColor = new Color(0.2f, 0.95f, 0.4f, 1f);
        _playerIcon = CreateMarker(_mapRect, GetSquareSprite(),
            playerColor, new Vector2(11, 11));

        // Indicateur de direction : un pivot centré sur le carré du joueur, que
        // l'on fait tourner à chaque Update. La flèche (triangle) en est l'enfant,
        // décalée vers le haut pour se placer juste à l'extérieur du carré et
        // pointer dans la direction du regard de la caméra. Le carré, lui, ne
        // tourne pas — il reste lisible quel que soit le cap.
        _dirPivot = new GameObject("DirPivot", typeof(RectTransform)).GetComponent<RectTransform>();
        _dirPivot.SetParent(_playerIcon, false);
        _dirPivot.anchorMin = _dirPivot.anchorMax = _dirPivot.pivot = new Vector2(0.5f, 0.5f);
        _dirPivot.sizeDelta = Vector2.zero;
        RectTransform arrow = CreateMarker(_dirPivot, GetArrowSprite(),
            playerColor, new Vector2(9, 9));
        arrow.anchoredPosition = new Vector2(0f, 15f); // au-dessus du carré, vers l'extérieur

        var pc = FindFirstObjectByType<PlayerController>();
        if (pc != null) _playerTf = pc.transform;

        ComputeArenaBounds();
    }

    /// <summary>
    /// Calculer la bounding box de tous les spawn points de la scène.
    /// Si aucun n'est trouvé, retombe sur un carré centré sur le joueur.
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
            // Padding ajouté sur les quatre côtés.
            minX -= arenaPadding; maxX += arenaPadding;
            minZ -= arenaPadding; maxZ += arenaPadding;
            _arenaCenter = new Vector2((minX + maxX) * 0.5f, (minZ + maxZ) * 0.5f);
            _arenaSize = new Vector2(maxX - minX, maxZ - minZ);
        }
        else
        {
            // Repli : carré centré sur le joueur.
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
            // Si le joueur vient d'être trouvé et que l'arène est encore en repli, recalculer.
            if (_arenaSize == Vector2.zero) ComputeArenaBounds();
        }

        // Monde (XZ) → UV de la carte (-0.5..+0.5) → pixel de la carte.
        Rect r = _mapRect.rect;
        _playerIcon.anchoredPosition = WorldToMap(_playerTf.position, r);

        // Orienter la flèche selon la direction du regard de la CAMÉRA joueur.
        // En FPS, le corps du joueur ne tourne pas (seule la caméra Cinemachine
        // pivote à la souris) — on lit donc le forward de la caméra. En top-down
        // la caméra regarde droit vers le bas (forward XZ ≈ 0) : on retombe alors
        // sur le forward du corps, qui s'oriente vers le curseur.
        // La carte garde le Nord (+Z monde) en haut : map droite = +X, haut = +Z.
        // La flèche pointe vers le haut au repos, on calcule donc l'angle Z UI.
        if (_cameraTf == null && Camera.main != null) _cameraTf = Camera.main.transform;

        Vector3 fwd = _cameraTf != null ? _cameraTf.forward : _playerTf.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.0004f) // caméra quasi verticale (top-down)
            fwd = _playerTf.forward;
        if (fwd.sqrMagnitude > 0.0001f)
            _dirPivot.localEulerAngles = new Vector3(0f, 0f,
                Mathf.Atan2(-fwd.x, fwd.z) * Mathf.Rad2Deg);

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

        // Objets de soin (vies) = ronds bleus.
        var lives = Object.FindObjectsByType<LifePickup>(FindObjectsSortMode.None);
        while (_lifePool.Count < lives.Length)
        {
            RectTransform rt = CreateMarker(_mapRect, GetCircleSprite(),
                new Color(0.3f, 0.6f, 1f, 0.95f), new Vector2(9, 9));
            _lifePool.Add(rt);
        }

        for (int i = 0; i < _lifePool.Count; i++)
        {
            if (i >= lives.Length || lives[i] == null)
            {
                _lifePool[i].gameObject.SetActive(false);
                continue;
            }
            _lifePool[i].anchoredPosition = WorldToMap(lives[i].transform.position, r);
            _lifePool[i].gameObject.SetActive(true);
        }
    }

    /// <summary>
    /// Convertit une position monde (XZ) en anchoredPosition sur la mini-carte.
    /// Les positions hors arène sont clampées sur le bord du rectangle.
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

    /// <summary>
    /// Génère un sprite de flèche (triangle) pointant vers le haut, utilisé
    /// pour matérialiser la direction du regard du joueur sur la mini-carte.
    /// </summary>
    private static Sprite GetArrowSprite()
    {
        if (_arrowSprite != null) return _arrowSprite;
        const int size = 32;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[size * size];
        Color clear = new Color(1f, 1f, 1f, 0f);
        for (int y = 0; y < size; y++)
        {
            // Largeur du triangle décroissante de la base (y=0) vers la pointe (y=size).
            float t = (float)y / (size - 1);          // 0 en bas, 1 en haut
            float halfWidth = (1f - t) * (size * 0.5f);
            float cx = size * 0.5f;
            for (int x = 0; x < size; x++)
            {
                bool inside = Mathf.Abs((x + 0.5f) - cx) <= halfWidth;
                pixels[y * size + x] = inside ? Color.white : clear;
            }
        }
        tex.SetPixels(pixels);
        tex.Apply();
        _arrowSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        return _arrowSprite;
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
