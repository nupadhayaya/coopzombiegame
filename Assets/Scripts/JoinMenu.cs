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

    // Survives reloading the scene, so the main menu can say what happened.
    static string notice = "";

    ISession session;
    string joinCode = "";
    string status = "";
    bool busy;
    bool leaving;
    bool wasInGame;
    bool joiningLocally;

    void Awake()
    {
        Paused = false;
        status = notice;
        notice = "";
        SetCursorLocked(false);
    }

    void Update()
    {
        NetworkManager net = NetworkManager.Singleton;
        if (net == null || leaving) return;

        if (InGame(net))
        {
            wasInGame = true;
            joiningLocally = false;
            if (Input.GetKeyDown(KeyCode.Escape)) SetPaused(!Paused);
            return;
        }

        if (net.IsListening) return; // still connecting
        if (wasInGame) BackToMainMenu("The host ended the game, or you lost connection.");
        else if (joiningLocally)
        {
            joiningLocally = false;
            status = "No game found on this computer.";
        }
    }

    static bool InGame(NetworkManager net) => net.IsListening && (net.IsHost || net.IsConnectedClient);

    void SetPaused(bool paused)
    {
        Paused = paused;
        SetCursorLocked(!paused);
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
        if (leaving) return;
        leaving = true;
        SetPaused(true);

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
        if (leaving)
        {
            GUI.Box(Centered(260, 40), "Leaving...");
            return;
        }

        NetworkManager net = NetworkManager.Singleton;
        if (net == null) return;

        if (!net.IsListening) MainMenu(net);
        else if (!InGame(net)) ConnectingMenu();
        else if (Paused) PauseMenu(net);
        else GUI.Box(new Rect(20, 20, 220, 26), session != null ? "Code " + session.Code + "   Esc: menu" : "Esc: menu");
    }

    void MainMenu(NetworkManager net)
    {
        GUILayout.BeginArea(Centered(300, 360), GUI.skin.box);
        GUILayout.Label("LAST RESPONDERS");
        GUILayout.Space(10);

        GUI.enabled = !busy;
        GUILayout.Label("Online");
        if (GUILayout.Button("Create session")) Run(CreateSession);
        GUILayout.Space(6);
        joinCode = GUILayout.TextField(joinCode);
        if (GUILayout.Button("Join with code"))
        {
            if (joinCode.Trim().Length > 0) Run(JoinSession);
            else status = "Type your friend's code in the box first.";
        }

        GUILayout.Space(14);
        GUILayout.Label("This computer (testing)");
        if (GUILayout.Button("Host")) net.StartHost();
        if (GUILayout.Button("Join")) joiningLocally = net.StartClient();
        GUI.enabled = true;

        // The Editor has its own stop button.
        GUILayout.Space(14);
        if (!Application.isEditor && GUILayout.Button("Quit")) Application.Quit();

        GUILayout.Label(status);
        GUILayout.EndArea();
    }

    void ConnectingMenu()
    {
        GUILayout.BeginArea(Centered(260, 70), GUI.skin.box);
        GUILayout.Label("Connecting...");
        if (!busy && GUILayout.Button("Cancel")) BackToMainMenu("");
        GUILayout.EndArea();
    }

    void PauseMenu(NetworkManager net)
    {
        // The rest of the screen text hides while this is open. This darkens the game.
        GUI.color = new Color(0f, 0f, 0f, 0.6f);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = Color.white;

        GUILayout.BeginArea(Centered(300, 320), GUI.skin.box);
        GUILayout.Label(session != null ? "MENU   Join code: " + session.Code : "MENU");
        GUILayout.Space(6);
        if (GUILayout.Button("Resume")) SetPaused(false);
        if (GUILayout.Button(net.IsHost ? "End game for everyone" : "Leave game")) BackToMainMenu("");
        GUILayout.Space(10);
        GUILayout.Label("WASD move, Shift sprint, C slide\n"
            + "Space jump and vault\n"
            + "Left click shoot, R reload\n"
            + "E carry or take planks, hold right click to throw\n"
            + "Hold F nail, pour gas or help someone up\n"
            + "Hold T take a plank down\n"
            + "1 to 5 buy at the shop");
        GUILayout.Label("The game keeps going while this is open.");
        GUILayout.EndArea();
    }

    static Rect Centered(float width, float height)
    {
        return new Rect((Screen.width - width) / 2f, (Screen.height - height) / 2f, width, height);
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
            status = e.Message;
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
