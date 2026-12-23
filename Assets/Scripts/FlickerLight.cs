using UnityEngine;

// A bulb with bad wiring: it trembles a little, and now and then it cuts out.
[RequireComponent(typeof(Light))]
public class FlickerLight : MonoBehaviour
{
    [SerializeField, Range(0f, 1f)] float tremble = 0.18f;
    [SerializeField] float secondsBetweenCuts = 9f;
    [SerializeField] float longestCut = 0.7f;

    Light lamp;
    float normal;
    float seed;
    float nextCutAt;
    float cutEndsAt;

    void Awake()
    {
        lamp = GetComponent<Light>();
        normal = lamp.intensity;
        seed = Random.value * 100f;
    }

    void OnEnable() => nextCutAt = Time.time + Random.Range(0.3f, 1.5f) * secondsBetweenCuts;

    void OnDisable()
    {
        if (lamp != null) lamp.intensity = normal;
    }

    void Update()
    {
        if (Time.time >= nextCutAt)
        {
            cutEndsAt = Time.time + Random.Range(0.1f, longestCut);
            nextCutAt = cutEndsAt + Random.Range(0.3f, 1.5f) * secondsBetweenCuts;
        }

        float strength = 1f - tremble * Mathf.PerlinNoise(seed, Time.time * 7f);
        if (Time.time < cutEndsAt) strength = Mathf.PerlinNoise(seed + 50f, Time.time * 24f) > 0.55f ? 0.7f : 0.06f;
        lamp.intensity = normal * strength;
    }
}
