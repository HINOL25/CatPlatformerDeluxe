using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Strefa oświetlenia 2D (LightingZone2D) płynnie zmieniająca klimat pokoju (Global Light 2D: kolor i jasność)
/// oraz automatycznie włączająca/wyłączająca osobiste światło kotów (PlayerLightAura) w ciemnych lokacjach!
///
/// JAK DZIAŁA:
/// - Umieść jako trigger (BoxCollider2D, isTrigger = true) nad całym pokojem lub ciemną jaskinią.
/// - Gdy dowolny gracz wejdzie w strefę, strefa rejestruje jego PlayerLightAura (każdy kot reaguje indywidualnie!)
///   oraz przekazuje docelową jasność/barwę do współdzielonego kontrolera Global Light 2D.
/// - Gdy gracze grają na wspólnym ekranie, Global Light 2D płynnie dopasowuje się do dominującej strefy.
/// - W trybie Split-Screen (CoopSplitScreenCamera.IsSplitActive) KAŻDA kamera (P1 i P2) otrzymuje WŁASNE,
///   niezależne oświetlenie Global Light 2D oraz winietę/filtr Post-Processingu (przez RenderPipelineManager.beginCameraRendering) —
///   dzięki czemu gracz w słonecznym pokoju ma w pełni normalny, jasny widok nawet gdy partner siedzi w ciemnej jaskini!
///
/// JAK EDYTOWAĆ:
/// - Dostosuj 'Ambient Color' i 'Ambient Intensity' (np. 1.0 = słoneczny dziedziniec, 0.45 = półmrok kapliczki,
///   0.10 = ciemna jaskinia, 0.25 z fioletem = mroczna arena bossa).
/// - Ustaw 'Player Light Mode' na ForceOn w ciemnych pokojach, ForceOff w słonecznych lub KeepDefault.
/// - Zwiększ 'Priority' dla małych, zagnieżdżonych stref (np. ukrytej jaskini) wewnątrz większych stref.
/// </summary>
[RequireComponent(typeof(BoxCollider2D))]
public class LightingZone2D : MonoBehaviour
{
    public enum PlayerLightBehavior
    {
        KeepDefault,
        ForceOn,
        ForceOff
    }

    public struct ResolvedLightingState
    {
        public Color ambientColor;
        public float ambientIntensity;
        public float vignetteIntensity;
        public Color vignetteColor;
        public Color moodColorFilter;

        public static ResolvedLightingState Lerp(ResolvedLightingState a, ResolvedLightingState b, float t)
        {
            return new ResolvedLightingState
            {
                ambientColor = Color.Lerp(a.ambientColor, b.ambientColor, t),
                ambientIntensity = Mathf.Lerp(a.ambientIntensity, b.ambientIntensity, t),
                vignetteIntensity = Mathf.Lerp(a.vignetteIntensity, b.vignetteIntensity, t),
                vignetteColor = Color.Lerp(a.vignetteColor, b.vignetteColor, t),
                moodColorFilter = Color.Lerp(a.moodColorFilter, b.moodColorFilter, t)
            };
        }
    }

    private static readonly List<LightingZone2D> AllZones = new List<LightingZone2D>();
    private static Light2D _cachedGlobalLight;
    private static Color _defaultGlobalColor = Color.white;
    private static float _defaultGlobalIntensity = 0.96f;
    private static bool _hasDefaultGlobal;
    private static int _lastGlobalUpdateFrame = -1;
    private static bool _renderCallbackRegistered;

    private static ResolvedLightingState _sharedState;
    private static ResolvedLightingState _p1State;
    private static ResolvedLightingState _p2State;
    private static bool _statesInitialized;

    /// <summary>
    /// Aktualnie dominująca strefa oświetlenia dla wspólnego ekranu.
    /// </summary>
    public static LightingZone2D ActiveDominantZone { get; private set; }
    public static bool HasActiveLightingStates => _statesInitialized && AllZones.Count > 0;
    public static ResolvedLightingState CurrentSharedState => _sharedState;

    [Header("Klimat pokoju (Global Light 2D)")]
    [SerializeField] private Color ambientColor = new Color(0.95f, 0.97f, 1.0f, 1f);

    [Range(0f, 1.5f)]
    [SerializeField] private float ambientIntensity = 1.0f;

    [Tooltip("Szybkość płynnego przejścia jasności i koloru przy zmianie pokoju.")]
    [Min(0.2f)]
    [SerializeField] private float transitionSpeed = 3.2f;

    [Tooltip("Wyższy priorytet wygrywa, gdy strefy na siebie nachodzą lub gdy gracze są w różnych strefach.")]
    [SerializeField] private int priority = 0;

    [Header("Światło osobiste kotów (PlayerLightAura)")]
    [Tooltip("ForceOn = włącz aurę kotów w tej strefie; ForceOff = wyłącz (np. w dzień); KeepDefault = zostaw ustawienie z Inspektora kota.")]
    [SerializeField] private PlayerLightBehavior playerLightMode = PlayerLightBehavior.KeepDefault;

    [Tooltip("Mnożnik zasięgu światła kotów w tej strefie (np. 1.2 w głębokiej ciemności).")]
    [Range(0.4f, 2.5f)]
    [SerializeField] private float playerLightRadiusMultiplier = 1f;

    [Header("Winieta i Nastrój Post-Processingu (AtmospherePostProcessController)")]
    [Range(0f, 0.6f)]
    [SerializeField] private float vignetteIntensity = 0.16f;

    [SerializeField] private Color vignetteColor = new Color(0.03f, 0.04f, 0.08f, 1f);

    [SerializeField] private Color moodColorFilter = Color.white;

    private readonly HashSet<PlayerController> _playersInside = new HashSet<PlayerController>();
    private BoxCollider2D _box;

    public Color AmbientColor => ambientColor;
    public float AmbientIntensity => ambientIntensity;
    public float TransitionSpeed => transitionSpeed;
    public int Priority => priority;
    public PlayerLightBehavior PlayerLightMode => playerLightMode;
    public float PlayerLightRadiusMultiplier => playerLightRadiusMultiplier;
    public float VignetteIntensity => vignetteIntensity;
    public Color VignetteColor => vignetteColor;
    public Color MoodColorFilter => moodColorFilter;
    public int PlayersInsideCount => _playersInside.Count;

    private void Reset()
    {
        _box = GetComponent<BoxCollider2D>();
        if (_box != null) _box.isTrigger = true;
    }

    private void Awake()
    {
        _box = GetComponent<BoxCollider2D>();
        if (_box != null) _box.isTrigger = true;
        EnsureGlobalLightCached();
    }

    private void OnEnable()
    {
        if (!AllZones.Contains(this)) AllZones.Add(this);
        Checkpoint.OnAllPlayersRespawnedAtCheckpoint += RefreshPlayersInside;
        EnsureRenderCallbackRegistered();
    }

    private void Start()
    {
        RefreshPlayersInside();
    }

    private void OnDisable()
    {
        AllZones.Remove(this);
        Checkpoint.OnAllPlayersRespawnedAtCheckpoint -= RefreshPlayersInside;
        ClearAllPlayers();

        if (AllZones.Count == 0 && _renderCallbackRegistered)
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            _renderCallbackRegistered = false;
            _statesInitialized = false;
            _cachedGlobalLight = null;
            _hasDefaultGlobal = false;
        }
    }

    private static void EnsureRenderCallbackRegistered()
    {
        if (_renderCallbackRegistered) return;
        _renderCallbackRegistered = true;
        RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
    }

    /// <summary>
    /// Tuż przed wyrenderowaniem każdej kamery (P1 / P2 w Split-Screenie lub MainCam) nakłada
    /// WŁAŚCIWE dla tej kamery oświetlenie Global Light 2D i nastrój Post-Processingu!
    /// Dzięki temu gracz w normalnej, jasnej lokacji NIGDY nie ma przyciemnionego ekranu, gdy partner wejdzie do ciemnej jaskini!
    /// </summary>
    private static void OnBeginCameraRendering(ScriptableRenderContext context, Camera cam)
    {
        if (!Application.isPlaying || cam == null || !_statesInitialized) return;
        EnsureGlobalLightCached();
        if (_cachedGlobalLight == null) return;

        ResolvedLightingState stateToApply = _sharedState;
        CoopSplitScreenCamera splitCam = CoopSplitScreenCamera.ActiveInstance;

        if (cam.cameraType == CameraType.SceneView)
        {
            stateToApply = MakeDefaultState();
        }
        else if (splitCam != null && splitCam.IsSplitActive)
        {
            float blend = splitCam.SmoothSplitBlend;
            if (cam == splitCam.Player1Camera)
            {
                stateToApply = ResolvedLightingState.Lerp(_sharedState, _p1State, blend);
            }
            else if (cam == splitCam.Player2Camera)
            {
                stateToApply = ResolvedLightingState.Lerp(_sharedState, _p2State, blend);
            }
        }

        _cachedGlobalLight.color = stateToApply.ambientColor;
        _cachedGlobalLight.intensity = stateToApply.ambientIntensity;
        AtmospherePostProcessController.ApplyCameraMood(
            stateToApply.vignetteIntensity,
            stateToApply.vignetteColor,
            stateToApply.moodColorFilter);
    }

    private void Update()
    {
        // Aktualizujemy Global Light 2D dokładnie raz na klatkę (wspólnie dla wszystkich stref na scenie).
        if (Time.frameCount != _lastGlobalUpdateFrame)
        {
            _lastGlobalUpdateFrame = Time.frameCount;
            UpdateGlobalLight(Time.deltaTime);
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other == null) return;
        PlayerController pc = other.GetComponentInParent<PlayerController>();
        if (pc != null && _playersInside.Add(pc))
        {
            PlayerLightAura aura = pc.GetComponent<PlayerLightAura>();
            if (aura != null) aura.RegisterZone(this);
        }
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (other == null) return;
        PlayerController pc = other.GetComponentInParent<PlayerController>();
        if (pc != null && _playersInside.Remove(pc))
        {
            PlayerLightAura aura = pc.GetComponent<PlayerLightAura>();
            if (aura != null) aura.UnregisterZone(this);
        }
    }

    private void RefreshPlayersInside()
    {
        ClearAllPlayers();
        if (_box == null) return;

        PlayerController[] all = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && _box.OverlapPoint(all[i].transform.position))
            {
                _playersInside.Add(all[i]);
                PlayerLightAura aura = all[i].GetComponent<PlayerLightAura>();
                if (aura != null) aura.RegisterZone(this);
            }
        }
    }

    private void ClearAllPlayers()
    {
        foreach (PlayerController pc in _playersInside)
        {
            if (pc != null && pc.TryGetComponent(out PlayerLightAura aura))
            {
                aura.UnregisterZone(this);
            }
        }
        _playersInside.Clear();
    }

    private static void EnsureGlobalLightCached()
    {
        if (_cachedGlobalLight != null) return;

        Light2D[] lights = FindObjectsByType<Light2D>(FindObjectsSortMode.None);
        for (int i = 0; i < lights.Length; i++)
        {
            if (lights[i] != null && lights[i].lightType == Light2D.LightType.Global)
            {
                _cachedGlobalLight = lights[i];
                if (!_hasDefaultGlobal)
                {
                    _defaultGlobalColor = _cachedGlobalLight.color;
                    _defaultGlobalIntensity = _cachedGlobalLight.intensity;
                    _hasDefaultGlobal = true;
                }
                return;
            }
        }
    }

    private static ResolvedLightingState MakeDefaultState()
    {
        return new ResolvedLightingState
        {
            ambientColor = _defaultGlobalColor,
            ambientIntensity = _defaultGlobalIntensity,
            vignetteIntensity = 0.15f,
            vignetteColor = new Color(0.03f, 0.04f, 0.08f, 1f),
            moodColorFilter = Color.white
        };
    }

    private static ResolvedLightingState MakeStateFromZone(LightingZone2D z)
    {
        if (z == null) return MakeDefaultState();
        return new ResolvedLightingState
        {
            ambientColor = z.ambientColor,
            ambientIntensity = z.ambientIntensity,
            vignetteIntensity = z.vignetteIntensity,
            vignetteColor = z.vignetteColor,
            moodColorFilter = z.moodColorFilter
        };
    }

    private static LightingZone2D FindBestZoneForPlayer(int playerNumber)
    {
        LightingZone2D chosen = null;
        for (int i = 0; i < AllZones.Count; i++)
        {
            LightingZone2D z = AllZones[i];
            if (z == null || z._playersInside.Count == 0) continue;

            bool containsTarget = false;
            foreach (PlayerController pc in z._playersInside)
            {
                if (pc != null && pc.PlayerNumber == playerNumber)
                {
                    containsTarget = true;
                    break;
                }
            }
            if (!containsTarget) continue;

            if (chosen == null ||
                z.priority > chosen.priority ||
                (z.priority == chosen.priority && z.ambientIntensity < chosen.ambientIntensity))
            {
                chosen = z;
            }
        }
        return chosen;
    }

    private static void UpdateGlobalLight(float dt)
    {
        EnsureGlobalLightCached();
        if (_cachedGlobalLight == null) return;

        if (!_statesInitialized)
        {
            ResolvedLightingState def = MakeDefaultState();
            _sharedState = def;
            _p1State = def;
            _p2State = def;
            _statesInitialized = true;
        }

        // 1. Strefa wspólnego ekranu (używana gdy gracze są razem na jednej kamerze)
        LightingZone2D sharedChosen = null;
        for (int i = 0; i < AllZones.Count; i++)
        {
            LightingZone2D z = AllZones[i];
            if (z == null || z._playersInside.Count == 0) continue;

            if (sharedChosen == null ||
                z.priority > sharedChosen.priority ||
                (z.priority == sharedChosen.priority && z.ambientIntensity < sharedChosen.ambientIntensity))
            {
                sharedChosen = z;
            }
        }
        ActiveDominantZone = sharedChosen;

        // 2. Niezależne strefy dla Gracza 1 (Kuro) i Gracza 2 (Shiro) pod Split-Screen!
        LightingZone2D p1Zone = FindBestZoneForPlayer(1);
        LightingZone2D p2Zone = FindBestZoneForPlayer(2);

        float sharedSpeed = sharedChosen != null ? sharedChosen.transitionSpeed : 3.2f;
        float p1Speed = p1Zone != null ? p1Zone.transitionSpeed : 3.2f;
        float p2Speed = p2Zone != null ? p2Zone.transitionSpeed : 3.2f;

        _sharedState = ResolvedLightingState.Lerp(_sharedState, MakeStateFromZone(sharedChosen), 1f - Mathf.Exp(-sharedSpeed * dt));
        _p1State = ResolvedLightingState.Lerp(_p1State, MakeStateFromZone(p1Zone), 1f - Mathf.Exp(-p1Speed * dt));
        _p2State = ResolvedLightingState.Lerp(_p2State, MakeStateFromZone(p2Zone), 1f - Mathf.Exp(-p2Speed * dt));

        // Ustawiamy stan bazowy dla wspólnej kamery (w Split-Screenie OnBeginCameraRendering nadpisze go per kamera P1 / P2!).
        _cachedGlobalLight.color = _sharedState.ambientColor;
        _cachedGlobalLight.intensity = _sharedState.ambientIntensity;
    }

    private void OnDrawGizmos()
    {
        BoxCollider2D b = _box != null ? _box : GetComponent<BoxCollider2D>();
        if (b == null) return;

        Color gizmoCol = ambientColor;
        gizmoCol.a = 0.12f;
        Gizmos.color = gizmoCol;
        Gizmos.DrawCube(b.bounds.center, b.bounds.size);

        gizmoCol.a = 0.65f;
        Gizmos.color = gizmoCol;
        Gizmos.DrawWireCube(b.bounds.center, b.bounds.size);
    }
}
