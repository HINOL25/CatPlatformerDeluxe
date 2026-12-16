using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Globalny kontroler Post-Processingu URP 2D (delikatny Bloom + kinowa Winieta + subtelny nastrój koloru).
/// Reaguje płynnie na strefy LightingZone2D (np. lekki blask w słonecznym Hubie, głębsza winieta w ciemnej jaskini
/// i delikatnie szkarłatna winieta na Arenie Bossa!).
///
/// JAK DZIAŁA:
/// - W Awake() tworzy (lub odnajduje) globalny URP Volume z profilem zawierającym Bloom, Vignette i ColorAdjustments.
/// - Włącza Post-Processing na głównej kamerze (UniversalAdditionalCameraData.renderPostProcessing = true).
/// - W Update() płynnie interpoluje intensywność i barwę winiety na podstawie LightingZone2D.ActiveDominantZone.
///
/// JAK EDYTOWAĆ:
/// - Dostosuj 'Bloom Threshold' (1.02 = świecą tylko najjaśniejsze światła HDR: pochodnie, kapliczki, FireArrow, żar)
///   oraz 'Bloom Intensity' (0.42 = delikatna, czytelna poświata bez rozmywania pixel artu).
/// - Zmień 'Default Vignette Intensity' (0.15) lub wyłącz efekty flagami 'Enable Bloom' / 'Enable Vignette'.
/// </summary>
public class AtmospherePostProcessController : MonoBehaviour
{
    [Header("Delikatny URP Bloom (poświata świateł i efektów)")]
    [SerializeField] private bool enableBloom = true;
    [Range(0.5f, 2f)]
    [SerializeField] private float bloomThreshold = 1.02f;
    [Range(0f, 1.5f)]
    [SerializeField] private float bloomIntensity = 0.42f;
    [Range(0.1f, 0.95f)]
    [SerializeField] private float bloomScatter = 0.62f;

    [Header("Kinowa Winieta (płynnie dopasowana do strefy)")]
    [SerializeField] private bool enableVignette = true;
    [Range(0f, 0.6f)]
    [SerializeField] private float defaultVignetteIntensity = 0.15f;
    [SerializeField] private Color defaultVignetteColor = new Color(0.03f, 0.04f, 0.08f, 1f);
    [Range(0.1f, 1f)]
    [SerializeField] private float vignetteSmoothness = 0.42f;

    [Header("Subtelna gradacja koloru")]
    [SerializeField] private float transitionSpeed = 3.0f;

    private static AtmospherePostProcessController _instance;

    private Volume _volume;
    private VolumeProfile _runtimeProfile;
    private Bloom _bloom;
    private Vignette _vignette;
    private ColorAdjustments _colorAdj;

    private void Awake()
    {
        _instance = this;
        EnsureCameraPostProcessing();
        BuildGlobalVolume();
    }

    private void OnDestroy()
    {
        if (_instance == this) _instance = null;
        if (_runtimeProfile != null)
        {
            Destroy(_runtimeProfile);
            _runtimeProfile = null;
        }
    }

    /// <summary>
    /// Natychmiast aplikuje winietę i filtr koloru dla aktualnie renderowanej kamery (P1 lub P2 w Split-Screenie!).
    /// Wywoływane przez LightingZone2D w RenderPipelineManager.beginCameraRendering tuż przed ewaluacją URP Volume.
    /// </summary>
    public static void ApplyCameraMood(float vignetteIntensity, Color vignetteColor, Color moodColorFilter)
    {
        if (_instance == null) return;

        if (_instance._vignette != null)
        {
            _instance._vignette.active = _instance.enableVignette;
            _instance._vignette.intensity.value = vignetteIntensity;
            _instance._vignette.color.value = vignetteColor;
        }

        if (_instance._colorAdj != null)
        {
            _instance._colorAdj.colorFilter.value = moodColorFilter;
        }
    }

    private void Update()
    {
        if (_vignette == null) return;

        if (_bloom != null)
        {
            _bloom.active = enableBloom;
            _bloom.threshold.value = bloomThreshold;
            _bloom.intensity.value = bloomIntensity;
            _bloom.scatter.value = bloomScatter;
        }

        // Gdy na scenie działają strefy LightingZone2D, to one dostarczają wygładzony stan wspólny
        // (oraz niezależny stan P1 / P2 per kamera w Split-Screenie przez ApplyCameraMood).
        if (LightingZone2D.HasActiveLightingStates)
        {
            var shared = LightingZone2D.CurrentSharedState;
            ApplyCameraMood(shared.vignetteIntensity, shared.vignetteColor, shared.moodColorFilter);
            return;
        }

        float t = 1f - Mathf.Exp(-transitionSpeed * Time.deltaTime);
        _vignette.active = enableVignette;
        _vignette.intensity.value = Mathf.Lerp(_vignette.intensity.value, defaultVignetteIntensity, t);
        _vignette.color.value = Color.Lerp(_vignette.color.value, defaultVignetteColor, t);

        if (_colorAdj != null)
        {
            _colorAdj.colorFilter.value = Color.Lerp(_colorAdj.colorFilter.value, Color.white, t);
        }
    }

    private void EnsureCameraPostProcessing()
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        UniversalAdditionalCameraData uacd = cam.GetComponent<UniversalAdditionalCameraData>();
        if (uacd == null) uacd = cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
        uacd.renderPostProcessing = true;
    }

    private void BuildGlobalVolume()
    {
        _volume = GetComponent<Volume>();
        if (_volume == null) _volume = gameObject.AddComponent<Volume>();
        _volume.isGlobal = true;
        _volume.priority = 10f;

        _runtimeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
        _runtimeProfile.name = "CatPlatformer_AtmosphereProfile";

        _bloom = _runtimeProfile.Add<Bloom>(true);
        _bloom.active = enableBloom;
        _bloom.threshold.Override(bloomThreshold);
        _bloom.intensity.Override(bloomIntensity);
        _bloom.scatter.Override(bloomScatter);

        _vignette = _runtimeProfile.Add<Vignette>(true);
        _vignette.active = enableVignette;
        _vignette.intensity.Override(defaultVignetteIntensity);
        _vignette.color.Override(defaultVignetteColor);
        _vignette.smoothness.Override(vignetteSmoothness);

        _colorAdj = _runtimeProfile.Add<ColorAdjustments>(true);
        _colorAdj.active = true;
        _colorAdj.colorFilter.Override(Color.white);
        _colorAdj.contrast.Override(6f);
        _colorAdj.saturation.Override(5f);

        _volume.profile = _runtimeProfile;
    }
}
