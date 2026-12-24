using Unity.Netcode;
using UnityEngine;

// The countdown before a wave, the siren when it starts, and markers on the gaps they'll
// come through. GasRun adds this by itself. Everyone has their own, so guests see it too.
public class WaveSign : MonoBehaviour
{
    const float MarkersFrom = 30f;      // seconds before the wave

    GasRun run;
    ZombieSpawner spawner;
    AudioSource voice;
    AudioClip siren, tick, clear;
    int wave;
    bool counting;
    int lastTick;
    float startedAt = -10f, clearedAt = -10f;

    void Awake()
    {
        run = GetComponent<GasRun>();
        spawner = FindAnyObjectByType<ZombieSpawner>();
        voice = gameObject.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.spatialBlend = 0f;
        siren = Resources.Load<AudioClip>("Waves/Siren");
        tick = Resources.Load<AudioClip>("Waves/Tick");
        clear = Resources.Load<AudioClip>("Waves/Clear");
    }

    void Update()
    {
        int now = run.IsSpawned && !GasRun.GameOver ? run.Wave : 0;
        bool count = now > 0 && run.WaveCounting;
        if (now > 0 && counting && !count)
        {
            startedAt = Time.time;
            Play(siren, 0.55f, 1f);
        }
        if (count && now > wave && wave > 0)
        {
            clearedAt = Time.time;
            Play(clear, 0.5f, 1f);
        }
        wave = now;
        counting = count;

        // It ticks at the end, and faster over the last three seconds.
        if (!count) return;
        float left = run.SecondsToWave;
        int beat = left > 10f || left <= 0f ? 0 : left > 3f ? 100 + Mathf.CeilToInt(left) : Mathf.CeilToInt(left * 2f);
        if (beat != lastTick && beat > 0) Play(tick, 0.5f, left > 3f ? 1f : 1.25f);
        lastTick = beat;
    }

    void Play(AudioClip clip, float volume, float pitch)
    {
        if (clip == null || CrewRoom.Waiting) return;
        voice.pitch = pitch;
        voice.PlayOneShot(clip, volume);
    }

    void OnGUI()
    {
        if (wave == 0 || JoinMenu.Paused || CrewRoom.Waiting) return;
        NetworkObject body = run.NetworkManager.LocalClient != null ? run.NetworkManager.LocalClient.PlayerObject : null;
        if (body == null) return;

        RetroUI.Begin();
        WavePlan.Wave plan = WavePlan.Number(wave);
        float since = Time.time - startedAt;
        if (counting ? run.SecondsToWave < MarkersFrom : since < 6f) MarkGaps(plan, body);
        if (counting) RetroHud.Countdown(wave, WavePlan.Classic.Length, run.SecondsToWave, plan.warning, Time.time - clearedAt);
        else RetroHud.Wave(wave, WavePlan.Classic.Length, run.WaveLeft, plan.name, since);
    }

    void MarkGaps(WavePlan.Wave plan, NetworkObject body)
    {
        if (spawner == null || !body.TryGetComponent(out PlayerMove move)) return;
        for (int i = 0; i < 4; i++)
        {
            WavePlan.Side side = (WavePlan.Side)i;
            if (!WavePlan.Uses(plan, side)) continue;
            Vector3 place = spawner.PlaceOf(side) + Vector3.up * 1.6f;
            RetroUI.Marker(move.View.WorldToScreenPoint(place), "INCOMING " + Mathf.RoundToInt(Vector3.Distance(body.transform.position, place)) + "m", RetroUI.Red);
        }
    }
}
