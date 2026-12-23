using System;
using UnityEngine;

public enum ZombieType : byte { Shambler, Crawler, Runner, Bloater, Howler }

// The numbers for one type of zombie. The list is on the Zombie prefab, so you can
// change any of these without touching code.
[Serializable]
public class ZombieKind
{
    public string name;
    [Tooltip("Which outfits it can wear. 0 is Zombie1 in the art folder, 1 is Zombie2, and so on.")]
    public int[] outfits;

    [Header("Body")]
    public int health = 100;
    public float size = 1f;
    [Tooltip("0.1 means some are 10% smaller and some 10% bigger. Big ones are tougher and slower.")]
    public float sizeVaries = 0.1f;
    [Tooltip("How wide the body is to shoot at. 1 is a thin person.")]
    public float girth = 1f;

    [Header("Moving")]
    public float speed = 2f;
    public float speedVaries = 0.2f;

    [Header("Fighting")]
    public int damage = 10;
    public float boardDamage = 1f;          // times its normal damage
    public float windUp = 0.32f;            // from raising its arms to hurting you
    public float timeBetweenAttacks = 1.2f;
    [Range(0f, 1.5f)] public float staggers = 1f;       // 0 can't be stopped by shots

    [Header("After")]
    public int cash = 10;                   // at the grinder

    public static ZombieKind[] Defaults() => new[]
    {
        new ZombieKind { name = "Shambler", outfits = new[] { 0, 1, 2, 4 }, sizeVaries = 0.12f, speed = 2f, speedVaries = 0.25f },
        new ZombieKind { name = "Crawler", outfits = new[] { 0, 2, 4 }, health = 60, sizeVaries = 0.08f, speed = 1.3f, damage = 8, boardDamage = 0.5f, staggers = 0.6f },
        new ZombieKind { name = "Runner", outfits = new[] { 3, 7 }, health = 60, size = 0.93f, sizeVaries = 0.05f, speed = 4.5f, speedVaries = 0.08f, damage = 8, boardDamage = 0.4f, windUp = 0.24f, timeBetweenAttacks = 0.9f, staggers = 1.3f },
        new ZombieKind { name = "Bloater", outfits = new[] { 5 }, health = 250, size = 1.14f, sizeVaries = 0.05f, girth = 1.75f, speed = 1.3f, speedVaries = 0.1f, damage = 18, boardDamage = 1.6f, windUp = 0.5f, timeBetweenAttacks = 1.8f, staggers = 0.25f, cash = 40 },
        new ZombieKind { name = "Howler", outfits = new[] { 6 }, health = 120, size = 1.09f, sizeVaries = 0.03f, speed = 2.2f, speedVaries = 0.05f, damage = 8, cash = 15 }
    };
}
