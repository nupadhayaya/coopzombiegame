using System;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

// A plain test menu. "This computer" needs no internet. "Online" uses Unity's
// services and gives you a join code to send to your friend.
public class JoinMenu : MonoBehaviour
{
    const int MaxPlayers = 4;

    ISession session;
    string joinCode = "";
    string status = "";
    bool busy;

    void OnGUI()
    {
        NetworkManager net = NetworkManager.Singleton;
        if (net == null) return;

        GUILayout.BeginArea(new Rect(20, 20, 280, net.IsListening ? 175 : 340), GUI.skin.box);

        if (net.IsListening)
        {
            GUILayout.Label(net.IsHost ? "Hosting" : net.IsConnectedClient ? "Connected" : "Connecting...");
            if (session != null) GUILayout.Label("Join code: " + session.Code);
            GUILayout.Label("WASD move, Shift sprint, C slide\n"
                + "Space jump and vault\n"
                + "E carry, hold right click to throw\n"
                + "Esc frees the mouse");
            if (GUILayout.Button("Leave")) Leave();
        }
        else
        {
            GUI.enabled = !busy;
            GUILayout.Label("This computer");
            if (GUILayout.Button("Host")) net.StartHost();
            if (GUILayout.Button("Join")) net.StartClient();

            GUILayout.Space(10);
            GUILayout.Label("Online");
            if (GUILayout.Button("Create session")) Run(CreateSession);
            joinCode = GUILayout.TextField(joinCode);
            if (GUILayout.Button("Join with code")) Run(JoinSession);
            GUI.enabled = true;
        }

        GUILayout.Label(status);
        GUILayout.EndArea();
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

    async void Leave()
    {
        try
        {
            if (session != null) await session.LeaveAsync();
        }
        catch (Exception e)
        {
            Debug.LogException(e);
        }

        session = null;
        if (NetworkManager.Singleton != null) NetworkManager.Singleton.Shutdown();
    }
}
