using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Lanceur du serveur Python PDDA depuis Unity.
/// 
/// Ce composant gère le cycle de vie complet du sous-processus Python
/// (démarrage, vérification de santé, arrêt propre) afin d'éliminer
/// la nécessité d'ouvrir un terminal séparé.
/// 
/// Persiste entre les scènes grâce au patron DontDestroyOnLoad.
/// Le processus Python est automatiquement terminé à la fermeture
/// de l'application ou au retour au menu.
/// </summary>
public class PddaServerLauncher : MonoBehaviour
{
    public static PddaServerLauncher Instance { get; private set; }

    /// <summary>État actuel du serveur.</summary>
    public enum ServerStatus { Stopped, Starting, Running, Error }
    public ServerStatus Status { get; private set; } = ServerStatus.Stopped;
    public string StatusMessage { get; private set; } = "";
    public bool CameraEnabled { get; private set; } = false;

    /// <summary>Événement déclenché quand le serveur est prêt.</summary>
    public event Action OnServerReady;
    /// <summary>Événement déclenché en cas d'erreur.</summary>
    public event Action<string> OnServerError;

    private Process _serverProcess;
    private const string SERVER_URL = "http://127.0.0.1:8000";
    private const int MAX_HEALTH_RETRIES = 20;       // 20 × 500ms = 10s max
    private const float HEALTH_CHECK_INTERVAL = 0.5f;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);

#if UNITY_WEBGL && !UNITY_EDITOR
        Status = ServerStatus.Running;
        StatusMessage = "Serveur distant actif (WebGL)";
        OnServerReady?.Invoke();
        enabled = false;
#endif
    }

    private void OnApplicationQuit()
    {
        StopServer();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
        StopServer();
    }

    // ─────────────────────────────────────────────
    //  API PUBLIQUE
    // ─────────────────────────────────────────────

    /// <summary>
    /// Démarrer le serveur PDDA. Le seul drapeau de démarrage reste le
    /// consentement caméra ; les signaux comportementaux (accuracy / damage /
    /// ttk) sont toujours « on » au démarrage, le mode σ effectif étant
    /// piloté en runtime par /set_mode (touches 1/2/3 dans Unity).
    /// </summary>
    public void StartServer(bool withCamera)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        Status = ServerStatus.Running;
        StatusMessage = "Serveur distant actif (WebGL)";
        OnServerReady?.Invoke();
        return;
#endif
        if (Status == ServerStatus.Running || Status == ServerStatus.Starting)
        {
            UnityEngine.Debug.Log("[PddaLauncher] Serveur déjà actif.");
            return;
        }

        CameraEnabled = withCamera;
        Status = ServerStatus.Starting;
        StatusMessage = "Démarrage du serveur PDDA...";

        // Résoudre le chemin du dossier DDA_Model.
        //  - Éditeur : frère du dossier racine Unity (../../DDA_Model depuis Assets/)
        //  - Build livré : inclus dans StreamingAssets/DDA_Model
        // On essaie d'abord la disposition éditeur ; fallback sur StreamingAssets
        // pour que le build fonctionne sans configuration manuelle.
        string editorPath = Path.GetFullPath(
            Path.Combine(Application.dataPath, "..", "..", "DDA_Model"));
        string streamingPath = Path.Combine(Application.streamingAssetsPath, "DDA_Model");

        string dda_path;
        if (Directory.Exists(editorPath))
        {
            dda_path = editorPath;
        }
        else if (Directory.Exists(streamingPath))
        {
            dda_path = streamingPath;
        }
        else
        {
            SetError(
                $"Dossier DDA_Model introuvable. Editor: {editorPath} | "
                + $"Build: {streamingPath}"
            );
            return;
        }
        UnityEngine.Debug.Log($"[PddaLauncher] DDA_Model utilise : {dda_path}");

        string emotionFlag = withCamera ? "on" : "off";

        try
        {
            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = "python",
                Arguments = "-m uvicorn api_server:app --host 127.0.0.1 --port 8000",
                WorkingDirectory = dda_path,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            // Variables d'environnement PDDA
            psi.EnvironmentVariables["PDDA_CONTROLLER"] = "ql";
            psi.EnvironmentVariables["PDDA_EMOTION"] = emotionFlag;
            // Tous les signaux comportementaux activés au démarrage. Le mode σ
            // (caméra seule / comportement seul / combiné) est désormais choisi
            // en jeu via /set_mode — le serveur reconfigure les drapeaux par
            // session à chaque bascule, ces env vars ne servent plus que de
            // valeurs par défaut pour les scripts CLI hors API.
            psi.EnvironmentVariables["PDDA_USE_ACCURACY"] = "on";
            psi.EnvironmentVariables["PDDA_USE_DAMAGE"] = "on";
            psi.EnvironmentVariables["PDDA_USE_TTK"] = "on";
            psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";

            // Forcer l'encodage UTF-8 pour la lecture des sorties
            psi.StandardOutputEncoding = System.Text.Encoding.UTF8;
            psi.StandardErrorEncoding = System.Text.Encoding.UTF8;

            _serverProcess = new Process { StartInfo = psi };

            // Capturer la sortie pour le debug
            _serverProcess.OutputDataReceived += (s, e) =>
            {
                if (!string.IsNullOrEmpty(e.Data))
                    UnityEngine.Debug.Log($"[PDDA] {e.Data}");
            };
            _serverProcess.ErrorDataReceived += (s, e) =>
            {
                if (!string.IsNullOrEmpty(e.Data))
                    UnityEngine.Debug.Log($"[PDDA] {e.Data}");
            };

            _serverProcess.Start();
            _serverProcess.BeginOutputReadLine();
            _serverProcess.BeginErrorReadLine();

            UnityEngine.Debug.Log(
                $"[PddaLauncher] Processus démarré (PID {_serverProcess.Id}), " +
                $"caméra={emotionFlag}, chemin={dda_path}");

            // Lancer la vérification de santé
            StartCoroutine(HealthCheckLoop());
        }
        catch (Exception ex)
        {
            SetError($"Impossible de démarrer Python : {ex.Message}");
        }
    }

    /// <summary>Arrêter proprement le serveur Python et tous ses sous-processus.</summary>
    public void StopServer()
    {
        if (_serverProcess != null && !_serverProcess.HasExited)
        {
            try
            {
                // Sur Windows, Kill() ne termine que le processus parent.
                // taskkill /T tue l'arbre de processus entier (uvicorn + workers).
                int pid = _serverProcess.Id;
                Process killProc = new Process();
                killProc.StartInfo = new ProcessStartInfo
                {
                    FileName = "taskkill",
                    Arguments = $"/T /F /PID {pid}",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };
                killProc.Start();
                killProc.WaitForExit(3000);
                UnityEngine.Debug.Log($"[PddaLauncher] Serveur arrêté (PID {pid} + enfants).");
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning(
                    $"[PddaLauncher] Erreur lors de l'arrêt : {ex.Message}");
            }
        }
        _serverProcess = null;
        Status = ServerStatus.Stopped;
        StatusMessage = "";
    }

    // ─────────────────────────────────────────────
    //  VÉRIFICATION DE SANTÉ
    // ─────────────────────────────────────────────

    /// <summary>
    /// Interroge /health toutes les 500ms jusqu'à obtenir une réponse 200.
    /// </summary>
    private IEnumerator HealthCheckLoop()
    {
        StatusMessage = "Attente du serveur...";

        for (int attempt = 0; attempt < MAX_HEALTH_RETRIES; attempt++)
        {
            yield return new WaitForSecondsRealtime(HEALTH_CHECK_INTERVAL);

            // Vérifier si le processus a planté
            if (_serverProcess == null || _serverProcess.HasExited)
            {
                SetError("Le processus Python s'est arrêté de manière inattendue.");
                yield break;
            }

            using (UnityWebRequest req = UnityWebRequest.Get($"{SERVER_URL}/health"))
            {
                req.timeout = 2;
                yield return req.SendWebRequest();

                if (req.result == UnityWebRequest.Result.Success)
                {
                    Status = ServerStatus.Running;
                    StatusMessage = CameraEnabled
                        ? "Serveur PDDA actif (caméra activée)"
                        : "Serveur PDDA actif";
                    UnityEngine.Debug.Log(
                        $"[PddaLauncher] Serveur prêt après {attempt + 1} tentative(s).");
                    OnServerReady?.Invoke();
                    yield break;
                }
            }

            StatusMessage = $"Attente du serveur... ({attempt + 1}/{MAX_HEALTH_RETRIES})";
        }

        SetError("Délai d'attente dépassé : le serveur n'a pas répondu.");
    }

    private void SetError(string message)
    {
        Status = ServerStatus.Error;
        StatusMessage = message;
        UnityEngine.Debug.LogError($"[PddaLauncher] {message}");
        OnServerError?.Invoke(message);
    }
}
