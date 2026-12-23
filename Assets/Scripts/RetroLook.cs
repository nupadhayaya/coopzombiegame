using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// The game's look for one map: low resolution, fog, dim light and one strong
// color. It only changes things while you play, and puts them back afterwards.
// Press L to switch it off and on, to compare.
public class RetroLook : MonoBehaviour
{
    [Header("Low resolution")]
    [SerializeField] int linesOnScreen = 360;           // lower is chunkier

    [Header("Fog and sky")]
    [SerializeField] Color skyColor = new Color(0.40f, 0.215f, 0.125f);
    [SerializeField] float fogDensity = 0.05f;          // higher hides more

    [Header("Light")]
    [SerializeField] Color shadowColor = new Color(0.27f, 0.225f, 0.31f);   // what dark places look like
    [SerializeField] Light sun;
    [SerializeField] Color sunColor = new Color(0.62f, 0.48f, 0.75f);
    [SerializeField] float sunStrength = 0.35f;
    [SerializeField] Vector3 sunAngle = new Vector3(28f, -40f, 0f);
    [SerializeField] GameObject lamps;

    UniversalRenderPipelineAsset pipeline;
    bool on;

    // How things were before, so we can put them back.
    float oldScale;
    UpscalingFilterSelection oldFilter;
    AmbientMode oldAmbientMode;
    Color oldAmbient, oldFogColor, oldSunColor;
    float oldFogDensity, oldReflections, oldSunStrength;
    Quaternion oldSunAngle;

    void OnEnable()
    {
        pipeline = UniversalRenderPipeline.asset;
        if (pipeline != null)
        {
            oldScale = pipeline.renderScale;
            oldFilter = pipeline.upscalingFilter;
        }
        oldAmbientMode = RenderSettings.ambientMode;
        oldAmbient = RenderSettings.ambientLight;
        oldReflections = RenderSettings.reflectionIntensity;
        oldFogColor = RenderSettings.fogColor;
        oldFogDensity = RenderSettings.fogDensity;
        if (sun != null)
        {
            oldSunColor = sun.color;
            oldSunStrength = sun.intensity;
            oldSunAngle = sun.transform.rotation;
        }
        on = true;
    }

    void OnDisable()
    {
        TurnOff();
        on = false;
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.L))
        {
            on = !on;
            if (!on) TurnOff();
        }

        // Every frame, so you can drag the values around while you play.
        if (on) TurnOn();
    }

    void TurnOn()
    {
        if (pipeline != null)
        {
            pipeline.renderScale = Mathf.Clamp(linesOnScreen / (float)Mathf.Max(1, Screen.height), 0.1f, 1f);
            pipeline.upscalingFilter = UpscalingFilterSelection.Point;
        }

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = skyColor;
        RenderSettings.fogDensity = fogDensity;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = shadowColor;
        RenderSettings.reflectionIntensity = 0f;

        if (sun != null)
        {
            sun.color = sunColor;
            sun.intensity = sunStrength;
            sun.transform.rotation = Quaternion.Euler(sunAngle);
        }
        if (lamps != null) lamps.SetActive(true);
        SetSky(CameraClearFlags.SolidColor);
    }

    void TurnOff()
    {
        if (pipeline != null)
        {
            pipeline.renderScale = oldScale;
            pipeline.upscalingFilter = oldFilter;
        }

        RenderSettings.fog = false;
        RenderSettings.fogColor = oldFogColor;
        RenderSettings.fogDensity = oldFogDensity;
        RenderSettings.ambientMode = oldAmbientMode;
        RenderSettings.ambientLight = oldAmbient;
        RenderSettings.reflectionIntensity = oldReflections;

        if (sun != null)
        {
            sun.color = oldSunColor;
            sun.intensity = oldSunStrength;
            sun.transform.rotation = oldSunAngle;
        }
        if (lamps != null) lamps.SetActive(false);
        SetSky(CameraClearFlags.Skybox);
    }

    // Fog doesn't cover the sky, so paint the sky the same color.
    void SetSky(CameraClearFlags flags)
    {
        foreach (Camera view in Camera.allCameras)
        {
            view.clearFlags = flags;
            view.backgroundColor = skyColor;
        }
    }
}
