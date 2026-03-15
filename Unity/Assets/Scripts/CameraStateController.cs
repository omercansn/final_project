using System.Collections;
using UnityEngine;

public class CameraStateController : MonoBehaviour
{
    [Header("Cinemachine Camera Components")]
    [SerializeField] private Behaviour gameplayCamera;
    [SerializeField] private Behaviour waveIntroCamera;
    [SerializeField] private Behaviour deathCamera;

    [Header("Flow")]
    [SerializeField] private bool playIntroOnStart = true;
    [SerializeField] private float waveIntroDuration = 2.5f;

    private Coroutine introRoutine;

    private void Start()
    {
        if (playIntroOnStart)
        {
            PlayWaveIntro();
        }
        else
        {
            SetGameplayCamera();
        }
    }

    public void PlayWaveIntro()
    {
        if (introRoutine != null)
        {
            StopCoroutine(introRoutine);
        }

        introRoutine = StartCoroutine(PlayWaveIntroRoutine());
    }

    public void SetGameplayCamera()
    {
        EnableOnly(gameplayCamera);
    }

    public void SetDeathCamera()
    {
        EnableOnly(deathCamera);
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
        if (gameplayCamera != null)
        {
            gameplayCamera.enabled = gameplayCamera == activeCamera;
        }

        if (waveIntroCamera != null)
        {
            waveIntroCamera.enabled = waveIntroCamera == activeCamera;
        }

        if (deathCamera != null)
        {
            deathCamera.enabled = deathCamera == activeCamera;
        }
    }
}
