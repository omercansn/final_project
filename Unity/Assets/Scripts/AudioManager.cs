using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Singleton de gestion audio (SFX + musique adaptative).
///
/// • SFX : pool de quelques AudioSource pour des PlayOneShot sans coupures.
/// • Musique adaptative : trois couches (calm / tense / panic) qui jouent
///   simultanément, et dont les volumes sont mixés en fonction du score
///   de stress σ exposé par <see cref="PddaApiClient.LastMeta"/>.
///
/// Bandes σ (cohérentes avec <see cref="SigmaDebugOverlay"/>) :
///   σ &lt; 0.35  → CALM domine
///   0.35–0.65   → TENSE domine
///   σ &gt; 0.65  → PANIC domine
///
/// Les clips sont chargés depuis Resources/Audio/. Tout fichier manquant
/// est ignoré silencieusement — le système ne casse jamais le jeu.
/// Les volumes Master / Music / SFX sont persistés via PlayerPrefs.
/// </summary>
public class AudioManager : MonoBehaviour
{
    public static AudioManager Instance { get; private set; }

    // ─── Resources paths ───
    private const string MusicCalmPath  = "Audio/Music/calm";
    private const string MusicTensePath = "Audio/Music/tense";
    private const string MusicPanicPath = "Audio/Music/panic";
    private const string MusicMenuPath  = "Audio/Music/menu";
    private const string MusicDeathPath = "Audio/Music/death";

    // ─── PlayerPrefs keys ───
    private const string PrefMaster = "AudioMasterVolume";
    private const string PrefMusic  = "AudioMusicVolume";
    private const string PrefSfx    = "AudioSfxVolume";

    // ─── Sigma → blend ───
    private const float SigmaCalmEnd   = 0.35f;  // σ < 0.35  → pure calm
    private const float SigmaTenseStart = 0.40f; // σ > 0.40  → pure tense
    private const float SigmaPanicStart = 0.60f; // σ > 0.60  → tense→panic
    private const float SigmaPanicFull  = 0.65f; // σ > 0.65  → pure panic
    private const float BlendSpeed = 0.8f;

    // ─── État volumes (0..1) ───
    private float _masterVolume = 1f;
    private float _musicVolume = 0.6f;
    private float _sfxVolume   = 0.9f;

    // ─── Music layers ───
    private AudioSource _calmSrc;
    private AudioSource _tenseSrc;
    private AudioSource _panicSrc;
    private AudioSource _menuSrc;
    private AudioSource _deathSrc;
    private float _calmTarget = 1f;
    private float _tenseTarget = 0f;
    private float _panicTarget = 0f;

    // ─── SFX pool ───
    private const int SfxPoolSize = 6;
    private AudioSource[] _sfxPool;
    private int _sfxIdx;

    // ─── SFX cache (loaded lazily) ───
    private readonly Dictionary<string, AudioClip> _sfxCache = new Dictionary<string, AudioClip>();
    private static readonly HashSet<string> _sfxMissing = new HashSet<string>();

    // ─── Public accessors ───
    public float MasterVolume => _masterVolume;
    public float MusicVolume => _musicVolume;
    public float SfxVolume => _sfxVolume;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void AutoInit()
    {
        if (Instance != null) return;
        GameObject go = new GameObject("AudioManager");
        go.AddComponent<AudioManager>();
        DontDestroyOnLoad(go);
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);

        LoadPrefs();
        BuildMusicLayers();
        BuildSfxPool();
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Instance = null;
        }
    }

    // ─────────────────────────────────────────────
    //  CONSTRUCTION
    // ─────────────────────────────────────────────

    private void BuildMusicLayers()
    {
        _calmSrc  = CreateMusicSource("BGM_Calm",  MusicCalmPath);
        _tenseSrc = CreateMusicSource("BGM_Tense", MusicTensePath);
        _panicSrc = CreateMusicSource("BGM_Panic", MusicPanicPath);
        _menuSrc  = CreateMusicSource("BGM_Menu",  MusicMenuPath);
        _deathSrc = CreateMusicSource("BGM_Death", MusicDeathPath);
        _deathSrc.loop = false;

        _calmSrc.volume  = 0f;
        _tenseSrc.volume = 0f;
        _panicSrc.volume = 0f;
        _menuSrc.volume  = 0f;
        _deathSrc.volume = 0f;
    }

    private AudioSource CreateMusicSource(string name, string clipPath)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(transform, false);
        AudioSource src = go.AddComponent<AudioSource>();
        src.loop = true;
        src.playOnAwake = false;
        src.spatialBlend = 0f;
        src.bypassEffects = true;
        src.bypassListenerEffects = true;

        AudioClip clip = Resources.Load<AudioClip>(clipPath);
        if (clip != null)
        {
            src.clip = clip;
        }
        else
        {
            Debug.Log(
                $"[AudioManager] Couche musicale manquante : "
                + $"Resources/{clipPath} (.wav/.ogg). "
                + "Le mixage adaptatif ignorera cette couche."
            );
        }

        return src;
    }

    private void BuildSfxPool()
    {
        _sfxPool = new AudioSource[SfxPoolSize];
        for (int i = 0; i < SfxPoolSize; i++)
        {
            GameObject go = new GameObject("SFX_" + i);
            go.transform.SetParent(transform, false);
            AudioSource src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = false;
            src.spatialBlend = 0f;
            _sfxPool[i] = src;
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // Démarrer la musique sur les scènes de gameplay ; sur le menu on
        // laisse le silence (ou on peut jouer une boucle d'ambiance dédiée
        // si un clip Resources/Audio/Music/menu existe — non requis ici).
        bool isMenu = scene.name == "MainMenu";
        if (isMenu)
            StartMenuMusic();
        else
            StartAdaptiveMusic();
    }

    // ─────────────────────────────────────────────
    //  MUSIQUE ADAPTATIVE
    // ─────────────────────────────────────────────

    public void StartMenuMusic()
    {
        if (_calmSrc  != null) { _calmSrc.Stop();  _calmSrc.volume  = 0f; }
        if (_tenseSrc != null) { _tenseSrc.Stop(); _tenseSrc.volume = 0f; }
        if (_panicSrc != null) { _panicSrc.Stop(); _panicSrc.volume = 0f; }
        PlayIfClip(_menuSrc);
        if (_menuSrc != null) _menuSrc.volume = _masterVolume * _musicVolume;
    }

    public void StartAdaptiveMusic()
    {
        if (_menuSrc != null) { _menuSrc.Stop(); _menuSrc.volume = 0f; }
        if (_calmSrc  != null) _calmSrc.volume  = 0f;
        if (_tenseSrc != null) _tenseSrc.volume = 0f;
        if (_panicSrc != null) _panicSrc.volume = 0f;
        PlayIfClip(_calmSrc);
        PlayIfClip(_tenseSrc);
        PlayIfClip(_panicSrc);
        _calmTarget  = 0f;
        _tenseTarget = 0f;
        _panicTarget = 0f;
    }

    public void PlayDeathMusic()
    {
        StopMusic();
        if (_deathSrc != null && _deathSrc.clip != null)
        {
            _deathSrc.volume = _masterVolume * _musicVolume;
            _deathSrc.Play();
        }
    }

    public void StopMusic()
    {
        if (_calmSrc  != null) _calmSrc.Stop();
        if (_tenseSrc != null) _tenseSrc.Stop();
        if (_panicSrc != null) _panicSrc.Stop();
        if (_menuSrc  != null) _menuSrc.Stop();
        if (_deathSrc != null) _deathSrc.Stop();
    }

    private static void PlayIfClip(AudioSource s)
    {
        if (s != null && s.clip != null && !s.isPlaying) s.Play();
    }

    private void Update()
    {
        UpdateMusicTargets();
        ApplyMusicVolumes();
    }

    private void UpdateMusicTargets()
    {
        // Lire σ sans bloquer si l'API n'a pas encore répondu.
        var meta = PddaApiClient.LastMeta;
        if (meta == null) return;

        // En mode fallback, sigma est porté artificiellement à 1 — rester en calme.
        if (!string.IsNullOrEmpty(meta.controller) &&
            meta.controller.Contains("fallback"))
        {
            _calmTarget = 0f; _tenseTarget = 0f; _panicTarget = 0f;
            return;
        }

        float s = Mathf.Clamp01(meta.sigma);

        if (s <= SigmaCalmEnd)
        {
            // Pure calm
            _calmTarget = 1f; _tenseTarget = 0f; _panicTarget = 0f;
        }
        else if (s <= SigmaTenseStart)
        {
            // 0.35–0.40 : calm → tense
            float t = Mathf.InverseLerp(SigmaCalmEnd, SigmaTenseStart, s);
            _calmTarget = 1f - t; _tenseTarget = t; _panicTarget = 0f;
        }
        else if (s <= SigmaPanicStart)
        {
            // 0.40–0.60 : pure tense
            _calmTarget = 0f; _tenseTarget = 1f; _panicTarget = 0f;
        }
        else if (s <= SigmaPanicFull)
        {
            // 0.60–0.65 : tense → panic
            float t = Mathf.InverseLerp(SigmaPanicStart, SigmaPanicFull, s);
            _calmTarget = 0f; _tenseTarget = 1f - t; _panicTarget = t;
        }
        else
        {
            // Pure panic
            _calmTarget = 0f; _tenseTarget = 0f; _panicTarget = 1f;
        }
    }

    private void ApplyMusicVolumes()
    {
        float bus = _masterVolume * _musicVolume;
        float dt = Time.unscaledDeltaTime * BlendSpeed;
        BlendSource(_calmSrc,  _calmTarget  * bus, dt);
        BlendSource(_tenseSrc, _tenseTarget * bus, dt);
        BlendSource(_panicSrc, _panicTarget * bus, dt);
        // Menu track: keep in sync with volume sliders while it plays.
        if (_menuSrc != null && _menuSrc.isPlaying)
            _menuSrc.volume = bus;
    }

    private static void BlendSource(AudioSource src, float target, float dt)
    {
        if (src == null) return;
        src.volume = Mathf.MoveTowards(src.volume, target, dt);
    }

    // ─────────────────────────────────────────────
    //  SFX
    // ─────────────────────────────────────────────

    /// <summary>
    /// Joue un effet sonore par nom de clip (sans extension, sous
    /// Resources/Audio/SFX/).
    /// </summary>
    public void PlaySfx(string clipName, float volumeScale = 1f)
    {
        AudioClip clip = LoadSfx(clipName);
        if (clip == null) return;

        AudioSource src = _sfxPool[_sfxIdx];
        _sfxIdx = (_sfxIdx + 1) % SfxPoolSize;
        float volume = _masterVolume * _sfxVolume * Mathf.Clamp01(volumeScale);
        src.PlayOneShot(clip, volume);
    }

    private AudioClip LoadSfx(string name)
    {
        if (_sfxCache.TryGetValue(name, out AudioClip cached)) return cached;
        if (_sfxMissing.Contains(name)) return null;

        AudioClip clip = Resources.Load<AudioClip>("Audio/SFX/" + name);
        if (clip == null)
        {
            _sfxMissing.Add(name);
            // Ne logge qu'une fois par clip pour ne pas spammer la console.
            Debug.Log(
                $"[AudioManager] SFX manquant : Resources/Audio/SFX/"
                + $"{name} (.wav/.ogg) - ignore."
            );
            return null;
        }
        _sfxCache[name] = clip;
        return clip;
    }

    // Façade statique pour les call-sites.
    public static void Play(string clipName, float volumeScale = 1f)
    {
        if (Instance != null) Instance.PlaySfx(clipName, volumeScale);
    }

    // ─────────────────────────────────────────────
    //  VOLUMES & PERSISTENCE
    // ─────────────────────────────────────────────

    public void SetMasterVolume(float v) { _masterVolume = Mathf.Clamp01(v); SavePrefs(); }
    public void SetMusicVolume(float v)  { _musicVolume  = Mathf.Clamp01(v); SavePrefs(); }
    public void SetSfxVolume(float v)    { _sfxVolume    = Mathf.Clamp01(v); SavePrefs(); }

    private void LoadPrefs()
    {
        _masterVolume = PlayerPrefs.GetFloat(PrefMaster, 1f);
        _musicVolume  = PlayerPrefs.GetFloat(PrefMusic,  0.6f);
        _sfxVolume    = PlayerPrefs.GetFloat(PrefSfx,    0.9f);
    }

    private void SavePrefs()
    {
        PlayerPrefs.SetFloat(PrefMaster, _masterVolume);
        PlayerPrefs.SetFloat(PrefMusic,  _musicVolume);
        PlayerPrefs.SetFloat(PrefSfx,    _sfxVolume);
        PlayerPrefs.Save();
    }
}
