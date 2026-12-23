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

    void OnGUI()
    {
        NetworkManager net = NetworkManager.Singleton;
        if (net == null || net.LocalClient == null || net.LocalClient.PlayerObject == null) return;

        Vector3 player = net.LocalClient.PlayerObject.transform.position;
        foreach (Room room in rooms)
        {
            if (player.x < room.min.x || player.x > room.max.x) continue;
            if (player.z < room.min.z || player.z > room.max.z) continue;
            if (player.y < room.min.y || player.y > room.min.y + 2.9f) continue;
            GUI.Box(new Rect(Screen.width / 2f - 90, Screen.height - 50, 180, 30), room.name);
            return;
        }
    }
}
