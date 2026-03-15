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

    [Header("Fake Telemetry for Initial Integration")]
    [SerializeField, Range(0f, 1f)] private float accuracy = 0.65f;
    [SerializeField] private float damageTaken = 20f;
    [SerializeField] private float timeToKill = 1.7f;
    [SerializeField] private float survivalTime = 30f;

    private int windowId = 1;

    private void Start()
    {
        if (spawnSettings == null)
        {
            Debug.LogError("PddaApiClient: SpawnSettingsApplier reference is missing.");
            enabled = false;
            return;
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
            response.decision.max_active_enemies
        );

        windowId++;
    }

    private DecideRequest BuildRequest()
    {
        return new DecideRequest
        {
            window_id = windowId,
            ts = GetUtcPlusThreeTimestamp(),
            state = new StatePayload
            {
                accuracy = accuracy,
                damage_taken = damageTaken,
                time_to_kill = timeToKill,
                survival_time = survivalTime
            },
            current_difficulty = new CurrentDifficultyPayload
            {
                spawn_interval = spawnSettings.SpawnInterval,
                max_active_enemies = spawnSettings.MaxActiveEnemies
            }
        };
    }

    private static string GetUtcPlusThreeTimestamp()
    {
        DateTime utcPlus3 = DateTime.UtcNow.AddHours(3);
        return utcPlus3.ToString("yyyy-MM-dd HH:mm:ss 'UTC+03'");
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
    }
}
