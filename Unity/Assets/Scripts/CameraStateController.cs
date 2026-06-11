using System.Collections;
using UnityEngine;
using Unity.Cinemachine;
using Unity.Cinemachine.TargetTracking;

/// <summary>
/// Contrôleur d'état de caméra pour le système Cinemachine.
/// Gère la transition entre les caméras virtuelles (gameplay FPS, vue de dessus,
/// intro de vague, mort) en activant/désactivant les composants correspondants.
/// La touche V bascule entre le mode FPS et le mode vue de dessus (top-down).
///
/// En mode top-down, CinemachineFollow passe en LockToTargetWithWorldUp avec
/// un offset (0, 15, -5) : la caméra reste derrière et au-dessus du joueur,
/// et tourne avec lui quand il pivote vers le curseur souris.
/// </summary>
public class CameraStateController : MonoBehaviour
{
    [Header("Composants caméra Cinemachine")]
    [SerializeField] private Behaviour gameplayCamera;
    [SerializeField] private Behaviour topDownCamera;
    [SerializeField] private Behaviour waveIntroCamera;
    [SerializeField] private Behaviour deathCamera;

    [Header("Flux")]
    [SerializeField] private float waveIntroDuration = 0f;

    /// <summary>True si la caméra vue de dessus (top-down) est actuellement active.</summary>
    public bool IsTopDownActive { get; private set; } = false;

    private Coroutine introRoutine;
    private CinemachineFollow    _topDownFollow;
    private CinemachineHardLookAt _topDownHardLookAt;

    private static readonly Vector3 _defaultOffset = new Vector3(0f, 20f, 0f);

    private void Awake()
    {
        if (waveIntroCamera != null) waveIntroCamera.enabled = false;
        if (topDownCamera   != null) topDownCamera.enabled   = false;

        if (topDownCamera != null)
        {
            var go = (topDownCamera as Component)?.gameObject;
            if (go != null)
            {
                _topDownFollow     = go.GetComponent<CinemachineFollow>();
                _topDownHardLookAt = go.GetComponent<CinemachineHardLookAt>();
            }
        }
    }

    private void Start()
    {
        if (PlayerPrefs.GetInt("TopDownMode", 0) == 1)
            SetTopDownCamera();
        else
            SetGameplayCamera();
    }

    // ----------------------------------------------------------------
    //  API publique
    // ----------------------------------------------------------------

    /// <summary>Bascule entre caméra FPS et caméra top-down.</summary>
    public void ToggleTopDown()
    {
        if (IsTopDownActive)
            SetGameplayCamera();
        else
            SetTopDownCamera();
    }

    /// <summary>Activer la caméra FPS de gameplay.</summary>
    public void SetGameplayCamera()
    {
        IsTopDownActive = false;
        ApplyTopDownFollow(WorldSpace: true);
        if (_topDownHardLookAt != null) _topDownHardLookAt.enabled = true;
        EnableOnly(gameplayCamera);
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    /// <summary>Activer la caméra vue de dessus (top-down).</summary>
    public void SetTopDownCamera()
    {
        IsTopDownActive = true;
        EnableOnly(topDownCamera);
        ApplyTopDownFollow(WorldSpace: true);
        // Hard Look At désactivé → rotation caméra fixe droit vers le bas
        if (_topDownHardLookAt != null) _topDownHardLookAt.enabled = false;
        var tdGo = (topDownCamera as Component)?.gameObject;
        if (tdGo != null) tdGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        Cursor.lockState = CursorLockMode.Confined;
        Cursor.visible = false;
    }

    /// <summary>Activer la caméra de mort.</summary>
    public void SetDeathCamera()
    {
        IsTopDownActive = false;
        ApplyTopDownFollow(WorldSpace: true);
        EnableOnly(deathCamera);
    }

    /// <summary>Lance la séquence d'intro de vague.</summary>
    public void PlayWaveIntro()
    {
        if (introRoutine != null)
            StopCoroutine(introRoutine);

        introRoutine = StartCoroutine(PlayWaveIntroRoutine());
    }

    // ----------------------------------------------------------------
    //  Internals
    // ----------------------------------------------------------------

    /// <summary>
    /// Applique les paramètres CinemachineFollow selon le mode actif.
    /// WorldSpace=true  → offset purement vertical (0,20,0), binding WorldSpace.
    /// WorldSpace=false → offset arrière-haut (0,15,-5), LockToTargetWithWorldUp.
    /// </summary>
    private void ApplyTopDownFollow(bool WorldSpace)
    {
        if (_topDownFollow == null) return;

        var settings = _topDownFollow.TrackerSettings;
        if (WorldSpace)
        {
            settings.BindingMode       = BindingMode.WorldSpace;
            _topDownFollow.FollowOffset = _defaultOffset;
        }
        else
        {
            settings.BindingMode       = BindingMode.LockToTargetWithWorldUp;
            _topDownFollow.FollowOffset = _defaultOffset;
        }
        _topDownFollow.TrackerSettings = settings;
    }

    private IEnumerator PlayWaveIntroRoutine()
    {
        EnableOnly(waveIntroCamera);
        yield return new WaitForSeconds(waveIntroDuration);
        EnableOnly(gameplayCamera);
        introRoutine = null;
    }

    private void EnableOnly(Behaviour activeCamera)
    {
        if (gameplayCamera  != null) gameplayCamera.enabled  = (gameplayCamera  == activeCamera);
        if (topDownCamera   != null) topDownCamera.enabled   = (topDownCamera   == activeCamera);
        if (waveIntroCamera != null) waveIntroCamera.enabled = (waveIntroCamera == activeCamera);
        if (deathCamera     != null) deathCamera.enabled     = (deathCamera     == activeCamera);
    }
}
