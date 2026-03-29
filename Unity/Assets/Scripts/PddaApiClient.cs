using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

public class PddaApiClient : MonoBehaviour
{
    [Header("Endpoint")]
    [SerializeField] private string decideUrl = "http://127.0.0.1:8000/decide";
    [SerializeField] private float decisionIntervalSeconds = 5f;

    [Header("References")]
    [SerializeField] private SpawnSettingsApplier spawnSettings;
    [SerializeField] private GameplayTelemetryCollector telemetryCollector;

    private static int windowId = 1;

    private void Start()
    {
        if (spawnSettings == null || telemetryCollector == null)
        {
            Debug.LogError("PddaApiClient: Missing required references.");
            enabled = false;
            return;
        }

        // Keep API cadence aligned with telemetry window length.
        if (telemetryCollector.DecisionWindowSeconds > 0f)
        {
            decisionIntervalSeconds = telemetryCollector.DecisionWindowSeconds;
        }

        StartCoroutine(DecisionLoop());
    }

    private IEnumerator DecisionLoop()
    {
        while (true)
        {
            yield return SendDecisionRequest();
            yield return new WaitForSeconds(decisionIntervalSeconds);
        }
    }

    private IEnumerator SendDecisionRequest()
    {
        DecideRequest req = BuildRequest();
        string json = JsonUtility.ToJson(req);
        byte[] bodyRaw = Encoding.UTF8.GetBytes(json);

        using UnityWebRequest request = new UnityWebRequest(decideUrl, "POST");
        request.uploadHandler = new UploadHandlerRaw(bodyRaw);
        request.downloadHandler = new DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type", "application/json");

        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.LogWarning($"PDDA request failed: {request.error}");
            yield break;
        }

        DecideResponse response = JsonUtility.FromJson<DecideResponse>(request.downloadHandler.text);
        if (response == null || response.decision == null)
        {
            Debug.LogWarning("PDDA response parse failed.");
            yield break;
        }

        spawnSettings.ApplyDecision(
            response.decision.spawn_interval,
            response.decision.max_active_enemies,
            response.decision.active_spawn_points
        );

        windowId++;
    }

    private DecideRequest BuildRequest()
    {
        TelemetryWindowSnapshot snapshot = telemetryCollector.ConsumeWindowSnapshot();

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
            current_difficulty = new CurrentDifficultyPayload
            {
                spawn_interval = spawnSettings.SpawnInterval,
                max_active_enemies = spawnSettings.MaxActiveEnemies,
                active_spawn_points = spawnSettings.ActiveSpawnPoints
            }
        };
    }

    private static string GetUtcPlusThreeTimestamp()
    {
        DateTime utcPlus3 = DateTime.UtcNow.AddHours(3);
        return utcPlus3.ToString("yyyy-MM-dd HH:mm:ss 'UTC+03'");
    }

    private static float Round3(float value)
    {
        return (float)Math.Round(value, 3);
    }

    [Serializable]
    private class DecideRequest
    {
        public int window_id;
        public string ts;
        public StatePayload state;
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
    private class CurrentDifficultyPayload
    {
        public float spawn_interval;
        public int max_active_enemies;
        public int active_spawn_points;
    }

    [Serializable]
    private class DecideResponse
    {
        public int window_id;
        public DecisionPayload decision;
    }

    [Serializable]
    private class DecisionPayload
    {
        public float spawn_interval;
        public int max_active_enemies;
        public int active_spawn_points;
    }
}
