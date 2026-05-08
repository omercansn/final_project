using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Client HTTP pour la boucle de décision PDDA.
/// Envoie périodiquement un instantané de télémétrie au service Python
/// (POST /decide) et applique la décision retournée au SpawnSettingsApplier.
/// </summary>
public class PddaApiClient : MonoBehaviour
{
    [Header("Point de terminaison")]
    [SerializeField] private string decideUrl = "http://YOUR_SERVER_IP:8000/decide";
    public static string ServerBaseUrl { get; private set; } = "http://127.0.0.1:8000";
    // Per-session token issued by the server on /start_session. Replaces the
    // old static API key so nothing sensitive is baked into the WebGL build.
    public static string SessionToken { get; private set; } = "";
    public const string TokenHeader = "X-Session-Token";

    // Stable browser-side UUID. Source of truth for player identity now that
    // nicknames are display-only.
    public static string DeviceId { get; private set; } = "";
    [SerializeField] private float decisionIntervalSeconds = 5f;

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern string PddaGetDeviceId();
#endif

    // Cle PlayerPrefs : UUID stable specifique au profil joueur (pas a la
    // machine). On l'utilise comme device_id principal cote serveur. Avantage
    // par rapport a SystemInfo.deviceUniqueIdentifier : le joueur peut le
    // regenerer (bouton "Demarrer comme nouveau joueur") quand la meme
    // machine est partagee entre plusieurs personnes.
    private const string DeviceUuidPrefKey = "DeviceUuid";
    private const string ForceNewPrefKey   = "ForceNewPlayer";

    /// <summary>Generer un nouvel UUID stocke dans PlayerPrefs et le renvoyer.</summary>
    public static string RegenerateDeviceId()
    {
        string fresh = System.Guid.NewGuid().ToString();
        PlayerPrefs.SetString(DeviceUuidPrefKey, fresh);
        PlayerPrefs.Save();
        DeviceId = fresh;
        return fresh;
    }

    private static string ResolveDeviceId()
    {
        // 1. UUID dedie au profil, persiste cote client.
        string stored = PlayerPrefs.GetString(DeviceUuidPrefKey, "");
        if (!string.IsNullOrEmpty(stored)) return stored;

        // 2. Premiere fois : on derive une seed depuis le navigateur ou la
        //    machine puis on persiste pour que la prochaine session retombe
        //    sur la meme cle.
#if UNITY_WEBGL && !UNITY_EDITOR
        string seed;
        try { seed = PddaGetDeviceId(); }
        catch { seed = SystemInfo.deviceUniqueIdentifier; }
#else
        string seed = SystemInfo.deviceUniqueIdentifier;
#endif
        if (string.IsNullOrEmpty(seed)) seed = System.Guid.NewGuid().ToString();
        PlayerPrefs.SetString(DeviceUuidPrefKey, seed);
        PlayerPrefs.Save();
        return seed;
    }

    [Header("Références")]
    [SerializeField] private SpawnSettingsApplier spawnSettings;
    [SerializeField] private GameplayTelemetryCollector telemetryCollector;

    // Flag statique : distingue le premier lancement des restarts (morts)
    private static bool _sessionInitialized = false;

    // Identifiant incrémental de la fenêtre (statique pour survivre aux rechargements)
    private static int windowId = 1;

    public static MetaPayload LastMeta { get; private set; }

    /// <summary>Called by CalibrationSceneManager after calibration completes so
    /// SampleScene performs a fresh /start_session (face already registered).</summary>
    public static void ResetSessionFlag() { _sessionInitialized = false; }

    private void Start()
    {
        if (spawnSettings == null || telemetryCollector == null)
        {
            Debug.LogError("PddaApiClient : Références obligatoires manquantes.");
            enabled = false;
            return;
        }

        if (telemetryCollector.DecisionWindowSeconds > 0f)
            decisionIntervalSeconds = telemetryCollector.DecisionWindowSeconds;

        // Skip API initialization entirely if we are in the calibration scene 
        // to prevent false "Restarts" and duplicate sessions from being created.
        if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "CalibrationScene")
        {
            Debug.Log(
                "[PDDA] Kalibrasyon sahnesindeyiz, API baslatmasi "
                + "atlanıyor (Cift oturum onlendi)."
            );
            return;
        }

        StartCoroutine(LoadConfigThenStart());
    }

    private IEnumerator LoadConfigThenStart()
    {
        yield return StartCoroutine(LoadConfigFromEnv());
        StartCoroutine(InitializeSession());
    }

    private IEnumerator LoadConfigFromEnv()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        // No secrets shipped with the build: only the public URL is hardcoded.
        // The session token comes back from /start_session at runtime.
        ServerBaseUrl = "https://pdda.servequake.com";
        decideUrl = "https://pdda.servequake.com/decide";
        yield return null;
#else
        string envPath = Path.Combine(Application.streamingAssetsPath, "DDA_Model", ".env");
        if (File.Exists(envPath))
            ParseEnv(File.ReadAllText(envPath));
        yield return null;
#endif
    }

    private void ParseEnv(string content)
    {
        foreach (string line in content.Split('\n'))
        {
            string l = line.Trim();
            if (l.StartsWith("SERVER_IP="))
            {
                string ip = l.Substring("SERVER_IP=".Length).Trim();
                ServerBaseUrl = $"https://{ip}";
                decideUrl = $"https://{ip}/decide";
            }
        }
    }
    private IEnumerator InitializeSession()
    {
        // Resolve the persistent device id once per session — this is the
        // primary identity key on the server side now.
        if (string.IsNullOrEmpty(DeviceId))
            DeviceId = ResolveDeviceId() ?? "";

        // Construire l'URL avec le paramètre is_restart
        string startUrl = decideUrl.Replace("/decide", "/start_session");
        var query = new List<string>();
        if (_sessionInitialized)
        {
            query.Add("is_restart=true");
            Debug.Log("[PDDA] Restart détecté — conservation de la difficulté courante.");
        }
        else
        {
            Debug.Log("[PDDA] Premier lancement — identification de l'appareil...");
            string nickname = PlayerPrefs.GetString("TempNickname", "");
            if (!string.IsNullOrEmpty(nickname))
                query.Add($"nickname={UnityWebRequest.EscapeURL(nickname)}");

            // "Demarrer comme nouveau joueur" : le menu pose ce flag avant
            // de charger la scene. On regenere localement le device_id pour
            // qu'aucun lookup ne tombe sur l'ancienne fiche, puis on demande
            // au serveur de creer une nouvelle fiche meme si la camera matche.
            if (PlayerPrefs.GetInt(ForceNewPrefKey, 0) == 1)
            {
                RegenerateDeviceId();
                query.Add("force_new=true");
                PlayerPrefs.SetInt(ForceNewPrefKey, 0); // one-shot
                PlayerPrefs.Save();
                Debug.Log(
                    "[PDDA] force_new : nouvel UUID local + creation "
                    + "forcee cote serveur."
                );
            }
        }
        if (!string.IsNullOrEmpty(DeviceId))
            query.Add($"device_id={UnityWebRequest.EscapeURL(DeviceId)}");
        if (query.Count > 0)
            startUrl += "?" + string.Join("&", query);
        
        using UnityWebRequest request = UnityWebRequest.Get(startUrl);
        yield return request.SendWebRequest();

        if (request.result == UnityWebRequest.Result.Success)
        {
            StartSessionResponse response = JsonUtility.FromJson<StartSessionResponse>(
                request.downloadHandler.text
            );

            // Persist the per-session token so every other endpoint can be reached.
            if (response != null && !string.IsNullOrEmpty(response.session_token))
            {
                SessionToken = response.session_token;

                // If the player consented to camera analysis at the menu, start
                // the browser-side capture loop now that we have a token.
                if (PlayerPrefs.GetInt("CameraConsent", 0) == 1
                    && !PddaWebCamera.IsActive)
                {
                    string uploadUrl = ServerBaseUrl.TrimEnd('/') + "/upload_frame";
                    PddaWebCamera.StartCapture(
                        uploadUrl,
                        SessionToken,
                        2000
                    );
                    Debug.Log("[PDDA] Browser camera capture demandée.");
                }
            }

            if (response != null && GameManager.Instance != null)
            {
                GameManager.Instance.isCalibrating = response.calibrating;                
                    string currentScene =
                        UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
                
                // Sahne yönlendirmesi
                if (response.calibrating && currentScene != "CalibrationScene")
                {
                    Debug.Log(
                        "[PDDA] Yeni oyuncu, Kalibrasyon sahnesine "
                        + "yonlendiriliyor."
                    );
                    // Set flag BEFORE loading so CalibrationScene's InitializeSession
                    // sends is_restart=true and doesn't trigger the redirect loop again.
                    _sessionInitialized = true;
                    UnityEngine.SceneManagement.SceneManager.LoadScene("CalibrationScene");
                    yield break;
                }
                else if (!response.calibrating
                    && currentScene == "CalibrationScene"
                    && !_sessionInitialized)
                {
                    // Only skip calibration if this was a fresh (non-restart) call that found
                    // a known player. When _sessionInitialized=true (restart), we stay in
                    // CalibrationScene and let CalibrationSceneManager handle the timer.
                    Debug.Log(
                        "[PDDA] Eski/Kayitli oyuncu, kalibrasyon "
                        + "atlanip dogrudan ana oyuna (SampleScene) "
                        + "yonlendiriliyor."
                    );
                    UnityEngine.SceneManagement.SceneManager.LoadScene("SampleScene");
                    yield break;
                }            }

            // Appliquer la difficulté initiale UNIQUEMENT au premier lancement
            if (!_sessionInitialized && response != null && response.initial_difficulty != null)
            {
                Debug.Log(
                    $"[PDDA] Joueur identifie : {response.player.name}. "
                    + "Configuration initiale appliquee."
                );
                spawnSettings.ApplyDecision(
                    response.initial_difficulty.spawn_interval,
                    response.initial_difficulty.max_active_enemies,
                    response.initial_difficulty.active_spawn_points
                );
            }
        }
        else
        {
            Debug.LogWarning(
                $"[PDDA] Echec de l'initialisation de la session : "
                + $"{request.error}"
            );
        }

        // Marquer la session comme initialisée (ne plus réinitialiser la difficulté)
        _sessionInitialized = true;

        // Débloquer l'apparition des ennemis une fois l'identification terminée
        var spawner = FindFirstObjectByType<EnemySpawnManager>();
        if (spawner != null)
        {
            spawner.StartSpawning();
        }

        // Démarrer la boucle de décision
        StartCoroutine(DecisionLoop());
    }

    /// <summary>
    /// Boucle infinie : envoyer une requête de décision puis attendre
    /// l'intervalle configuré avant le cycle suivant.
    /// Ignore les cycles lorsque la partie est terminée (mort du joueur)
    /// afin d'éviter les « fenêtres fantômes » qui faussent le stress.
    /// </summary>
    private IEnumerator DecisionLoop()
    {
        while (true)
        {
            // Ne pas envoyer de données si la partie est terminée
            if (GameManager.Instance == null || !GameManager.Instance.isGameOver)
            {
                yield return SendDecisionRequest();
            }

            yield return new WaitForSeconds(decisionIntervalSeconds);
        }
    }

    /// <summary>
    /// Construit la requête JSON, l'envoie au service Python,
    /// analyse la réponse et applique la décision.
    /// </summary>
    private IEnumerator SendDecisionRequest()
    {
        // Construire le corps de la requête à partir de la télémétrie
        DecideRequest req = BuildRequest();
        string json = JsonUtility.ToJson(req);
        byte[] bodyRaw = Encoding.UTF8.GetBytes(json);

        // Préparer la requête HTTP POST
        using UnityWebRequest request = new UnityWebRequest(decideUrl, "POST");
        request.uploadHandler = new UploadHandlerRaw(bodyRaw);
        request.downloadHandler = new DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type", "application/json");
        request.SetRequestHeader(TokenHeader, SessionToken);

        yield return request.SendWebRequest();

        // Vérifier le succès de la requête réseau
        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.LogWarning($"Requête PDDA échouée : {request.error}");
            yield break;
        }

        // Analyser la réponse JSON du contrôleur
        DecideResponse response = JsonUtility.FromJson<DecideResponse>(
            request.downloadHandler.text);

        if (response == null || response.decision == null)
        {
            Debug.LogWarning("Échec de l'analyse de la réponse PDDA.");
            yield break;
        }

        // Appliquer la décision du contrôleur aux paramètres de jeu
        spawnSettings.ApplyDecision(
            response.decision.spawn_interval,
            response.decision.max_active_enemies,
            response.decision.active_spawn_points
        );

        if (response.meta != null)
        {
            LastMeta = response.meta;
        }

        windowId++;
    }

    /// <summary>
    /// Construit l'objet de requête à partir de l'instantané de télémétrie
    /// et des paramètres de difficulté courants.
    /// </summary>
    private DecideRequest BuildRequest()
    {
        TelemetryWindowSnapshot snapshot =
            telemetryCollector.ConsumeWindowSnapshot();

        return new DecideRequest
        {
            window_id = windowId,
            ts = GetUtcPlusThreeTimestamp(),
            state = new StatePayload
            {
                accuracy = Round3(snapshot.accuracy),
                damage_taken = Round3(snapshot.damageTaken),
                time_to_kill = Round3(snapshot.timeToKill),
                survival_time = Round3(snapshot.survivalTime)
            },
            session = new SessionPayload
            {
                accuracy = Round3(telemetryCollector.SessionAccuracy),
                damage_taken = Round3(telemetryCollector.SessionDamageTaken),
                avg_ttk = Round3(telemetryCollector.SessionAvgTtk),
                kills = telemetryCollector.SessionKills,
                survival_time = Round3(telemetryCollector.TotalSurvivalTime),
                shots = telemetryCollector.SessionShotsFired,
                hits = telemetryCollector.SessionShotsHit
            },
            current_difficulty = new CurrentDifficultyPayload
            {
                spawn_interval = spawnSettings.SpawnInterval,
                max_active_enemies = spawnSettings.MaxActiveEnemies,
                active_spawn_points = spawnSettings.ActiveSpawnPoints
            }
        };
    }

    /// <summary>Génère un horodatage UTC+03 au format lisible.</summary>
    private static string GetUtcPlusThreeTimestamp()
    {
        DateTime utcPlus3 = DateTime.UtcNow.AddHours(3);
        return utcPlus3.ToString("yyyy-MM-dd HH:mm:ss 'UTC+03'");
    }

    /// <summary>Arrondir un flottant à 3 décimales.</summary>
    private static float Round3(float value)
    {
        return (float)Math.Round(value, 3);
    }

    // --- Structures de sérialisation JSON (internes) ---

    [Serializable]
    private class DecideRequest
    {
        public int window_id;
        public string ts;
        public StatePayload state;
        public SessionPayload session;
        public CurrentDifficultyPayload current_difficulty;
    }

    [Serializable]
    private class StatePayload
    {
        public float accuracy;
        public float damage_taken;
        public float time_to_kill;
        public float survival_time;
    }

    [Serializable]
    private class SessionPayload
    {
        public float accuracy;
        public float damage_taken;
        public float avg_ttk;
        public int kills;
        public float survival_time;
        public int shots;   // Cumulative shots fired in session (was missing → DB always 0)
        public int hits;    // Cumulative shots hit in session
    }

    [Serializable]
    private class CurrentDifficultyPayload
    {
        public float spawn_interval;     // Intervalle d'apparition (s)
        public int max_active_enemies;   // Plafond d'ennemis actifs
        public int active_spawn_points;  // Nombre de points d'apparition actifs
    }

    [Serializable]
    public class MetaPayload
    {
        public string controller;
        public float sigma;
        public int state_idx;
        public string action;
        public float reward;
        public int diff_idx;
    }

    [Serializable]
    public class DecideResponse
    {
        public int window_id;            // Miroir de la requête (corrélation)
        public DecisionPayload decision; // Nouveaux paramètres décidés
        public MetaPayload meta;         // <--- METADONNEES
    }

    [Serializable]
    public class DecisionPayload
    {
        public float spawn_interval;     // Nouvel intervalle d'apparition
        public int max_active_enemies;   // Nouveau plafond d'ennemis
        public int active_spawn_points;  // Nouveaux points actifs
    }
    [Serializable]
    private class StartSessionResponse
    {
        public string status;
        public int session_id;
        public string session_token;
        public PlayerInfo player;
        public DecisionPayload initial_difficulty;
        public bool calibrating; // Nouveau
    }

    [Serializable]
    private class PlayerInfo
    {
        public int id;
        public string name;
    }
}
