using System;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

public class GameClock : NetworkBehaviour
{
    public const string TargetSceneName = "MU-FRAME";

    [Header("References")]
    public TMP_Text clockText;

    [Header("Settings")]
    [Tooltip("In-game seconds that pass per real second. 72 = 6 game hours in 5 real minutes.")]
    public float gameSecondsPerRealSecond = 72f;
    [Tooltip("Hour the clock stops at (24h format). 6 = 6:00 AM.")]
    public int endHour = 6;

    [Header("Debug")]
    public bool debugLogs = true;

    public event Action OnClockFinished;

    public bool IsFinished { get; private set; }
    public float GameSeconds { get; private set; }

    private readonly NetworkVariable<double> startTime = new NetworkVariable<double>(
        -1.0,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    public override void OnNetworkSpawn()
    {
        if (clockText == null)
        {
            Debug.LogWarning($"[GameClock] clockText is missing on {gameObject.name}.", this);
        }

        if (IsServer && NetworkManager.Singleton != null && NetworkManager.Singleton.SceneManager != null)
        {
            NetworkManager.Singleton.SceneManager.OnSceneEvent += HandleSceneEvent;
        }

        // Covers cases where the player spawns directly inside MU-FRAME
        if (IsServer && SceneManager.GetActiveScene().name == TargetSceneName)
        {
            StartClockNow();
        }
    }

    public override void OnNetworkDespawn()
    {
        if (IsServer && NetworkManager.Singleton != null && NetworkManager.Singleton.SceneManager != null)
        {
            NetworkManager.Singleton.SceneManager.OnSceneEvent -= HandleSceneEvent;
        }
    }

    private void HandleSceneEvent(SceneEvent sceneEvent)
    {
        if (!IsServer) return;

        bool isLoadDone =
            sceneEvent.SceneEventType == SceneEventType.LoadComplete ||
            sceneEvent.SceneEventType == SceneEventType.LoadEventCompleted;

        if (!isLoadDone) return;

        string activeScene = SceneManager.GetActiveScene().name;
        bool matchesScene = activeScene == TargetSceneName || sceneEvent.SceneName == TargetSceneName;

        if (matchesScene && startTime.Value < 0)
        {
            StartClockNow();
        }
    }

    public void StartClockNow()
    {
        if (!IsServer || NetworkManager.Singleton == null) return;

        IsFinished = false;
        GameSeconds = 0f;
        startTime.Value = NetworkManager.Singleton.ServerTime.Time;

        if (debugLogs)
        {
            Debug.Log($"[GameClock] Started at ServerTime={startTime.Value} in scene '{SceneManager.GetActiveScene().name}' at {gameSecondsPerRealSecond} gameSec/realSec.", this);
        }
    }

    private void Start()
    {
        UpdateText();
    }

    private void Update()
    {
        if (IsFinished) return;
        if (!IsSpawned || NetworkManager.Singleton == null || startTime.Value < 0) return;

        double elapsedReal = NetworkManager.Singleton.ServerTime.Time - startTime.Value;
        if (elapsedReal < 0) elapsedReal = 0;

        float endSeconds = endHour * 3600f;
        GameSeconds = (float)(elapsedReal * gameSecondsPerRealSecond);

        if (GameSeconds >= endSeconds)
        {
            GameSeconds = endSeconds;
            IsFinished = true;
            UpdateText();
            OnClockFinished?.Invoke();
            return;
        }

        UpdateText();
    }

    private void UpdateText()
    {
        if (clockText == null) return;

        int totalMinutes = (int)(GameSeconds / 60f);
        int hour24 = totalMinutes / 60;
        int minute = totalMinutes % 60;

        string suffix = hour24 < 12 ? "AM" : "PM";
        int hour12 = hour24 % 12;
        if (hour12 == 0) hour12 = 12;

        clockText.text = $"{hour12}:{minute:00} {suffix}";
    }
}