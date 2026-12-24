using System;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;

// The main menu, the pause menu (Esc) and the way back. "This computer" needs no
// internet. "Online" uses Unity's services and gives you a join code for friends.
public class JoinMenu : MonoBehaviour
{
    const int MaxPlayers = 4;

    // PlayerMove reads this, so clicking a button doesn't grab the mouse.
    public static bool Paused { get; private set; }

    // The join code for friends, or empty when you're not online.
    public static string Code { get; private set; } = "";

    // True while the connection closes, after pressing leave.
    public static bool Leaving { get; private set; }

    static JoinMenu instance;

    // Survives reloading the scene, so the main menu can say what happened.
    static string notice = "";

    ISession session;
    string joinCode = "";
    string status = "";
    bool busy;
    bool wasInGame;
    bool joiningLocally;

    void Awake()
    {
        instance = this;
        Leaving = false;
        Paused = false;
        status = notice;
        notice = "";
        SetCursorLocked(false);
    }

    void Update()
    {
        Code = session != null ? session.Code : "";
        NetworkManager net = NetworkManager.Singleton;
        if (net == null || Leaving) return;

        if (InGame(net))
        {
            wasInGame = true;
            joiningLocally = false;
            if (CrewRoom.ShowsRoom)
            {
                if (Paused || Cursor.lockState != CursorLockMode.None) SetPaused(false, false);
            }
            else if (Input.GetKeyDown(KeyCode.Escape)) SetPaused(!Paused, Paused);
            return;
        }

        if (net.IsListening) return; // still connecting
        if (wasInGame) BackToMainMenu(Why(net, "The host ended the game, or you lost connection."));
        else if (joiningLocally)
        {
            joiningLocally = false;
            status = Why(net, "No game found on this computer.");
        }
    }

    // The host's own words, if they gave a reason. Netcode's start with a bracket.
    static string Why(NetworkManager net, string otherwise)
    {
        string reason = net != null ? net.DisconnectReason : "";
        return string.IsNullOrEmpty(reason) || reason.StartsWith("[") ? otherwise : reason;
    }

    public static void Leave()
    {
        if (instance != null) instance.BackToMainMenu("");
    }

    // With a crew room in the scene, people wait there first. They only get a body in
    // the game once the host starts. Everyone has to set this before connecting.
    static void UseCrewRoom(NetworkManager net)
    {
        CrewRoom room = CrewRoom.Instance;
        net.NetworkConfig.ConnectionApproval = room != null;
        net.ConnectionApprovalCallback = null;
        if (room != null) net.ConnectionApprovalCallback = room.Approve;
    }

    static bool InGame(NetworkManager net) => net.IsListening && (net.IsHost || net.IsConnectedClient);

    void SetPaused(bool paused, bool lockCursor)
    {
        Paused = paused;
        SetCursorLocked(lockCursor);
    }

    static void SetCursorLocked(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    // Closes the connection, then reloads the scene, so the next game starts clean.
    // When the host does this, the game ends for everyone.
    async void BackToMainMenu(string message)
    {
        if (Leaving) return;
        Leaving = true;
        SetPaused(true, false);

        try
        {
            // Don't wait forever if the internet is down.
            if (session != null) await Task.WhenAny(session.LeaveAsync(), Task.Delay(4000));
        }
        catch (Exception e)
        {
            Debug.LogWarning("Leaving the session: " + e.Message);
        }

        NetworkManager net = NetworkManager.Singleton;
        if (net != null)
        {
            if (net.IsListening) net.Shutdown();
            while (net != null && net.ShutdownInProgress) await Task.Yield();
            // It normally survives a scene change, and the scene brings its own.
            if (net != null) Destroy(net.gameObject);
            await Task.Yield();
            await Task.Yield();
        }

        if (this == null) return; // Play mode was stopped
        notice = message;

        // Forget anything left over from the last game.
        Zombie.Alive.Clear();
        ZombieBody.All.Clear();
        Barricade.All.Clear();
        PlankBag.All.Clear();
        PlankPile.All.Clear();
        GasCan.All.Clear();
        PlayerHealth.All.Clear();
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    void OnGUI()
    {
        NetworkManager net = NetworkManager.Singleton;
        RetroUI.Begin();
        if (Leaving)
        {
            RetroMenu.Connecting("PACKING UP", false);
            return;
        }
        if (net == null) return;

        if (!net.IsListening) MainMenu(net);
        else if (!InGame(net))
        {
            if (RetroMenu.Connecting("DIALING", !busy) == RetroMenu.Pick.Cancel) BackToMainMenu("");
        }
        else if (Paused)
        {
            RetroMenu.Pick pick = RetroMenu.Pause(Code, net.IsHost);
            if (pick == RetroMenu.Pick.Resume) SetPaused(false, true);
            else if (pick == RetroMenu.Pick.Leave) BackToMainMenu("");
        }
    }

    // RetroMenu draws it. This is what the buttons do.
    void MainMenu(NetworkManager net)
    {
        int character = CrewAnimator.Chosen;
        string myName = CrewRoom.MyName;
        RetroMenu.Pick pick = RetroMenu.Main(ref joinCode, ref myName, ref character, CrewAnimator.Names, CrewAnimator.About, status, busy, !Application.isEditor);
        if (character != CrewAnimator.Chosen) CrewAnimator.Chosen = character;
        if (myName != CrewRoom.MyName) CrewRoom.MyName = myName;
        if (pick != RetroMenu.Pick.Nothing) UseCrewRoom(net);

        switch (pick)
        {
            case RetroMenu.Pick.HostOnline: Run(CreateSession); break;
            case RetroMenu.Pick.JoinOnline:
                if (joinCode.Trim().Length > 0) Run(JoinSession);
                else status = "Type your friend's code in the box first.";
                break;
            case RetroMenu.Pick.HostHere: net.StartHost(); break;
            case RetroMenu.Pick.JoinHere: joiningLocally = net.StartClient(); break;
            case RetroMenu.Pick.Quit: Application.Quit(); break;
        }
    }

    async void Run(Func<Task> action)
    {
        busy = true;
        status = "Working...";
        try
        {
            await SignIn();
            await action();
            status = "";
        }
        catch (Exception e)
        {
            status = Why(NetworkManager.Singleton, e.Message);
            Debug.LogException(e);
        }
        finally
        {
            busy = false;
        }
    }

    static async Task SignIn()
    {
        if (UnityServices.State != ServicesInitializationState.Initialized)
        {
            var options = new InitializationOptions();
#if UNITY_EDITOR
            // Gives each test window its own identity.
            options.SetProfile("test" + UnityEngine.Random.Range(0, 1000000));
#endif
            await UnityServices.InitializeAsync(options);
        }

        if (!AuthenticationService.Instance.IsSignedIn)
            await AuthenticationService.Instance.SignInAnonymouslyAsync();
    }

    async Task CreateSession()
    {
        var options = new SessionOptions { MaxPlayers = MaxPlayers }.WithRelayNetwork();
        session = await MultiplayerService.Instance.CreateSessionAsync(options);
    }

    async Task JoinSession()
    {
        session = await MultiplayerService.Instance.JoinSessionByCodeAsync(joinCode.Trim());
    }
}
