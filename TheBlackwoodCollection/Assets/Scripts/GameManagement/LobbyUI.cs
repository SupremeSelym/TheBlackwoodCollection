using System;
using System.Threading.Tasks;
using TMPro;
using Unity.Netcode;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class LobbyUI : MonoBehaviour
{
    [Header("Panels")]
    [SerializeField] GameObject menuPanel;
    [SerializeField] GameObject lobbyPanel;
    [SerializeField] TMP_Text statusText;

    [Header("Menu panel")]
    [SerializeField] TMP_InputField playerNameInput;
    [SerializeField] TMP_InputField sessionNameInput;
    [SerializeField] TMP_InputField joinCodeInput;
    [SerializeField] Button createButton;
    [SerializeField] Button quickJoinButton;
    [SerializeField] Button joinCodeButton;
    [SerializeField] Button refreshButton;
    [SerializeField] Transform sessionListContent;
    [SerializeField] Button sessionRowPrefab;      // a Button with a TMP_Text child

    [Header("Lobby panel")]
    [SerializeField] TMP_Text lobbyTitleText;
    [SerializeField] TMP_Text codeText;
    [SerializeField] TMP_Text playerCountText;
    [SerializeField] TMP_Text waitingText;
    [SerializeField] Transform playerListContent;
    [SerializeField] TMP_Text playerRowPrefab;
    [SerializeField] Button readyButton;
    [SerializeField] TMP_Text readyButtonText;
    [SerializeField] Button startButton;
    [SerializeField] Button leaveButton;

    const string NameKey = "name";
    const string ReadyKey = "ready";

    SessionManager sessions => SessionManager.Instance;
    ISession session;
    bool busy;
    bool dirty;
    float refreshTimer;

    void ApplyName() => sessions.PlayerName = playerNameInput.text;

    void Start()
    {
        // Lobby Menu objects only exist in the menu scene
        if (menuPanel != null)
        {
            if (string.IsNullOrEmpty(playerNameInput.text))
                playerNameInput.text = "Player" + UnityEngine.Random.Range(100, 999);
            if (string.IsNullOrEmpty(sessionNameInput.text))
                sessionNameInput.text = "My Game";

            createButton.onClick.AddListener(() => _ = Run(async () =>
            { ApplyName(); await sessions.CreateSession(sessionNameInput.text); }));

            quickJoinButton.onClick.AddListener(() => _ = Run(async () =>
            { ApplyName(); await sessions.QuickJoin(); }));

            joinCodeButton.onClick.AddListener(() => _ = Run(async () =>
            { ApplyName(); await sessions.JoinByCode(joinCodeInput.text.Trim()); }));

            refreshButton.onClick.AddListener(() => _ = Run(async () =>
            {
                await sessions.RefreshSessionList();
                PopulateSessionList();
            }));
        }

        // Lobby objects only exist in the Lobby scene
        if (lobbyPanel != null)
        {
            readyButton.onClick.AddListener(() => _ = Run(ToggleReady));
            startButton.onClick.AddListener(() => _ = Run(StartGame));
            leaveButton.onClick.AddListener(() => _ = Run(sessions.LeaveSession));
        }

        if (statusText != null) statusText.text = "";
        ShowPanels();
    }


    void OnDestroy() => Unbind();

    void Update()
    {
        if (sessions == null) return;

        if (menuPanel != null)
        {
            bool canAct = sessions.IsReady && !busy;
            createButton.interactable = canAct;
            quickJoinButton.interactable = canAct;
            joinCodeButton.interactable = canAct;
            refreshButton.interactable = canAct;
        }

        if (lobbyPanel == null) return;   // menu scene: nothing more to do

        if (sessions != null && sessions.CurrentSession != session) Bind(sessions.CurrentSession);
        if (session == null) return;

        refreshTimer -= Time.deltaTime;
        if (refreshTimer <= 0f) { refreshTimer = 1f; dirty = true; }
        if (dirty) { dirty = false; RefreshLobby(); }

        readyButton.interactable = session != null;
        Debug.Log(
        $"[LobbyUI] IsHost: {session?.IsHost}, " +
        $"Session Null: {session == null}, " +
        $"Busy: {busy}, " +
        $"Ready Interactable: {readyButton.interactable}"
        );
        leaveButton.interactable = session != null && !busy ;
        startButton.interactable = session.IsHost && AllReady() && !busy;
    }


    // ---------- Session binding ----------
    void Bind(ISession newSession)
    {
        Unbind();
        busy = false;
        session = newSession;

        if (session != null)
        {
            session.Changed += MarkDirty;
            session.PlayerJoined += MarkDirty;
            session.PlayerHasLeft += MarkDirty;
            session.Deleted += OnSessionDeleted;
            dirty = true;
            _ = InitLocalPlayer();
        }

        ShowPanels();
    }

    void Unbind()
    {
        if (session == null) return;
        session.Changed -= MarkDirty;
        session.PlayerJoined -= MarkDirty;
        session.PlayerHasLeft -= MarkDirty;
        session.Deleted -= OnSessionDeleted;
        session = null;
    }

    void MarkDirty() => dirty = true;
    void MarkDirty(string _) => dirty = true;

    void OnSessionDeleted()
    {
        // Host closed the lobby
        sessions.ReturnToMenu();
    }

    void ShowPanels()
    {
        if (menuPanel != null) menuPanel.SetActive(session == null);
        if (lobbyPanel != null) lobbyPanel.SetActive(true);
    }


    // ---------- Helpers ----------
    static string GetProp(IReadOnlyPlayer p, string key, string fallback = "") =>
        p.Properties != null && p.Properties.TryGetValue(key, out var prop) ? prop.Value : fallback;

    bool AllReady()
    {
        foreach (var p in session.Players)
            if (GetProp(p, ReadyKey, "0") != "0") return false;
        return session.Players.Count > 0 ;   // remove to allow solo starts
    }

    // Runs an async action with busy handling and error display
    async Task Run(Func<Task> action)
    {
        if (busy) return;
        busy = true;
        try
        {
            await action();
            if (this != null) statusText.text = "";
        }
        catch (Exception e)
        {
            Debug.LogWarning(e);
            if (this != null) statusText.text = e.Message;
        }
        finally { busy = false; }
    }

    // ---------- Actions ----------
    async Task ToggleReady()
    {
        bool isReady = GetProp(session.CurrentPlayer, ReadyKey, "0") == "0";
        session.CurrentPlayer.SetProperty(ReadyKey,
            new PlayerProperty(isReady ? "0" : "1", VisibilityPropertyOptions.Member));
        await session.SaveCurrentPlayerDataAsync();
        dirty = true;
    }

    [SerializeField] string gameScene = "Lobby";   // must be in Build Settings

    async Task StartGame()
    {
        var host = session.AsHost();
        host.IsLocked = true;
        await host.SavePropertiesAsync();

        NetworkManager.Singleton.SceneManager.LoadScene(gameScene, LoadSceneMode.Single);
    }

    async Task InitLocalPlayer()
    {
        try
        {
            string n = string.IsNullOrEmpty(sessions.PlayerName) || sessions.PlayerName == "Player"
                ? "Player" + UnityEngine.Random.Range(100, 999)
                : sessions.PlayerName;

            session.CurrentPlayer.SetProperty(NameKey,
                new PlayerProperty(n, VisibilityPropertyOptions.Member));
            session.CurrentPlayer.SetProperty(ReadyKey,
                new PlayerProperty("0", VisibilityPropertyOptions.Member));
            await session.SaveCurrentPlayerDataAsync();
        }
        catch (Exception e) { Debug.LogWarning("[InitLocalPlayer] " + e); }
    }
    // ---------- UI building ----------
    void PopulateSessionList()
    {
        foreach (Transform child in sessionListContent) Destroy(child.gameObject);

        foreach (var s in sessions.SessionList)
        {
            string id = s.Id;
            int players = s.MaxPlayers - s.AvailableSlots;

            Button row = Instantiate(sessionRowPrefab, sessionListContent);
            row.GetComponentInChildren<TMP_Text>().text = $"{s.Name}  ({players}/{s.MaxPlayers})";
            row.onClick.AddListener(() => _ = Run(async () => await sessions.JoinById(id)));
        }
    }

    void RefreshLobby()
    {
        lobbyTitleText.text = session.Name;
        codeText.text = $"Join code: {session.Code}";
        playerCountText.text = $"Players: {session.Players.Count}/{session.MaxPlayers}";

        foreach (Transform child in playerListContent) Destroy(child.gameObject);

        foreach (var p in session.Players)
        {
            string name = GetProp(p, NameKey, "Connecting...");
            //bool ready = GetProp(p, ReadyKey, "0") == "1";
            string tags = (p.Id == session.Host ? " [HOST]" : "") +
                          (p.Id == session.CurrentPlayer.Id ? " (you)" : "");

            TMP_Text row = Instantiate(playerRowPrefab, playerListContent);
            //row.text = $"{(ready ? "[READY]" : "[ ... ]")}  {name}{tags}";
        }

        bool localReady = GetProp(session.CurrentPlayer, ReadyKey, "0") == "1";
        readyButtonText.text = localReady ? "Unready" : "Ready";

        startButton.gameObject.SetActive(session.IsHost);
        waitingText.text = session.IsHost
            ? (AllReady() ? "" : "Waiting for everyone to be ready...")
            : "Waiting for the host to start...";
    }
}