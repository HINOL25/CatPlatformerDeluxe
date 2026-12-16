using UnityEngine;

/// <summary>
/// Subtelny system dynamicznej widoczności linii wzroku (2D Line-of-Sight Visibility Veil) dla kooperacji 2 graczy.
/// Przyciemnia elementy, które NIE znajdują się w bezpośrednim zasięgu wzroku chociaż jednego z graczy
/// (np. wnętrze pokoju obok za ścianą lub za zamkniętymi drzwiami), zachowując w 100% czytelny obraz w polach widzenia Kuro i Shiro!
/// Działa w pełni poprawnie zarówno na wspólnym ekranie, jak i w dynamicznym Split-Screenie.
///
/// JAK DZIAŁA:
/// 1. Co klatkę wykonuje 360-stopniowy skan promieniowy (domyślnie 256 promieni na gracza, 0 alokacji GC)
///    z pozycji oczu P1 i P2, zatrzymując się wyłącznie na solidnych ścianach (GroundTilemap, zamknięte VerticalDoor,
///    BreakableWall, NeutralWall, StickySurface) i pomijając platformy jednostronne (OneWayPlatform),
///    bloki fazowe (PlayerPhaseBlock), strzały, postacie i przeciwników.
/// 2. Wygładza czasowo odległości promieni ('distanceSmoothSpeed'), dzięki czemu otwarcie drzwi lub wyjście zza rogu
///    płynnie odsłania sąsiedni pokój.
/// 3. Zapisuje wyniki do miniaturowej tekstury polarnej 256x2 (16-bit RG) i przekazuje do shadera 'Custom/DynamicVisibility2D',
///    który łączy widoczność obu graczy (max(visP1, visP2)) i nakłada subtelne przyciemnienie z miękkim półcieniem (penumbra)
///    na wszystko, co znajduje się za nieprzezroczystymi ścianami.
///
/// JAK EDYTOWAĆ:
/// - Siła przyciemnienia za ścianami: dostosuj Alpha w 'Occlusion Color' (np. 0.45 = bardzo delikatne, 0.65 = wyraźniejsze).
/// - Widoczność frontowej grubości ścian: zwiększ/zmniejsz 'Wall Peek Margin' (domyślnie 0.95 — cała widziana ściana zostaje jasna).
/// - Miękkość przejścia cienia: reguluj 'Edge Softness' (1.65) i 'Penumbra Bins' (1.8).
/// - Wydajność/precyzja: zmień 'Ray Count' (180..360; domyślnie 256 zajmuje < 0.2 ms na klatkę).
/// - Aby podejrzeć efekt w oknie Scene Edytora bez uruchamiania gry, zaznacz 'Preview In Edit Mode'.
/// </summary>
[ExecuteAlways]
public class DynamicVisibility2D : MonoBehaviour
{
    private static readonly int PropDepthTex = Shader.PropertyToID("_DepthTex");
    private static readonly int PropOcclusionColor = Shader.PropertyToID("_OcclusionColor");
    private static readonly int PropRayCount = Shader.PropertyToID("_RayCount");
    private static readonly int PropMaxVisionRange = Shader.PropertyToID("_MaxVisionRange");
    private static readonly int PropWallPeekMargin = Shader.PropertyToID("_WallPeekMargin");
    private static readonly int PropEdgeSoftness = Shader.PropertyToID("_EdgeSoftness");
    private static readonly int PropPenumbraBins = Shader.PropertyToID("_PenumbraBins");
    private static readonly int PropPlayer1Data = Shader.PropertyToID("_Player1Data");
    private static readonly int PropPlayer2Data = Shader.PropertyToID("_Player2Data");

    [Header("Włączenie i podgląd")]
    [Tooltip("Włącza/wyłącza subtelne przyciemnianie obszarów poza linią wzroku obu graczy.")]
    [SerializeField] private bool enableDynamicVisibility = true;

    [Tooltip("Jeśli false (domyślnie), efekt nie przyciemnia okna Scene w Edytorze podczas projektowania poziomów.")]
    [SerializeField] private bool previewInEditMode = false;

    [Header("Wygląd subtelnego przyciemnienia")]
    [Tooltip("Kolor i siła (Alpha) przyciemnienia obszarów zasłoniętych ścianami (zalecane Alpha: 0.45 - 0.62).")]
    [SerializeField] private Color occlusionColor = new Color(0.015f, 0.02f, 0.05f, 0.54f);

    [Tooltip("Maksymalny zasięg wzroku stojącego gracza w jednostkach świata.")]
    [Range(8f, 60f)]
    [SerializeField] private float visionRange = 28f;

    [Tooltip("Zasięg wzroku powalonego gracza (Downed) — nadal pozwala wyraźnie zobaczyć partnera do wskrzeszenia.")]
    [Range(3f, 20f)]
    [SerializeField] private float downedVisionRange = 7.5f;

    [Tooltip("Przesunięcie punktu oczu względem środka obiektu gracza.")]
    [SerializeField] private Vector2 playerEyeOffset = new Vector2(0f, 0.25f);

    [Header("Miękkość krawędzi i widoczność murów")]
    [Tooltip("Ile jednostek w głąb trafionej ściany pozostaje w pełni jasne, zanim za nią zacznie się przyciemnienie.")]
    [Range(0f, 3f)]
    [SerializeField] private float wallPeekMargin = 0.95f;

    [Tooltip("Szerokość miękkiego przejścia między obszarem widocznym a zacienionym za ścianą.")]
    [Range(0.1f, 5f)]
    [SerializeField] private float edgeSoftness = 1.65f;

    [Tooltip("Szerokość miękkiego półcienia (penumbra) na rogach ścian w jednostkach kątowych promieni.")]
    [Range(0f, 6f)]
    [SerializeField] private float penumbraBins = 1.8f;

    [Header("Skanowanie promieniowe (Line-of-Sight)")]
    [Tooltip("Liczba promieni 360° na gracza (256 = ok. 1.4° rozdzielczości, szybko i bardzo precyzyjnie).")]
    [Range(64, 512)]
    [SerializeField] private int rayCount = 256;

    [Tooltip("Szybkość płynnego rozszerzania/zwężania widoczności (np. przy otwarciu drzwi lub ruchu gracza).")]
    [Range(2f, 40f)]
    [SerializeField] private float distanceSmoothSpeed = 18f;

    [Tooltip("Warstwy mogące zawierać solidne ściany blokujące wzrok (domyślnie Ground i Default; automatycznie pomija graczy, wrogów, strzały, OneWayPlatform i PhaseBlock).")]
    [SerializeField] private LayerMask occluderLayers;

    [Header("Renderowanie")]
    [Tooltip("Sorting Order powyżej DarknessMaskZone2D (35) i efektów w innych pokojach (41), poniżej WorldBoundsDarknessMask2D (44).")]
    [SerializeField] private int sortingOrder = 42;

    [Tooltip("Referencja do shadera Custom/DynamicVisibility2D (zapobiega usunięciu w buildzie).")]
    [SerializeField] private Shader visibilityShader;

    private SpriteRenderer _sr;
    private Material _instanceMat;
    private Texture2D _depthTexture;
    private Color32[] _pixels;
    private Vector2[] _rayDirs;
    private float[] _smoothedDistP1;
    private float[] _smoothedDistP2;
    private bool _hasInitializedSmooth;
    private int _allocatedRayCount;

    private PlayerController _player1;
    private PlayerController _player2;
    private float _nextPlayerResolveTime = -99f;
    private float _nextQuadFitTime = -99f;
    private readonly RaycastHit2D[] _hitBuffer = new RaycastHit2D[16];

    public bool EnableDynamicVisibility
    {
        get => enableDynamicVisibility;
        set
        {
            enableDynamicVisibility = value;
            if (_sr != null) _sr.enabled = ShouldRenderNow();
        }
    }

    private void OnEnable()
    {
        EnsureDefaultOccluderMask();
        EnsureResources();
        _hasInitializedSmooth = false;
        FitQuadToWorld();
        if (_sr != null) _sr.enabled = ShouldRenderNow();
    }

    private void OnValidate()
    {
        rayCount = Mathf.Clamp(rayCount, 64, 512);
        visionRange = Mathf.Clamp(visionRange, 8f, 60f);
        downedVisionRange = Mathf.Clamp(downedVisionRange, 3f, visionRange);
        wallPeekMargin = Mathf.Clamp(wallPeekMargin, 0f, 3f);
        edgeSoftness = Mathf.Clamp(edgeSoftness, 0.1f, 5f);
        penumbraBins = Mathf.Clamp(penumbraBins, 0f, 6f);
        EnsureDefaultOccluderMask();
        EnsureResources();
        ApplyMaterialConstants();
    }

    private void OnDestroy()
    {
        if (_instanceMat != null)
        {
            if (Application.isPlaying) Destroy(_instanceMat);
            else DestroyImmediate(_instanceMat);
            _instanceMat = null;
        }

        if (_depthTexture != null)
        {
            if (Application.isPlaying) Destroy(_depthTexture);
            else DestroyImmediate(_depthTexture);
            _depthTexture = null;
        }
    }

    private void LateUpdate()
    {
        EnsureResources();
        if (_sr == null || _instanceMat == null || _depthTexture == null) return;

        bool active = ShouldRenderNow();
        _sr.enabled = active;
        if (!active) return;

        float now = Application.isPlaying ? Time.unscaledTime : (float)Time.realtimeSinceStartup;
        if ((_player1 == null || _player2 == null) && now >= _nextPlayerResolveTime)
        {
            _nextPlayerResolveTime = now + 0.5f;
            ResolvePlayers();
        }

        if (now >= _nextQuadFitTime)
        {
            _nextQuadFitTime = now + 2.0f;
            FitQuadToWorld();
        }

        // Gdy na scenie nie ma żadnego gracza, nie przyciemniamy obrazu.
        if (_player1 == null && _player2 == null)
        {
            _sr.enabled = false;
            return;
        }

        float dt = Application.isPlaying ? Time.deltaTime : 0.05f;
        float smoothT = !_hasInitializedSmooth || dt <= 0f
            ? 1f
            : 1f - Mathf.Exp(-distanceSmoothSpeed * dt);

        Vector4 p1Data = UpdatePlayerRow(_player1, _smoothedDistP1, 0, smoothT);
        Vector4 p2Data = UpdatePlayerRow(_player2, _smoothedDistP2, rayCount, smoothT);
        _hasInitializedSmooth = true;

        _depthTexture.SetPixels32(_pixels);
        _depthTexture.Apply(updateMipmaps: false, makeNoLongerReadable: false);

        ApplyMaterialConstants();
        _instanceMat.SetVector(PropPlayer1Data, p1Data);
        _instanceMat.SetVector(PropPlayer2Data, p2Data);
    }

    private bool ShouldRenderNow()
    {
        if (!enableDynamicVisibility) return false;
        if (!Application.isPlaying && !previewInEditMode) return false;
        return true;
    }

    private Vector4 UpdatePlayerRow(PlayerController player, float[] smoothedBuffer, int pixelOffset, float smoothT)
    {
        if (player == null || !player.gameObject.activeInHierarchy)
        {
            return Vector4.zero;
        }

        Vector2 eye = (Vector2)player.transform.position + playerEyeOffset;
        float activeRange = player.IsDowned ? downedVisionRange : visionRange;
        float invMaxRange = 1f / Mathf.Max(0.01f, visionRange);

        ContactFilter2D filter = new ContactFilter2D
        {
            useLayerMask = true,
            layerMask = occluderLayers,
            useTriggers = false
        };

        for (int i = 0; i < rayCount; i++)
        {
            float targetDist = CastSightRay(eye, _rayDirs[i], activeRange, filter);
            float smoothed = smoothT >= 0.999f
                ? targetDist
                : Mathf.Lerp(smoothedBuffer[i], targetDist, smoothT);
            smoothedBuffer[i] = smoothed;

            float normalized = Mathf.Clamp01(smoothed * invMaxRange);
            int q = Mathf.Clamp(Mathf.RoundToInt(normalized * 65535f), 0, 65535);
            byte hi = (byte)(q >> 8);
            byte lo = (byte)(q & 0xFF);
            _pixels[pixelOffset + i] = new Color32(hi, lo, 255, 255);
        }

        return new Vector4(eye.x, eye.y, activeRange, 1f);
    }

    /// <summary>
    /// Rzuca pojedynczy promień widoczności (0 alokacji GC) i zwraca odległość do pierwszej
    /// nieprzezroczystej ściany (pomija graczy, wrogów, strzały, platformy jednostronne i bloki fazowe).
    /// </summary>
    private float CastSightRay(Vector2 origin, Vector2 dir, float maxDist, ContactFilter2D filter)
    {
        int count = Physics2D.Raycast(origin, dir, filter, _hitBuffer, maxDist);
        float bestDist = maxDist;

        for (int i = 0; i < count; i++)
        {
            RaycastHit2D hit = _hitBuffer[i];
            if (hit.collider == null || hit.distance >= bestDist) continue;
            if (!BlocksLineOfSight(hit.collider)) continue;
            bestDist = hit.distance;
        }

        return bestDist;
    }

    private static bool BlocksLineOfSight(Collider2D col)
    {
        if (col == null || col.isTrigger) return false;

        // Przez graczy, wrogów, strzały, platformy jednostronne i półprzezroczyste bloki fazowe patrzymy swobodnie.
        if (col.GetComponentInParent<PlayerController>() != null) return false;
        if (col.GetComponentInParent<OneWayPlatform>() != null) return false;
        if (col.GetComponentInParent<PlayerPhaseBlock>() != null) return false;
        if (col.GetComponentInParent<ArrowProjectile>() != null) return false;

        // Kruche ściany (BreakableWall) ZASŁANIAJĄ wzrok aż do momentu ich zniszczenia,
        // natomiast żywi przeciwnicy (IDamageable) nie rzucają czarnego cienia za siebie.
        if (col.GetComponentInParent<BreakableWall>() != null) return true;
        if (col.GetComponentInParent<IDamageable>() != null) return false;

        return true;
    }

    private void ResolvePlayers()
    {
        _player1 = null;
        _player2 = null;
        PlayerController[] players = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        for (int i = 0; i < players.Length; i++)
        {
            PlayerController p = players[i];
            if (p == null) continue;
            if (p.PlayerNumber == 1) _player1 = p;
            else if (p.PlayerNumber == 2) _player2 = p;
            else if (_player1 == null) _player1 = p;
            else if (_player2 == null) _player2 = p;
        }
    }

    private void EnsureDefaultOccluderMask()
    {
        if (occluderLayers.value == 0)
        {
            int mask = 0;
            int ground = LayerMask.NameToLayer("Ground");
            int def = LayerMask.NameToLayer("Default");
            if (ground >= 0) mask |= 1 << ground;
            if (def >= 0) mask |= 1 << def;
            occluderLayers = mask != 0 ? mask : ~0;
        }
    }

    private void EnsureResources()
    {
        if (_sr == null) _sr = GetComponent<SpriteRenderer>();
        if (_sr == null) _sr = gameObject.AddComponent<SpriteRenderer>();

        if (_sr.sprite == null)
        {
            _sr.sprite = ProceduralSpriteUtility.GetSquareSprite();
        }
        _sr.sortingOrder = sortingOrder;
        _sr.color = Color.white;

        Shader resolved = visibilityShader != null ? visibilityShader : Shader.Find("Custom/DynamicVisibility2D");
        if (resolved != null && (_instanceMat == null || _instanceMat.shader != resolved))
        {
            if (_instanceMat != null)
            {
                if (Application.isPlaying) Destroy(_instanceMat);
                else DestroyImmediate(_instanceMat);
            }
            _instanceMat = new Material(resolved) { name = "DynamicVisibility2DMat" };
            _sr.sharedMaterial = _instanceMat;
        }

        if (_depthTexture == null || _allocatedRayCount != rayCount)
        {
            if (_depthTexture != null)
            {
                if (Application.isPlaying) Destroy(_depthTexture);
                else DestroyImmediate(_depthTexture);
            }

            _allocatedRayCount = rayCount;
            _depthTexture = new Texture2D(rayCount, 2, TextureFormat.RGBA32, mipChain: false, linear: true)
            {
                name = "DynamicVisibilityPolarDepth",
                filterMode = FilterMode.Point,
                wrapModeU = TextureWrapMode.Repeat,
                wrapModeV = TextureWrapMode.Clamp
            };

            _pixels = new Color32[rayCount * 2];
            _rayDirs = new Vector2[rayCount];
            _smoothedDistP1 = new float[rayCount];
            _smoothedDistP2 = new float[rayCount];

            for (int i = 0; i < rayCount; i++)
            {
                float angle = (i / (float)rayCount) * Mathf.PI * 2f;
                _rayDirs[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                _smoothedDistP1[i] = visionRange;
                _smoothedDistP2[i] = visionRange;
                _pixels[i] = new Color32(255, 255, 255, 255);
                _pixels[rayCount + i] = new Color32(255, 255, 255, 255);
            }

            _depthTexture.SetPixels32(_pixels);
            _depthTexture.Apply(false, false);
            _hasInitializedSmooth = false;
        }

        ApplyMaterialConstants();
    }

    private void ApplyMaterialConstants()
    {
        if (_instanceMat == null) return;
        _instanceMat.SetTexture(PropDepthTex, _depthTexture);
        _instanceMat.SetColor(PropOcclusionColor, occlusionColor);
        _instanceMat.SetFloat(PropRayCount, rayCount);
        _instanceMat.SetFloat(PropMaxVisionRange, visionRange);
        _instanceMat.SetFloat(PropWallPeekMargin, wallPeekMargin);
        _instanceMat.SetFloat(PropEdgeSoftness, edgeSoftness);
        _instanceMat.SetFloat(PropPenumbraBins, penumbraBins);
    }

    private void FitQuadToWorld()
    {
        if (_sr == null) return;

        Vector2 minW = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        Vector2 maxW = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
        bool foundAny = false;

        MapRoomZone[] zones = FindObjectsByType<MapRoomZone>(FindObjectsSortMode.None);
        for (int i = 0; i < zones.Length; i++)
        {
            if (zones[i] == null) continue;
            BoxCollider2D box = zones[i].GetComponent<BoxCollider2D>();
            if (box == null) continue;
            Bounds b = box.bounds;
            minW = Vector2.Min(minW, b.min);
            maxW = Vector2.Max(maxW, b.max);
            foundAny = true;
        }

        if (!foundAny)
        {
            Vector2 centerFallback = Vector2.zero;
            if (_player1 != null && _player2 != null)
            {
                centerFallback = ((Vector2)_player1.transform.position + (Vector2)_player2.transform.position) * 0.5f;
            }
            else if (_player1 != null)
            {
                centerFallback = _player1.transform.position;
            }
            minW = centerFallback - new Vector2(140f, 90f);
            maxW = centerFallback + new Vector2(140f, 90f);
        }
        else
        {
            minW -= new Vector2(60f, 60f);
            maxW += new Vector2(60f, 60f);
        }

        Vector2 size = maxW - minW;
        Vector2 center = (minW + maxW) * 0.5f;

        transform.position = new Vector3(center.x, center.y, 0f);
        Vector2 spriteSize = _sr.sprite != null ? (Vector2)_sr.sprite.bounds.size : Vector2.one;
        float sx = spriteSize.x > 0.001f ? size.x / spriteSize.x : size.x;
        float sy = spriteSize.y > 0.001f ? size.y / spriteSize.y : size.y;
        transform.localScale = new Vector3(sx, sy, 1f);
    }
}
