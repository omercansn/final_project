using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Écoute les touches 1 / 2 / 3 et demande au serveur de basculer le mode σ
/// pour la session en cours.
///
/// Correspondance :
///   1 → Caméra seule (groupe 0)
///   2 → Comportement seul (groupe 1)
///   3 → Combiné (groupe 2)
///
/// Le changement de mode modifie le calcul de σ et la Q-table active.
/// L'EMA et l'état éphémère du contrôleur sont réinitialisés côté serveur
/// à chaque bascule.
/// </summary>
public class SigmaModeController : MonoBehaviour
{
    private PddaApiClient _client;

    private void Start()
    {
        _client = FindFirstObjectByType<PddaApiClient>();
    }

    private void Update()
    {
        if (_client == null)
        {
            _client = FindFirstObjectByType<PddaApiClient>();
            if (_client == null) return;
        }

        // Bloquer si la partie est terminée ou en pause.
        if (GameManager.Instance != null && GameManager.Instance.isGameOver) return;

        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame)
            _client.RequestModeSwitch(0);
        else if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame)
            _client.RequestModeSwitch(1);
        else if (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame)
            _client.RequestModeSwitch(2);
    }
}
