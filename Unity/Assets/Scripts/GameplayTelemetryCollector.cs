using System.Collections.Generic;
using UnityEngine;

public class GameplayTelemetryCollector : MonoBehaviour
{
    public static GameplayTelemetryCollector Instance { get; private set; }

    [Header("Window")]
    [SerializeField] private float decisionWindowSeconds = 5f;

    private int shotsFired;
    private int shotsHit;
    private float damageTaken;
    private float aliveSecondsInWindow;
    private bool playerAlive = true;

    private readonly List<float> ttkSamples = new List<float>();

    // Fallback values keep telemetry stable when a window has sparse events.
    private float lastAccuracy = 0.5f;
    private float lastTtk = 1.8f;

    public float DecisionWindowSeconds => decisionWindowSeconds;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("GameplayTelemetryCollector: Multiple instances detected. Keeping the latest one.");
        }

        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        if (playerAlive)
        {
            aliveSecondsInWindow += Time.deltaTime;
        }
    }

    public void RegisterShotFired()
    {
        shotsFired++;
    }

    public static void ReportShotFired()
    {
        if (Instance != null)
        {
            Instance.RegisterShotFired();
        }
    }

    public void RegisterShotHit()
    {
        shotsHit++;
    }

    public static void ReportShotHit()
    {
        if (Instance != null)
        {
            Instance.RegisterShotHit();
        }
    }

    public void RegisterDamageTaken(float amount)
    {
        damageTaken += Mathf.Max(0f, amount);
    }

    public static void ReportDamageTaken(float amount)
    {
        if (Instance != null)
        {
            Instance.RegisterDamageTaken(amount);
        }
    }

    public void RegisterEnemyKilled(float timeToKillSeconds)
    {
        if (timeToKillSeconds >= 0f)
        {
            ttkSamples.Add(timeToKillSeconds);
        }
    }

    public static void ReportEnemyKilled(float timeToKillSeconds)
    {
        if (Instance != null)
        {
            Instance.RegisterEnemyKilled(timeToKillSeconds);
        }
    }

    public void SetPlayerAlive(bool isAlive)
    {
        playerAlive = isAlive;
    }

    public static void ReportPlayerAlive(bool isAlive)
    {
        if (Instance != null)
        {
            Instance.SetPlayerAlive(isAlive);
        }
    }

    public TelemetryWindowSnapshot ConsumeWindowSnapshot()
    {
        float accuracy = shotsFired > 0 ? (float)shotsHit / shotsFired : lastAccuracy;
        float avgTtk = ttkSamples.Count > 0 ? Average(ttkSamples) : lastTtk;

        TelemetryWindowSnapshot snapshot = new TelemetryWindowSnapshot
        {
            accuracy = Mathf.Clamp01(accuracy),
            damageTaken = Mathf.Max(0f, damageTaken),
            timeToKill = Mathf.Max(0f, avgTtk),
            survivalTime = Mathf.Clamp(aliveSecondsInWindow, 0f, decisionWindowSeconds)
        };

        lastAccuracy = snapshot.accuracy;
        lastTtk = snapshot.timeToKill;

        ResetWindowCounters();
        return snapshot;
    }

    private void ResetWindowCounters()
    {
        shotsFired = 0;
        shotsHit = 0;
        damageTaken = 0f;
        aliveSecondsInWindow = 0f;
        ttkSamples.Clear();
    }

    private static float Average(List<float> values)
    {
        if (values.Count == 0)
        {
            return 0f;
        }

        float total = 0f;
        for (int i = 0; i < values.Count; i++)
        {
            total += values[i];
        }

        return total / values.Count;
    }
}

[System.Serializable]
public struct TelemetryWindowSnapshot
{
    public float accuracy;
    public float damageTaken;
    public float timeToKill;
    public float survivalTime;
}
