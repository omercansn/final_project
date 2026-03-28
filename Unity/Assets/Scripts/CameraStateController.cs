using System.Collections;
using UnityEngine;

public class CameraStateController : MonoBehaviour
{
    [Header("Cinemachine Camera Components")]
    [SerializeField] private Behaviour gameplayCamera;
    [SerializeField] private Behaviour waveIntroCamera;
    [SerializeField] private Behaviour deathCamera;

    [Header("Flow")]
    [SerializeField] private float waveIntroDuration = 0f; // 0f to skip entirely

    private Coroutine introRoutine;

    private void Awake()
    {
        // Ne olursa olsun intro sistemini en başta kapat
        if (waveIntroCamera != null) waveIntroCamera.enabled = false;
    }

    private void Start()
    {
        SetGameplayCamera();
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
