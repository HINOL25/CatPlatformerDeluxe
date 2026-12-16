using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// Dynamiczna kamera kooperacyjna (balans między Celeste a Hollow Knight):
/// - Wspólny ekran z płynnym, niezależnym od FPS wygładzaniem, lekkim wyprzedzeniem w stronę ruchu/celowania
///   (Aim Look-Ahead) oraz komfortowym oddaleniem pozwalającym czytelnie celować z łuku.
/// - Bezszwowy (Zero-Jump) dynamiczny skośny Split-Screen: kamery P1 i P2 startują dokładnie z pozycji
///   i zoomu kamery głównej i płynnie rozsuwają się / zsuwają dzięki parametrowi _splitBlend (0..1),
///   bez żadnego przeskoku ani „szukania graczy"!
/// - Obsługuje strefy blokady kamery (CameraLockZone) oraz mikro wstrząsy (Screen Shake).
///
/// JAK DZIAŁA:
/// - Gdy gracze są w odległości < 'splitStartDistance', główna kamera śledzi ich punkt środkowy + Look-Ahead
///   i płynnie reguluje zoom między 'minOrthoSize' (domyślnie 6.8) a 'maxOrthoSize' (domyślnie 9.5).
/// - Po przekroczeniu 'splitStartDistance' uruchamia się _splitBlend (0 -> 1): obie kamery pomocnicze
///   startują z pozycji i zoomu _mainCam (identyczny obraz na 1. klatce!), po czym płynnie rozsuwają się
///   na połówki ekranu i wygaszają/rozjaśniają linię podziału.
/// - Gdy dystans spadnie poniżej 'splitStopDistance', _splitBlend wraca (1 -> 0): połówki zsuwają się
///   z powrotem do wspólnego kadru i dopiero przy pełnym zgraniu (_splitBlend <= 0.01) przejmuje _mainCam.
///
/// JAK EDYTOWAĆ:
/// - Kadr (Celeste / Hollow Knight): reguluj 'Min Ortho Size' (6.8 = czytelny cały pokój + miejsce na łuk),
///   'Max Ortho Size' (9.5) oraz 'Split Ortho Size' (6.8).
/// - Wyprzedzenie przy celowaniu/biegu: zmień 'Aim Look Ahead Distance' (1.6) i 'Move Look Ahead X' (0.75).
/// - Próg podziału ekranu: dopasuj 'Split Start Distance' (20) i 'Split Stop Distance' (16.5).
/// </summary>
[RequireComponent(typeof(Camera))]
public class CoopSplitScreenCamera : MonoBehaviour
{
    [Header("Śledzeni gracze")]
    [SerializeField] private Transform player1;
    [SerializeField] private Transform player2;

    [Header("Ustawienia wspólnego ekranu (Celeste / Hollow Knight)")]
    [Min(2f)]
    [SerializeField] private float minOrthoSize = 6.8f;

    [Min(3f)]
    [SerializeField] private float maxOrthoSize = 9.5f;

    [Min(1f)]
    [SerializeField] private float zoomPadding = 3.5f;

    [Min(0.5f)]
    [SerializeField] private float positionSmoothSpeed = 8.5f;

    [Min(0.5f)]
    [SerializeField] private float zoomSmoothSpeed = 6f;

    [SerializeField] private Vector2 lookOffset = new Vector2(0f, 0.7f);

    [Header("Wyprzedzenie kadru (Aim & Move Look-Ahead)")]
    [Tooltip("O ile jednostek kamera wysuwa się w kierunku celowania z łuku (ułatwia strzelanie).")]
    [Min(0f)]
    [SerializeField] private float aimLookAheadDistance = 1.6f;

    [Tooltip("Delikatne wysunięcie kamery w stronę biegu postaci.")]
    [Min(0f)]
    [SerializeField] private float moveLookAheadX = 0.75f;

    [Min(1f)]
    [SerializeField] private float lookAheadSmoothSpeed = 5.5f;

    [Header("Dynamiczny skośny Split-Screen (bezszwowe przejście)")]
    [Tooltip("Włącza/wyłącza dynamiczny podział ekranu, gdy gracze oddalą się od siebie.")]
    [SerializeField] private bool enableDynamicSplitScreen = true;

    [Tooltip("Dystans w świecie między graczami uruchamiający Split-Screen.")]
    [Min(2f)]
    [SerializeField] private float splitStartDistance = 20f;

    [Tooltip("Dystans, poniżej którego Split-Screen płynnie łączy się z powrotem we wspólny ekran (histereza).")]
    [Min(1f)]
    [SerializeField] private float splitStopDistance = 16.5f;

    [Min(2f)]
    [SerializeField] private float splitOrthoSize = 6.8f;

    [Tooltip("Szybkość płynnego przejścia między wspólnym ekranem a Split-Screenem (0 -> 1 i 1 -> 0).")]
    [Min(1f)]
    [SerializeField] private float splitTransitionSpeed = 5.5f;

    [Min(0.5f)]
    [SerializeField] private float splitAngleSmoothSpeed = 8f;

    [Range(0f, 0.03f)]
    [SerializeField] private float dividerThickness = 0.0055f;

    [SerializeField] private Color dividerColor = new Color(0.95f, 0.95f, 0.98f, 1f);

    [Range(0.25f, 1f)]
    [SerializeField] private float renderTextureScale = 1f;

    [Tooltip("Referencja do shadera Custom/DynamicSplitScreen (zapobiega usunięciu shadera przy budowaniu gry).")]
    [SerializeField] private Shader splitScreenShader;

    [Header("Stan w trakcie gry (tylko do odczytu)")]
    [SerializeField] private bool isSplitActive;
    [SerializeField] private bool isRoomLocked;

    private Camera _mainCam;
    private int _savedCullingMask;

    private Camera _p1Cam;
    private Camera _p2Cam;
    private RenderTexture _rt1;
    private RenderTexture _rt2;
    private Canvas _splitCanvas;
    private RawImage _splitImage;
    private Material _splitMaterial;

    private PlayerController _p1Controller;
    private PlayerController _p2Controller;
    private PlayerArrowShooter _p1Shooter;
    private PlayerArrowShooter _p2Shooter;

    private Vector2 _currentSplitNormal = Vector2.right;
    private bool _wantSplit;
    private float _splitBlend; // 0 = idealnie złączony wspólny kadr, 1 = pełny Split-Screen
    private Vector2 _smoothedLookAheadP1;
    private Vector2 _smoothedLookAheadP2;

    private int _lastScreenWidth;
    private int _lastScreenHeight;
    private CameraLockZone[] _lockZones;

    // Obsługa mikro wstrząsu kamery (Screen Shake) używana m.in. przy obrażeniach i rozbijaniu kruchych ścian.
    private static CoopSplitScreenCamera _activeInstance;
    private float _shakeTimer;
    private float _shakeDuration;
    private float _shakeIntensity;
    private Vector3 _lastAppliedShakeOffset;

    public static void TriggerShake(float intensity, float duration)
    {
        if (_activeInstance == null || intensity <= 0f || duration <= 0f) return;
        _activeInstance._shakeIntensity = Mathf.Max(_activeInstance._shakeIntensity, intensity);
        _activeInstance._shakeDuration = Mathf.Max(_activeInstance._shakeDuration, duration);
        _activeInstance._shakeTimer = Mathf.Max(_activeInstance._shakeTimer, duration);
    }

    /// <summary>
    /// Natychmiast przeskakuje kamerą na aktualną pozycję graczy (używane m.in. po wczytaniu zapisu gry
    /// na odległym Checkpoincie, aby uniknąć przelotu kamery przez całą mapę).
    /// </summary>
    public static void SnapToPlayersImmediate()
    {
        if (_activeInstance == null) return;
        CoopSplitScreenCamera c = _activeInstance;
        c.ResolvePlayers();
        c._smoothedLookAheadP1 = Vector2.zero;
        c._smoothedLookAheadP2 = Vector2.zero;
        c._wantSplit = false;
        c._splitBlend = 0f;
        if (c.isSplitActive) c.SetSplitRigEnabled(false);

        if (c.player1 != null && c.player2 != null)
        {
            Vector2 mid = ((Vector2)c.player1.position + (Vector2)c.player2.position) * 0.5f + c.lookOffset;
            c.transform.position = new Vector3(mid.x, mid.y, c.transform.position.z);
            if (c._mainCam != null) c._mainCam.orthographicSize = c.minOrthoSize;
        }
        else if (c.player1 != null || c.player2 != null)
        {
            Transform single = c.player1 != null ? c.player1 : c.player2;
            Vector2 pos = (Vector2)single.position + c.lookOffset;
            c.transform.position = new Vector3(pos.x, pos.y, c.transform.position.z);
            if (c._mainCam != null) c._mainCam.orthographicSize = c.minOrthoSize;
        }
    }

    public bool EnableDynamicSplitScreen
    {
        get => enableDynamicSplitScreen;
        set
        {
            enableDynamicSplitScreen = value;
            if (!enableDynamicSplitScreen)
            {
                _wantSplit = false;
                if (isSplitActive)
                {
                    _splitBlend = 0f;
                    SetSplitRigEnabled(false);
                }
            }
        }
    }

    public static CoopSplitScreenCamera ActiveInstance => _activeInstance;
    public bool IsSplitActive => isSplitActive;
    public Camera Player1Camera => _p1Cam;
    public Camera Player2Camera => _p2Cam;
    public float SmoothSplitBlend => isSplitActive ? Mathf.SmoothStep(0f, 1f, _splitBlend) : 0f;

    private void Awake()
    {
        _activeInstance = this;
        _mainCam = GetComponent<Camera>();
        _savedCullingMask = _mainCam.cullingMask;
        ResolvePlayers();
        _lockZones = FindObjectsByType<CameraLockZone>(FindObjectsSortMode.None);
        SetupSplitRig();
        SetSplitRigEnabled(false);

        // Od pierwszej klatki ustawiamy kamerę na graczach (bez startowego przelotu przez całą mapę).
        if (player1 != null && player2 != null)
        {
            Vector2 mid = ((Vector2)player1.position + (Vector2)player2.position) * 0.5f + lookOffset;
            transform.position = new Vector3(mid.x, mid.y, transform.position.z);
            _mainCam.orthographicSize = minOrthoSize;
        }
    }

    private void OnValidate()
    {
        minOrthoSize = Mathf.Max(2f, minOrthoSize);
        maxOrthoSize = Mathf.Max(minOrthoSize, maxOrthoSize);
        splitStopDistance = Mathf.Max(1f, splitStopDistance);
        splitStartDistance = Mathf.Max(splitStopDistance + 0.5f, splitStartDistance);
        splitOrthoSize = Mathf.Max(2f, splitOrthoSize);
        splitTransitionSpeed = Mathf.Max(1f, splitTransitionSpeed);
    }

    private void OnDestroy()
    {
        if (_activeInstance == this) _activeInstance = null;
        ReleaseRenderTextures();
        if (_splitMaterial != null)
        {
            Destroy(_splitMaterial);
        }
    }

    private void LateUpdate()
    {
        // Usuwamy offset wstrząsu z poprzedniej klatki przed obliczeniem normalnej pozycji kamery.
        if (_lastAppliedShakeOffset.sqrMagnitude > 0f)
        {
            transform.position -= _lastAppliedShakeOffset;
            if (_p1Cam != null) _p1Cam.transform.position -= _lastAppliedShakeOffset;
            if (_p2Cam != null) _p2Cam.transform.position -= _lastAppliedShakeOffset;
            _lastAppliedShakeOffset = Vector3.zero;
        }

        if (player1 == null || player2 == null)
        {
            ResolvePlayers();
            if (player1 == null && player2 == null) return;
        }

        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        if (isSplitActive && (Screen.width != _lastScreenWidth || Screen.height != _lastScreenHeight))
        {
            EnsureRenderTextures();
        }

        CameraLockZone activeZone = FindActiveLockZone();
        isRoomLocked = activeZone != null;

        if (isRoomLocked)
        {
            _wantSplit = false;
            if (isSplitActive)
            {
                _splitBlend = 0f;
                SetSplitRigEnabled(false);
            }
            UpdateRoomLockedCamera(activeZone, dt);
            ApplyActiveShake();
            return;
        }

        UpdateLookAhead(dt);

        if (player1 != null && player2 != null)
        {
            Vector2 p1 = (Vector2)player1.position + lookOffset + _smoothedLookAheadP1;
            Vector2 p2 = (Vector2)player2.position + lookOffset + _smoothedLookAheadP2;
            float dist = Vector2.Distance(player1.position, player2.position);

            if (enableDynamicSplitScreen)
            {
                if (!_wantSplit && dist >= splitStartDistance)
                {
                    _wantSplit = true;
                    if (!isSplitActive)
                    {
                        BeginSeamlessSplit(p1, p2);
                    }
                }
                else if (_wantSplit && dist <= splitStopDistance)
                {
                    _wantSplit = false;
                }
            }
            else
            {
                _wantSplit = false;
            }

            if (isSplitActive)
            {
                UpdateSeamlessSplitCameras(p1, p2, dt);
            }
            else
            {
                UpdateSharedCamera(p1, p2, dt);
            }
        }
        else
        {
            Transform single = player1 != null ? player1 : player2;
            _wantSplit = false;
            if (isSplitActive)
            {
                _splitBlend = 0f;
                SetSplitRigEnabled(false);
            }
            float posT = ExpSmooth(positionSmoothSpeed, dt);
            float zoomT = ExpSmooth(zoomSmoothSpeed, dt);
            Vector2 extra = player1 != null ? _smoothedLookAheadP1 : _smoothedLookAheadP2;
            Vector3 targetPos = new Vector3(single.position.x + lookOffset.x + extra.x, single.position.y + lookOffset.y + extra.y, transform.position.z);
            transform.position = Vector3.Lerp(transform.position, targetPos, posT);
            _mainCam.orthographicSize = Mathf.Lerp(_mainCam.orthographicSize, minOrthoSize, zoomT);
        }

        ApplyActiveShake();
    }

    private static float ExpSmooth(float speed, float dt)
    {
        return 1f - Mathf.Exp(-speed * dt);
    }

    private void UpdateLookAhead(float dt)
    {
        float t = ExpSmooth(lookAheadSmoothSpeed, dt);
        _smoothedLookAheadP1 = Vector2.Lerp(_smoothedLookAheadP1, ComputePlayerLookAhead(_p1Controller, _p1Shooter), t);
        _smoothedLookAheadP2 = Vector2.Lerp(_smoothedLookAheadP2, ComputePlayerLookAhead(_p2Controller, _p2Shooter), t);
    }

    private Vector2 ComputePlayerLookAhead(PlayerController pc, PlayerArrowShooter shooter)
    {
        if (shooter != null && shooter.IsAiming && aimLookAheadDistance > 0f)
        {
            return shooter.AimDirection.normalized * aimLookAheadDistance;
        }

        if (pc != null && moveLookAheadX > 0f)
        {
            return new Vector2(pc.FacingDirection.x * moveLookAheadX, 0f);
        }

        return Vector2.zero;
    }

    private void BeginSeamlessSplit(Vector2 p1, Vector2 p2)
    {
        EnsureRenderTextures();

        Vector2 delta = p2 - p1;
        if (delta.sqrMagnitude > 0.001f)
        {
            _currentSplitNormal = delta.normalized;
        }

        // KLUCZ DO BRAKU PRZESKOKU: obie kamery pomocnicze startują DOKŁADNIE w pozycji i zoomie kamery głównej!
        // Dzięki temu w 1. klatce podziału obraz jest piksel w piksel identyczny ze wspólnym ekranem.
        _p1Cam.transform.position = transform.position;
        _p2Cam.transform.position = transform.position;
        _p1Cam.orthographicSize = _mainCam.orthographicSize;
        _p2Cam.orthographicSize = _mainCam.orthographicSize;

        _splitBlend = 0f;
        SetSplitRigEnabled(true);
    }

    private void UpdateSeamlessSplitCameras(Vector2 p1, Vector2 p2, float dt)
    {
        float targetBlend = _wantSplit ? 1f : 0f;
        _splitBlend = Mathf.MoveTowards(_splitBlend, targetBlend, splitTransitionSpeed * dt);

        // SmoothStep daje miękkie przyspieszenie i wyhamowanie podczas rozsuwania i łączenia ekranu.
        float smoothBlend = Mathf.SmoothStep(0f, 1f, _splitBlend);

        Vector2 delta = p2 - p1;
        Vector2 targetNormal = delta.sqrMagnitude > 0.001f ? delta.normalized : Vector2.right;

        float currentAngle = Mathf.Atan2(_currentSplitNormal.y, _currentSplitNormal.x) * Mathf.Rad2Deg;
        float targetAngle = Mathf.Atan2(targetNormal.y, targetNormal.x) * Mathf.Rad2Deg;
        float nextAngle = Mathf.LerpAngle(currentAngle, targetAngle, ExpSmooth(splitAngleSmoothSpeed, dt));
        float rad = nextAngle * Mathf.Deg2Rad;
        _currentSplitNormal = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));

        float aspect = Mathf.Max(0.5f, _mainCam.aspect);
        float sharedSize = ComputeSharedOrthoSize(p1, p2, aspect);
        Vector2 midpoint = (p1 + p2) * 0.5f;

        // Rozmiar zoomu płynnie przechodzi między zoomem wspólnym a splitOrthoSize.
        float activeOrtho = Mathf.Lerp(sharedSize, splitOrthoSize, smoothBlend);
        float zoomT = ExpSmooth(zoomSmoothSpeed, dt);
        float nextOrtho = Mathf.Lerp(_p1Cam.orthographicSize, activeOrtho, zoomT);
        _p1Cam.orthographicSize = nextOrtho;
        _p2Cam.orthographicSize = nextOrtho;

        // Wyliczamy docelowe środki obu połówek ekranu przy pełnym podziale...
        float absX = Mathf.Max(0.001f, Mathf.Abs(_currentSplitNormal.x));
        float absY = Mathf.Max(0.001f, Mathf.Abs(_currentSplitNormal.y));
        float halfEdge = Mathf.Min(aspect / absX, 1f / absY);
        Vector2 halfCenterOffset = _currentSplitNormal * (0.5f * halfEdge * nextOrtho);

        Vector2 fullCam1Pos = p1 + halfCenterOffset;
        Vector2 fullCam2Pos = p2 - halfCenterOffset;

        // ...i mieszamy je przez smoothBlend ze wspólnym punktem środkowym (brak nagłego przeskoku!).
        Vector2 desired1 = Vector2.Lerp(midpoint, fullCam1Pos, smoothBlend);
        Vector2 desired2 = Vector2.Lerp(midpoint, fullCam2Pos, smoothBlend);

        float posT = ExpSmooth(positionSmoothSpeed * 1.15f, dt);
        _p1Cam.transform.position = Vector3.Lerp(_p1Cam.transform.position, new Vector3(desired1.x, desired1.y, transform.position.z), posT);
        _p2Cam.transform.position = Vector3.Lerp(_p2Cam.transform.position, new Vector3(desired2.x, desired2.y, transform.position.z), posT);

        // Główna kamera podąża dokładnie za środkiem, aby AudioListener i moment złączenia były idealnie zsynchronizowane.
        Vector3 midPos = new Vector3(midpoint.x, midpoint.y, transform.position.z);
        transform.position = Vector3.Lerp(transform.position, midPos, posT);
        _mainCam.orthographicSize = nextOrtho;

        if (_splitMaterial != null)
        {
            _splitMaterial.SetVector("_SplitNormal", new Vector4(_currentSplitNormal.x, _currentSplitNormal.y, 0f, 0f));
            _splitMaterial.SetFloat("_Aspect", aspect);
            _splitMaterial.SetFloat("_LineThickness", dividerThickness * smoothBlend);
            _splitMaterial.SetColor("_LineColor", dividerColor);
        }

        // Gdy ekran płynnie się połączył (_splitBlend == 0), bezszwowo oddajemy renderowanie głównej kamerze.
        if (!_wantSplit && _splitBlend <= 0.001f)
        {
            Vector3 avgPos = (_p1Cam.transform.position + _p2Cam.transform.position) * 0.5f;
            transform.position = new Vector3(avgPos.x, avgPos.y, transform.position.z);
            _mainCam.orthographicSize = _p1Cam.orthographicSize;
            SetSplitRigEnabled(false);
        }
    }

    private void ApplyActiveShake()
    {
        if (_shakeTimer <= 0f)
        {
            _shakeIntensity = 0f;
            return;
        }

        _shakeTimer -= Time.unscaledDeltaTime;
        float progress = _shakeDuration > 0f ? Mathf.Clamp01(_shakeTimer / _shakeDuration) : 0f;
        float currentMag = _shakeIntensity * progress;
        Vector2 rand = Random.insideUnitCircle * currentMag;
        _lastAppliedShakeOffset = new Vector3(rand.x, rand.y, 0f);

        transform.position += _lastAppliedShakeOffset;
        if (isSplitActive)
        {
            if (_p1Cam != null) _p1Cam.transform.position += _lastAppliedShakeOffset;
            if (_p2Cam != null) _p2Cam.transform.position += _lastAppliedShakeOffset;
        }
    }

    private void ResolvePlayers()
    {
        if (player1 == null || player2 == null)
        {
            PlayerController[] all = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null) continue;
                if (player1 == null && all[i].PlayerNumber == 1) player1 = all[i].transform;
                else if (player2 == null && all[i].PlayerNumber == 2) player2 = all[i].transform;
            }
        }

        if (player1 != null)
        {
            _p1Controller = player1.GetComponent<PlayerController>();
            _p1Shooter = player1.GetComponent<PlayerArrowShooter>();
        }
        if (player2 != null)
        {
            _p2Controller = player2.GetComponent<PlayerController>();
            _p2Shooter = player2.GetComponent<PlayerArrowShooter>();
        }
    }

    private CameraLockZone FindActiveLockZone()
    {
        if (_lockZones == null || _lockZones.Length == 0)
        {
            return null;
        }

        int totalPlayers = (player1 != null ? 1 : 0) + (player2 != null ? 1 : 0);
        for (int i = 0; i < _lockZones.Length; i++)
        {
            if (_lockZones[i] != null && _lockZones[i].ShouldLock(totalPlayers))
            {
                return _lockZones[i];
            }
        }

        return null;
    }

    private void UpdateRoomLockedCamera(CameraLockZone zone, float dt)
    {
        Vector3 targetPos = new Vector3(zone.WorldCenter.x, zone.WorldCenter.y, transform.position.z);
        transform.position = Vector3.Lerp(transform.position, targetPos, ExpSmooth(positionSmoothSpeed, dt));
        _mainCam.orthographicSize = Mathf.Lerp(_mainCam.orthographicSize, zone.LockedOrthoSize, ExpSmooth(zoomSmoothSpeed, dt));
    }

    private float ComputeSharedOrthoSize(Vector2 p1, Vector2 p2, float aspect)
    {
        float dx = Mathf.Abs(p1.x - p2.x) * 0.5f + zoomPadding;
        float dy = Mathf.Abs(p1.y - p2.y) * 0.5f + zoomPadding;
        float requiredSize = Mathf.Max(dy, dx / aspect);
        return Mathf.Clamp(requiredSize, minOrthoSize, maxOrthoSize);
    }

    private void UpdateSharedCamera(Vector2 p1, Vector2 p2, float dt)
    {
        Vector2 midpoint = (p1 + p2) * 0.5f;
        Vector3 targetPos = new Vector3(midpoint.x, midpoint.y, transform.position.z);
        transform.position = Vector3.Lerp(transform.position, targetPos, ExpSmooth(positionSmoothSpeed, dt));

        float aspect = Mathf.Max(0.5f, _mainCam.aspect);
        float targetSize = ComputeSharedOrthoSize(p1, p2, aspect);
        _mainCam.orthographicSize = Mathf.Lerp(_mainCam.orthographicSize, targetSize, ExpSmooth(zoomSmoothSpeed, dt));
    }

    private void SetupSplitRig()
    {
        _p1Cam = CreatePlayerCamera("SplitCamera_P1");
        _p2Cam = CreatePlayerCamera("SplitCamera_P2");

        GameObject canvasObj = new GameObject("SplitScreenCanvas");
        canvasObj.transform.SetParent(transform, false);
        _splitCanvas = canvasObj.AddComponent<Canvas>();
        _splitCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _splitCanvas.sortingOrder = -10;

        GameObject imgObj = new GameObject("SplitScreenView");
        imgObj.transform.SetParent(canvasObj.transform, false);
        RectTransform rt = imgObj.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        _splitImage = imgObj.AddComponent<RawImage>();
        _splitImage.raycastTarget = false;

        Shader resolvedShader = splitScreenShader != null ? splitScreenShader : Shader.Find("Custom/DynamicSplitScreen");
        if (resolvedShader != null)
        {
            _splitMaterial = new Material(resolvedShader);
            _splitImage.material = _splitMaterial;
        }
        else
        {
            Debug.LogWarning("[CoopSplitScreenCamera] Nie znaleziono shadera 'Custom/DynamicSplitScreen'. Przypisz go w Inspektorze.");
        }

        EnsureRenderTextures();
    }

    private Camera CreatePlayerCamera(string camName)
    {
        GameObject camObj = new GameObject(camName);
        camObj.transform.SetParent(transform, false);
        Camera cam = camObj.AddComponent<Camera>();
        cam.CopyFrom(_mainCam);
        cam.cullingMask = _savedCullingMask;
        cam.depth = _mainCam.depth - 1;
        cam.orthographic = true;
        cam.orthographicSize = splitOrthoSize;

        var uacd = camObj.GetComponent<UniversalAdditionalCameraData>();
        if (uacd == null)
        {
            uacd = camObj.AddComponent<UniversalAdditionalCameraData>();
        }
        uacd.renderType = CameraRenderType.Base;
        uacd.renderPostProcessing = true;
        return cam;
    }

    private void EnsureRenderTextures()
    {
        int w = Mathf.Max(64, Mathf.RoundToInt(Screen.width * renderTextureScale));
        int h = Mathf.Max(64, Mathf.RoundToInt(Screen.height * renderTextureScale));

        if (_rt1 != null && _rt1.width == w && _rt1.height == h)
        {
            return;
        }

        ReleaseRenderTextures();

        RenderTextureFormat rtFormat = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.DefaultHDR)
            ? RenderTextureFormat.DefaultHDR
            : RenderTextureFormat.ARGB32;
        _rt1 = new RenderTexture(w, h, 16, rtFormat) { name = "SplitRT_P1" };
        _rt2 = new RenderTexture(w, h, 16, rtFormat) { name = "SplitRT_P2" };
        _rt1.Create();
        _rt2.Create();

        _lastScreenWidth = Screen.width;
        _lastScreenHeight = Screen.height;

        if (_p1Cam != null) _p1Cam.targetTexture = _rt1;
        if (_p2Cam != null) _p2Cam.targetTexture = _rt2;

        if (_splitMaterial != null)
        {
            _splitMaterial.SetTexture("_Tex1", _rt1);
            _splitMaterial.SetTexture("_Tex2", _rt2);
        }
    }

    private void ReleaseRenderTextures()
    {
        if (_p1Cam != null) _p1Cam.targetTexture = null;
        if (_p2Cam != null) _p2Cam.targetTexture = null;

        if (_rt1 != null)
        {
            _rt1.Release();
            Destroy(_rt1);
            _rt1 = null;
        }

        if (_rt2 != null)
        {
            _rt2.Release();
            Destroy(_rt2);
            _rt2 = null;
        }
    }

    private void SetSplitRigEnabled(bool active)
    {
        isSplitActive = active;
        _mainCam.cullingMask = active ? 0 : _savedCullingMask;

        if (_p1Cam != null) _p1Cam.gameObject.SetActive(active);
        if (_p2Cam != null) _p2Cam.gameObject.SetActive(active);
        if (_splitCanvas != null) _splitCanvas.gameObject.SetActive(active);
    }
}
