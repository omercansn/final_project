using System.Collections;
using UnityEngine;

/// <summary>
/// Contrôleur d'état de caméra pour le système Cinemachine.
/// Gère la transition entre les caméras virtuelles (gameplay, intro de vague, mort)
/// en activant/désactivant les composants Cinemachine correspondants.
/// </summary>
public class CameraStateController : MonoBehaviour
{
    [Header("Composants caméra Cinemachine")]
    [SerializeField] private Behaviour gameplayCamera;
    [SerializeField] private Behaviour waveIntroCamera;
    [SerializeField] private Behaviour deathCamera;

    [Header("Flux")]
    [SerializeField] private float waveIntroDuration = 0f; // 0f pour ignorer l'intro

    private Coroutine introRoutine;

    private void Awake()
    {
        // Désactiver la caméra d'intro dès le démarrage
        if (waveIntroCamera != null) waveIntroCamera.enabled = false;
    }

    private void Start()
    {
        // Activer la caméra de gameplay par défaut
        SetGameplayCamera();
    }

    /// <summary>
    /// Lance la séquence d'introduction de vague (caméra panoramique).
    /// </summary>
    public void PlayWaveIntro()
    {
        if (introRoutine != null)
        {
            StopCoroutine(introRoutine);
        }

        introRoutine = StartCoroutine(PlayWaveIntroRoutine());
    }

    /// <summary>Activer uniquement la caméra de gameplay.</summary>
    public void SetGameplayCamera()
    {
        EnableOnly(gameplayCamera);
    }

    /// <summary>Activer uniquement la caméra de mort.</summary>
    public void SetDeathCamera()
    {
        EnableOnly(deathCamera);
    }

    /// <summary>
    /// Coroutine : affiche la caméra d'intro pendant la durée configurée
    /// puis revient automatiquement à la caméra de gameplay.
    /// </summary>
    private IEnumerator PlayWaveIntroRoutine()
    {
        EnableOnly(waveIntroCamera);
        yield return new WaitForSeconds(waveIntroDuration);
        EnableOnly(gameplayCamera);
        introRoutine = null;
    }

    /// <summary>
    /// Active la caméra spécifiée et désactive toutes les autres.
    /// </summary>
    /// <param name="activeCamera">Composant Cinemachine à activer.</param>
    private void EnableOnly(Behaviour activeCamera)
    {
        if (gameplayCamera != null)
            gameplayCamera.enabled = (gameplayCamera == activeCamera);

        if (waveIntroCamera != null)
            waveIntroCamera.enabled = (waveIntroCamera == activeCamera);

        if (deathCamera != null)
            deathCamera.enabled = (deathCamera == activeCamera);
    }
}
