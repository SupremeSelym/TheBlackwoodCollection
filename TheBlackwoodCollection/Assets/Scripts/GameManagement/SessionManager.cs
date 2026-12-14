using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;

public class SessionManager : MonoBehaviour
{
    public static SessionManager Instance { get; private set; }

    [SerializeField] string menuScene = "LobbyScreen";
    [SerializeField] string roomScene = "Lobby";

    public string PlayerName { get; set; } = "Player";

    const string NameKey = "name";
    const string ReadyKey = "ready";

    ISession currentSession;
    IList<ISessionInfo> sessionList = new List<ISessionInfo>();

    public ISession CurrentSession
    {
        get
        {
            if (currentSession != null) return currentSession;

            // The SDK tracks joined sessions even if our await never returned
            var joined = MultiplayerService.Instance?.Sessions;
            if (joined != null)
                foreach (var s in joined.Values) return s;

            return null;
        }
    }
    public IList<ISessionInfo> SessionList => sessionList;
    public bool IsReady { get; private set; }

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    async void Start()
    {
        await UnityServices.InitializeAsync();

        MultiplayerService.Instance.SessionAdded += s => currentSession = s;
        MultiplayerService.Instance.SessionRemoved += s => { if (currentSession == s) currentSession = null; };

        if (!AuthenticationService.Instance.IsSignedIn)
            await AuthenticationService.Instance.SignInAnonymouslyAsync();

        IsReady = true;
    }

    // ---------- HOST ----------
    public async Task CreateSession(string name, int maxPlayers = 4, bool isPrivate = false)
    {
        var options = new SessionOptions
        {
            Name = name,
            MaxPlayers = maxPlayers,
            IsPrivate = isPrivate
        }.WithRelayNetwork();

        currentSession = await MultiplayerService.Instance.CreateSessionAsync(options);
        LoadRoomScene();
    }

    void LoadRoomScene()
    {
        var nm = NetworkManager.Singleton;
        if (nm != null && nm.IsServer)
            nm.SceneManager.LoadScene(roomScene, LoadSceneMode.Single);
    }

    async Task OnSessionEntered()
    {
        try
        {
            currentSession.CurrentPlayer.SetProperty(NameKey,
                new PlayerProperty(PlayerName, VisibilityPropertyOptions.Member));
            currentSession.CurrentPlayer.SetProperty(ReadyKey,
                new PlayerProperty("0", VisibilityPropertyOptions.Member));
            await currentSession.SaveCurrentPlayerDataAsync();
        }
        catch (System.Exception e) { Debug.LogWarning(e); }

        LoadRoomScene();
    }
    // ---------- CLIENT ----------
    public async Task RefreshSessionList()
    {
        var results = await MultiplayerService.Instance.QuerySessionsAsync(new QuerySessionsOptions());
        sessionList = results.Sessions;
    }

    public async Task JoinById(string sessionId)
    {
        currentSession = await MultiplayerService.Instance.JoinSessionByIdAsync(sessionId);
    }

    public async Task JoinByCode(string code)
    {
        currentSession = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
    }

    public async Task QuickJoin()
    {
        currentSession = await MultiplayerService.Instance.MatchmakeSessionAsync(
            new QuickJoinOptions { Timeout = System.TimeSpan.FromSeconds(10), CreateSession = true },
            new SessionOptions { MaxPlayers = 4 }.WithRelayNetwork());

        LoadRoomScene();
    }

    // ---------- LEAVE ----------
    public async Task LeaveSession()
    {
        if (currentSession == null) return;

        try
        {
            if (currentSession.IsHost) await currentSession.AsHost().DeleteAsync();
            else await currentSession.LeaveAsync();
        }
        catch (System.Exception e) { Debug.LogWarning(e); }

        currentSession = null;
        ReturnToMenu();
    }

    public void ReturnToMenu()
    {
        currentSession = null;

        var nm = NetworkManager.Singleton;
        if (nm != null && nm.IsListening) nm.Shutdown();

        SceneManager.LoadScene(menuScene);
    }

    async void OnApplicationQuit()
    {
        if (currentSession == null) return;
        try
        {
            if (currentSession.IsHost) await currentSession.AsHost().DeleteAsync();
            else await currentSession.LeaveAsync();
        }
        catch { }
    }

// ---------- TEST UI ----------
    /*async void OnGUI()
    {
        if (busy) return;
        if (currentSession != null) return;
        //if (currentSession != null)
        //{
        //    GUILayout.BeginArea(new Rect(10, 10, 350, 120));
        //    GUILayout.Label($"Session: {currentSession.Name}   Code: {currentSession.Code}");
        //    GUILayout.Label($"Players: {currentSession.PlayerCount}/{currentSession.MaxPlayers}");
        //    if (GUILayout.Button("Leave")) { busy = true; await LeaveSession(); busy = false; }
        //    GUILayout.EndArea();
        //    return;
        //}

        GUILayout.BeginArea(new Rect(10, 10, 350, 500));

        sessionName = GUILayout.TextField(sessionName, 20);
        if (GUILayout.Button("Create Session")) { busy = true; await CreateSession(sessionName); busy = false; }
        if (GUILayout.Button("Quick Join")) { busy = true; await QuickJoin(); busy = false; }

        joinCode = GUILayout.TextField(joinCode, 8);
        if (GUILayout.Button("Join by Code")) { busy = true; await JoinByCode(joinCode); busy = false; }

        if (GUILayout.Button("Refresh List")) { busy = true; await RefreshSessionList(); busy = false; }

        foreach (var s in sessionList)
        {
            int players = s.MaxPlayers - s.AvailableSlots;
            if (GUILayout.Button($"{s.Name}  ({players}/{s.MaxPlayers})"))
            { busy = true; await JoinById(s.Id); busy = false; }
        }

        GUILayout.EndArea();
    }*/
}