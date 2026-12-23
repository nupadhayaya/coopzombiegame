using UnityEngine;

// Physics layers. Bodies pass through players and zombies so they never block a doorway.
public static class GameLayers
{
    public const int Player = 8;
    public const int Zombie = 9;
    public const int Body = 10;

    // Shots pass through players and bodies.
    public const int ShotMask = ~((1 << Player) | (1 << Body) | (1 << 2));

    // Walls, floors and furniture.
    public const int World = ~((1 << Player) | (1 << Zombie) | (1 << Body) | (1 << 2));

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void SetUp()
    {
        Physics.IgnoreLayerCollision(Player, Body);
        Physics.IgnoreLayerCollision(Zombie, Body);
    }
}
