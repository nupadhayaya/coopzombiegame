using System;
using Unity.Netcode;
using UnityEngine;

// Shows the name of the room you're standing in, so the team can call things out
// while the house is still gray boxes.
public class RoomNames : MonoBehaviour
{
    [Serializable]
    public struct Room
    {
        public string name;
        public Vector3 min;     // the corner with the lowest x and z, at floor height
        public Vector3 max;
    }

    public Room[] rooms;

    // The name of the room that a place is in, or "" if it's outside.
    public string At(Vector3 place)
    {
        foreach (Room room in rooms)
        {
            if (place.x < room.min.x || place.x > room.max.x) continue;
            if (place.z < room.min.z || place.z > room.max.z) continue;
            if (place.y < room.min.y - 0.5f || place.y > room.min.y + 2.9f) continue;
            return room.name;
        }
        return "";
    }

    string room = "";
    float enteredAt;

    void OnGUI()
    {
        NetworkManager net = NetworkManager.Singleton;
        if (JoinMenu.Paused || GasRun.GameOver || net == null || net.LocalClient == null || net.LocalClient.PlayerObject == null) return;

        string now = At(net.LocalClient.PlayerObject.transform.position);
        if (now != room)
        {
            room = now;
            enteredAt = Time.time;
        }
        RetroUI.Begin();
        RetroHud.Room(room, Time.time - enteredAt);
    }
}
