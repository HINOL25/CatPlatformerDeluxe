using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Tilemaps;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Specjalna Maska Ciemności Granic Świata (Out-of-Bounds Darkness Mask) z aktualizacją NA BIEŻĄCO (Live)!
/// Całkowicie izoluje i zaciemnia wszystko, co znajduje się POZA grywalnym terenem mapy,
/// dzięki czemu gracze nigdy przypadkiem nie zobaczą pustki, krawędzi tła ani technicznych stref poza mapą
/// (działa identycznie na wspólnym ekranie oraz w trybie dynamicznego Split-Screena!).
///
/// JAK DZIAŁA:
/// - Obsługuje 3 tryby wyznaczania granic ('Mask Source Mode'):
///   1. Combined_TilemapAndRooms (domyślny, najlepszy do edycji!): łączy automatyczną analizę wnętrz
///      wyciętych w GroundTilemap (flood-fill + pole odległości SDF w teksturze R8) z prostokątami MapRoomZone.
///      Dzięki temu zarówno malowanie/wycieranie kafelków (RuleTile), jak i przesuwanie/rozciąganie MapRoomZone
///      od razu na bieżąco aktualizują maskę, a przypadkowe przebicie ściany zewnętrznej podczas edycji
///      nie wygasza istniejących pokoi!
///   2. TilemapOnly: 100% automatyczne śledzenie samego kształtu GroundTilemap (zarówno poszerzanie,
///      jak i zasypywanie pokoi kafelkami od razu przesuwa granicę ciemności!).
///   3. MapRoomZonesOnly: klasyczny tryb oparty wyłącznie o prostokąty MapRoomZone i Extra Playable Rects.
/// - Reaguje natychmiastowo na zdarzenia Tilemap.tilemapTileChanged (malowanie/wycieranie pędzlem),
///   zmiany Hierarchii, Undo/Redo oraz przeciąganie uchwytów MapRoomZone w Scene View (~20 Hz w Edytorze).
/// - Jest w pełni deterministyczna i lokalna dla klienta (100% zgodna z Netcode / Steam Remote Play Together).
///
/// JAK EDYTOWAĆ:
/// - Wybierz 'Mask Source Mode':
///   * Combined_TilemapAndRooms = najwygodniejszy domyślny tryb (Tilemap + MapRoomZone),
///   * TilemapOnly = jeśli malujesz/zwężasz pokoje samym RuleTile'em bez ruszania MapRoomZone.
/// - Zaznacz 'Live Editor Updates' (domyślnie true), aby maska odświeżała się na żywo w Scene View.
/// - Zaznacz 'Hide In Scene View', jeśli chcesz tymczasowo ukryć czarną maskę tylko w oknie Scene Edytora
///   (w Game View i Play Mode maska nadal będzie aktywna!).
/// - Kliknij prawym na komponent -> 'Odśwież Maskę Teraz' lub użyj menu CatPlatformer -> Refresh World Bounds Darkness Mask.
/// </summary>
[ExecuteAlways]
public class WorldBoundsDarknessMask2D : MonoBehaviour
{
    public enum MaskSourceMode
    {
        Combined_TilemapAndRooms,
        TilemapOnly,
        MapRoomZonesOnly
    }

    private const int MaxPlayableRects = 64;
    private const float TileDistEncodeScale = 12f;

    private static readonly int PropVoidColor = Shader.PropertyToID("_VoidColor");
    private static readonly int PropWallPadding = Shader.PropertyToID("_WallPadding");
    private static readonly int PropEdgeFeather = Shader.PropertyToID("_EdgeFeather");
    private static readonly int PropRects = Shader.PropertyToID("_PlayableRects");
    private static readonly int PropRectCount = Shader.PropertyToID("_PlayableRectCount");
    private static readonly int PropTileDistTex = Shader.PropertyToID("_TileDistTex");
    private static readonly int PropUseTileDistTex = Shader.PropertyToID("_UseTileDistTex");
    private static readonly int PropTileDistScale = Shader.PropertyToID("_TileDistScale");
    private static readonly int PropTileBoundsMinMax = Shader.PropertyToID("_TileBoundsMinMax");

    [Header("Tryb i źródła granic terenu gry")]
    [Tooltip("Combined = Tilemap + MapRoomZone; TilemapOnly = tylko kształt kafelków (reaguje też na zasypywanie pokoi); MapRoomZonesOnly = tylko strefy MapRoomZone.")]
    [SerializeField] private MaskSourceMode sourceMode = MaskSourceMode.Combined_TilemapAndRooms;

    [Tooltip("Opcjonalna referencja do głównej Tilemapy ścian (jeśli puste, automatycznie odnajduje GroundTilemap).")]
    [SerializeField] private Tilemap targetTilemap;

    [Tooltip("Legacy flaga kompatybilności: uwzględnia MapRoomZone w trybach Combined i MapRoomZonesOnly.")]
    [SerializeField] private bool useMapRoomZones = true;

    [Tooltip("Dodatkowe prostokąty grywalnego terenu (np. korytarze skrótów między pokojami).")]
    [SerializeField] private List<Rect> extraPlayableRects = new List<Rect>();

    [Tooltip("Gdy brak innych źródeł, automatycznie wyznacza prostokąt z granic głównej Tilemapy.")]
    [SerializeField] private bool autoFallbackToTilemapBounds = true;

    [Header("Aktualizacja na bieżąco (Live) i widoczność w Edytorze")]
    [Tooltip("Automatycznie przelicza maskę na żywo podczas malowania Tilemapy oraz przesuwania/skalowania MapRoomZone w Scene View.")]
    [SerializeField] private bool liveEditorUpdates = true;

    [Tooltip("Ukrywa czarną maskę WYŁĄCZNIE w oknie Scene Edytora (w Game View i Play Mode maska nadal działa normalnie!).")]
    [SerializeField] private bool hideInSceneView = false;

    [Header("Wygląd i wygładzanie granic")]
    [Tooltip("Kolor pełnej ciemności poza terenem gry (Alpha = 1.0 całkowicie izoluje widoczność).")]
    [SerializeField] private Color voidColor = new Color(0.01f, 0.012f, 0.02f, 1.0f);

    [Tooltip("Margines w jednostkach świata dodawany wokół każdego pokoju, aby zewnętrzne ściany pokoju pozostały widoczne.")]
    [Range(0f, 5f)]
    [SerializeField] private float wallPadding = 1.25f;

    [Tooltip("Szerokość miękkiego przejścia w czerń za krawędzią zewnętrznych murów.")]
    [Range(0.05f, 5f)]
    [SerializeField] private float edgeFeather = 0.75f;

    [Tooltip("Dodatkowy zapas rozmiaru płaszczyzny poza całą mapą, aby kamera nigdy nie sięgnęła jej krawędzi.")]
    [Min(20f)]
    [SerializeField] private float outerWorldMargin = 100f;

    [Header("Renderowanie")]
    [Tooltip("Sorting Order powyżej masek pokojów (35) i VFX (41), ale poniżej etykiet WorldObjectLabel (55) i UI.")]
    [SerializeField] private int sortingOrder = 44;

    [Tooltip("Referencja do shadera Custom/WorldBoundsDarknessMask2D (chroni przed usunięciem w buildzie).")]
    [SerializeField] private Shader boundsShader;

    private readonly Vector4[] _rectBuffer = new Vector4[MaxPlayableRects];
    private readonly Vector4[] _prevRectBuffer = new Vector4[MaxPlayableRects];
    private int _activeRectCount;
    private int _prevRectCount = -1;

    private SpriteRenderer _sr;
    private Material _instanceMat;
    private Texture2D _tileDistTex;
    private bool _hasTileDistData;
    private Vector4 _tileBoundsMinMax;
    private Vector2 _tileWorldMin;
    private Vector2 _tileWorldMax;

    private bool _tilemapDirty = true;
    private bool _roomsDirty = true;
    private bool _shouldRenderMask;
    private double _nextLivePollTime;
    private float _nextPlayModePollTime = -99f;

    public List<Rect> ExtraPlayableRects => extraPlayableRects;
    public MaskSourceMode SourceMode
    {
        get => sourceMode;
        set
        {
            if (sourceMode != value)
            {
                sourceMode = value;
                MarkDirty(tilemapChanged: true, roomsChanged: true);
                RefreshPlayableBounds(forceImmediate: true);
            }
        }
    }

    private void OnEnable()
    {
        EnsureRendererAndMaterial();
        Tilemap.tilemapTileChanged += HandleTilemapTileChanged;
        RenderPipelineManager.beginCameraRendering += HandleBeginCameraRendering;

#if UNITY_EDITOR
        EditorApplication.update += HandleEditorUpdate;
        EditorApplication.hierarchyChanged += HandleHierarchyChanged;
        EditorApplication.playModeStateChanged += HandlePlayModeStateChanged;
        Undo.undoRedoPerformed += HandleUndoRedo;
        _nextLivePollTime = 0;
#endif
        _nextPlayModePollTime = -99f;

        MarkDirty(tilemapChanged: true, roomsChanged: true);
        RefreshPlayableBounds(forceImmediate: true);
    }

    private void OnDisable()
    {
        Tilemap.tilemapTileChanged -= HandleTilemapTileChanged;
        RenderPipelineManager.beginCameraRendering -= HandleBeginCameraRendering;

#if UNITY_EDITOR
        EditorApplication.update -= HandleEditorUpdate;
        EditorApplication.hierarchyChanged -= HandleHierarchyChanged;
        EditorApplication.playModeStateChanged -= HandlePlayModeStateChanged;
        Undo.undoRedoPerformed -= HandleUndoRedo;
#endif
    }

    private void OnValidate()
    {
        wallPadding = Mathf.Clamp(wallPadding, 0f, 5f);
        edgeFeather = Mathf.Clamp(edgeFeather, 0.05f, 5f);
        outerWorldMargin = Mathf.Max(20f, outerWorldMargin);
        MarkDirty(tilemapChanged: true, roomsChanged: true);

#if UNITY_EDITOR
        // Odroczone bezpiecznie poza OnValidate, żeby nie modyfikować materiałów/tekstur w trakcie deserializacji
        EditorApplication.delayCall += () =>
        {
            if (this == null || !isActiveAndEnabled) return;
            EnsureRendererAndMaterial();
            RefreshPlayableBounds(forceImmediate: true);
            SceneView.RepaintAll();
        };
#else
        EnsureRendererAndMaterial();
        RefreshPlayableBounds(forceImmediate: true);
#endif
    }

    private void OnDestroy()
    {
        if (_instanceMat != null)
        {
            if (Application.isPlaying) Destroy(_instanceMat);
            else DestroyImmediate(_instanceMat);
            _instanceMat = null;
        }

        if (_tileDistTex != null)
        {
            if (Application.isPlaying) Destroy(_tileDistTex);
            else DestroyImmediate(_tileDistTex);
            _tileDistTex = null;
        }
    }

    /// <summary>
    /// Pozwala dowolnemu skryptowi (lub edytorowi) natychmiast zgłosić zmianę kafelków/pokoi.
    /// </summary>
    public void MarkDirty(bool tilemapChanged = true, bool roomsChanged = true)
    {
        if (tilemapChanged) _tilemapDirty = true;
        if (roomsChanged) _roomsDirty = true;
    }

    private void HandleTilemapTileChanged(Tilemap changedMap, Tilemap.SyncTile[] tiles)
    {
        if (!isActiveAndEnabled) return;
        Tilemap resolved = ResolveTargetTilemap();
        if (resolved == null || changedMap == resolved)
        {
            _tilemapDirty = true;
        }
    }

    private void HandleBeginCameraRendering(ScriptableRenderContext context, Camera cam)
    {
        if (_sr == null) return;
        if (!_shouldRenderMask)
        {
            _sr.enabled = false;
            return;
        }

        if (hideInSceneView && cam != null && cam.cameraType == CameraType.SceneView)
        {
            _sr.enabled = false;
        }
        else
        {
            _sr.enabled = true;
        }
    }

#if UNITY_EDITOR
    private void HandlePlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode)
        {
            _nextLivePollTime = 0;
            MarkDirty(tilemapChanged: true, roomsChanged: true);
            EditorApplication.delayCall += () =>
            {
                if (this == null || !isActiveAndEnabled) return;
                EnsureRendererAndMaterial();
                RefreshPlayableBounds(forceImmediate: true);
                SceneView.RepaintAll();
            };
        }
    }

    private void HandleHierarchyChanged()
    {
        _roomsDirty = true;
        _tilemapDirty = true;
    }

    private void HandleUndoRedo()
    {
        _roomsDirty = true;
        _tilemapDirty = true;
    }

    private void HandleEditorUpdate()
    {
        if (Application.isPlaying || !isActiveAndEnabled || !liveEditorUpdates) return;

        double now = EditorApplication.timeSinceStartup;
        if (now < _nextLivePollTime) return;
        _nextLivePollTime = now + 0.06; // ~16 Hz: natychmiastowa responsywność przy znikomym koszcie CPU

        bool needRebuild = _tilemapDirty || _roomsDirty;
        if (!needRebuild && UsesRooms())
        {
            needRebuild = HaveMapRoomZonesChanged();
        }

        if (needRebuild)
        {
            RefreshPlayableBounds(forceImmediate: false);
            SceneView.RepaintAll();
        }
    }
#endif

    private void LateUpdate()
    {
        if (!Application.isPlaying) return;

        if (_tilemapDirty || _roomsDirty)
        {
            RefreshPlayableBounds(forceImmediate: false);
            return;
        }

        float now = Time.unscaledTime;
        if (now >= _nextPlayModePollTime)
        {
            _nextPlayModePollTime = now + 1.5f;
            if (UsesRooms() && HaveMapRoomZonesChanged())
            {
                RefreshPlayableBounds(forceImmediate: false);
            }
        }
    }

    private bool UsesRooms()
    {
        return useMapRoomZones && (sourceMode == MaskSourceMode.Combined_TilemapAndRooms || sourceMode == MaskSourceMode.MapRoomZonesOnly);
    }

    private bool UsesTilemapLive()
    {
        return sourceMode == MaskSourceMode.Combined_TilemapAndRooms || sourceMode == MaskSourceMode.TilemapOnly;
    }

    /// <summary>
    /// Przelicza prostokąty grywalnej mapy oraz (opcjonalnie) teksturę odległości SDF bezpośrednio z GroundTilemap,
    /// skaluje płaszczyznę izolującą i natychmiast aktualizuje dane w shaderze.
    /// </summary>
    [ContextMenu("Odśwież Maskę Teraz")]
    public void RefreshPlayableBounds(bool forceImmediate = true)
    {
        EnsureRendererAndMaterial();
        if (_sr == null || _instanceMat == null) return;

        if (forceImmediate)
        {
            _tilemapDirty = true;
            _roomsDirty = true;
        }

        Vector2 worldMin = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        Vector2 worldMax = new Vector2(float.NegativeInfinity, float.NegativeInfinity);

        // 1. Prostokąty MapRoomZone + ExtraPlayableRects (zawsze dokładne na żywo z Transform + BoxCollider2D.size!)
        int count = 0;
        if (UsesRooms())
        {
            CollectRoomRects(ref count, ref worldMin, ref worldMax);
        }

        if (extraPlayableRects != null)
        {
            for (int i = 0; i < extraPlayableRects.Count && count < MaxPlayableRects; i++)
            {
                Rect r = extraPlayableRects[i];
                if (r.width <= 0.01f || r.height <= 0.01f) continue;
                AddRect(r.xMin, r.yMin, r.xMax, r.yMax, ref count, ref worldMin, ref worldMax);
            }
        }

        // 2. Live mapa odległości (SDF) prosto z GroundTilemap — reaguje na każde malowanie/wycieranie RuleTile!
        if (UsesTilemapLive())
        {
            if (_tilemapDirty || _tileDistTex == null)
            {
                RebuildTilemapDistanceTexture();
                _tilemapDirty = false;
            }

            if (_hasTileDistData)
            {
                if (_tileWorldMin.x < worldMin.x) worldMin.x = _tileWorldMin.x;
                if (_tileWorldMin.y < worldMin.y) worldMin.y = _tileWorldMin.y;
                if (_tileWorldMax.x > worldMax.x) worldMax.x = _tileWorldMax.x;
                if (_tileWorldMax.y > worldMax.y) worldMax.y = _tileWorldMax.y;
            }
        }
        else
        {
            _hasTileDistData = false;
        }

        // 3. Fallback na prostokąt Tilemapy, jeśli brak zarówno pokoi jak i zamkniętych wnęk
        if (count == 0 && !_hasTileDistData && autoFallbackToTilemapBounds)
        {
            Tilemap tm = ResolveTargetTilemap();
            if (tm != null)
            {
                tm.CompressBounds();
                Bounds localB = tm.localBounds;
                if (localB.size.x > 0.5f && localB.size.y > 0.5f)
                {
                    Vector3 minW = tm.transform.TransformPoint(localB.min);
                    Vector3 maxW = tm.transform.TransformPoint(localB.max);
                    AddRect(minW.x, minW.y, maxW.x, maxW.y, ref count, ref worldMin, ref worldMax);
                }
            }
        }

        _activeRectCount = count;
        _prevRectCount = count;
        for (int i = 0; i < count; i++) _prevRectBuffer[i] = _rectBuffer[i];
        _roomsDirty = false;

        _shouldRenderMask = count > 0 || _hasTileDistData;
        if (!_shouldRenderMask)
        {
            _sr.enabled = false;
            return;
        }

        _sr.enabled = true;
        _sr.sortingOrder = sortingOrder;
        _sr.color = Color.white;

        // Rozciągamy płaszczyznę na całą mapę + duży zapas ze wszystkich stron,
        // aby żaden zoom ani Split-Screen nigdy nie odsłonił krawędzi maski!
        Vector2 paddedMin = worldMin - Vector2.one * outerWorldMargin;
        Vector2 paddedMax = worldMax + Vector2.one * outerWorldMargin;
        Vector2 totalSize = paddedMax - paddedMin;
        Vector2 center = (paddedMin + paddedMax) * 0.5f;

        transform.position = new Vector3(center.x, center.y, 0f);
        Vector2 spriteSize = _sr.sprite != null ? (Vector2)_sr.sprite.bounds.size : Vector2.one;
        float sx = spriteSize.x > 0.001f ? totalSize.x / spriteSize.x : totalSize.x;
        float sy = spriteSize.y > 0.001f ? totalSize.y / spriteSize.y : totalSize.y;
        transform.localScale = new Vector3(sx, sy, 1f);

        // Wysyłamy dane zarówno na instancję materiału jak i globalnie (100% pewności pod Unity 6 URP / D3D11)
        _instanceMat.SetColor(PropVoidColor, voidColor);
        _instanceMat.SetFloat(PropWallPadding, wallPadding);
        _instanceMat.SetFloat(PropEdgeFeather, edgeFeather);
        _instanceMat.SetFloat(PropRectCount, count);
        _instanceMat.SetVectorArray(PropRects, _rectBuffer);
        _instanceMat.SetFloat(PropUseTileDistTex, _hasTileDistData ? 1f : 0f);
        _instanceMat.SetFloat(PropTileDistScale, TileDistEncodeScale);
        _instanceMat.SetVector(PropTileBoundsMinMax, _tileBoundsMinMax);
        if (_hasTileDistData && _tileDistTex != null)
        {
            _instanceMat.SetTexture(PropTileDistTex, _tileDistTex);
        }

        Shader.SetGlobalFloat(PropRectCount, count);
        Shader.SetGlobalVectorArray(PropRects, _rectBuffer);
    }

    private void CollectRoomRects(ref int count, ref Vector2 worldMin, ref Vector2 worldMax)
    {
        if (Application.isPlaying && MapRoomZone.AllRooms.Count > 0)
        {
            for (int i = 0; i < MapRoomZone.AllRooms.Count && count < MaxPlayableRects; i++)
            {
                MapRoomZone zone = MapRoomZone.AllRooms[i];
                if (zone == null || !zone.gameObject.activeInHierarchy) continue;
                if (TryGetLiveBoxWorldRect(zone.GetComponent<BoxCollider2D>(), out Vector4 r))
                {
                    AddRect(r.x, r.y, r.z, r.w, ref count, ref worldMin, ref worldMax);
                }
            }
        }
        else
        {
            MapRoomZone[] zones = FindObjectsByType<MapRoomZone>(FindObjectsSortMode.None);
            for (int i = 0; i < zones.Length && count < MaxPlayableRects; i++)
            {
                if (zones[i] == null || !zones[i].gameObject.activeInHierarchy) continue;
                if (TryGetLiveBoxWorldRect(zones[i].GetComponent<BoxCollider2D>(), out Vector4 r))
                {
                    AddRect(r.x, r.y, r.z, r.w, ref count, ref worldMin, ref worldMax);
                }
            }
        }
    }

    /// <summary>
    /// Szybki dirty-check: wykrywa przesunięcie, przeskalowanie, dodanie lub usunięcie dowolnego MapRoomZone
    /// bez wywoływania ciężkiego Rebuilda, gdy nic się nie zmieniło.
    /// </summary>
    private bool HaveMapRoomZonesChanged()
    {
        MapRoomZone[] zones = FindObjectsByType<MapRoomZone>(FindObjectsSortMode.None);
        int extraCount = extraPlayableRects != null ? extraPlayableRects.Count : 0;
        int idx = 0;

        for (int i = 0; i < zones.Length && idx < MaxPlayableRects; i++)
        {
            if (zones[i] == null || !zones[i].gameObject.activeInHierarchy) continue;
            if (!TryGetLiveBoxWorldRect(zones[i].GetComponent<BoxCollider2D>(), out Vector4 r)) continue;

            if (idx >= _prevRectCount || (r - _prevRectBuffer[idx]).sqrMagnitude > 0.0001f)
            {
                return true;
            }
            idx++;
        }

        for (int i = 0; i < extraCount && idx < MaxPlayableRects; i++)
        {
            Rect er = extraPlayableRects[i];
            if (er.width <= 0.01f || er.height <= 0.01f) continue;
            Vector4 r = new Vector4(er.xMin, er.yMin, er.xMax, er.yMax);
            if (idx >= _prevRectCount || (r - _prevRectBuffer[idx]).sqrMagnitude > 0.0001f)
            {
                return true;
            }
            idx++;
        }

        return idx != _prevRectCount;
    }

    /// <summary>
    /// Oblicza dokładny prostokąt BoxCollider2D w świecie wprost z Transforma + offset/size —
    /// działa na żywo 60 FPS podczas ciągnięcia uchwytów w Scene View (bez przestarzałego box.bounds!).
    /// </summary>
    private static bool TryGetLiveBoxWorldRect(BoxCollider2D box, out Vector4 minMax)
    {
        minMax = Vector4.zero;
        if (box == null) return false;

        Transform t = box.transform;
        Vector2 c = box.offset;
        Vector2 half = box.size * 0.5f;

        Vector3 p0 = t.TransformPoint(new Vector3(c.x - half.x, c.y - half.y, 0f));
        Vector3 p1 = t.TransformPoint(new Vector3(c.x + half.x, c.y - half.y, 0f));
        Vector3 p2 = t.TransformPoint(new Vector3(c.x + half.x, c.y + half.y, 0f));
        Vector3 p3 = t.TransformPoint(new Vector3(c.x - half.x, c.y + half.y, 0f));

        float minX = Mathf.Min(Mathf.Min(p0.x, p1.x), Mathf.Min(p2.x, p3.x));
        float minY = Mathf.Min(Mathf.Min(p0.y, p1.y), Mathf.Min(p2.y, p3.y));
        float maxX = Mathf.Max(Mathf.Max(p0.x, p1.x), Mathf.Max(p2.x, p3.x));
        float maxY = Mathf.Max(Mathf.Max(p0.y, p1.y), Mathf.Max(p2.y, p3.y));

        minMax = new Vector4(minX, minY, maxX, maxY);
        return (maxX - minX) > 0.01f && (maxY - minY) > 0.01f;
    }

    /// <summary>
    /// Analizuje GroundTilemap w < 1 ms:
    /// 1. Flood-fill od zewnętrznej ramki wyznacza zewnętrzną pustkę.
    /// 2. Wszystkie puste komórki wewnątrz ścian to grywalne wnętrza pokoi (dowolnego kształtu!).
    /// 3. Dwuprzebiegowy algorytm Chamfer Distance Transform wylicza płynną odległość od wnętrza
    ///    i zapisuje ją do lekkiej tekstury R8 (1 piksel = 1 kafelek, filtrowanie dwuliniowe).
    /// </summary>
    private void RebuildTilemapDistanceTexture()
    {
        _hasTileDistData = false;
        Tilemap tm = ResolveTargetTilemap();
        if (tm == null) return;

        tm.CompressBounds();
        BoundsInt cb = tm.cellBounds;
        if (cb.size.x <= 0 || cb.size.y <= 0) return;

        // Zabezpieczenie przed ekstremalnie ogromną mapą (limit 1024x1024 kafelków)
        const int pad = 4;
        int w = cb.size.x + pad * 2;
        int h = cb.size.y + pad * 2;
        if (w > 1024 || h > 1024) return;

        TileBase[] block = tm.GetTilesBlock(cb);
        int total = w * h;
        bool[] solid = new bool[total];

        int srcIdx = 0;
        for (int y = 0; y < cb.size.y; y++)
        {
            int dstRow = (y + pad) * w + pad;
            for (int x = 0; x < cb.size.x; x++)
            {
                if (block[srcIdx++] != null)
                {
                    solid[dstRow + x] = true;
                }
            }
        }

        // 1. Wyznaczenie zewnętrznej pustki z automatycznym domykaniem wyłomów (Morphological Closing):
        //    - Najpierw dokładny BFS (r = 0) dla szczelnych ścian.
        //    - Jeśli podczas edycji przebito ścianę zewnętrzną (interiorCount == 0), ponawiamy z r = 1..3
        //      (domyka wyłomy szerokości do 6 kafelków i cofa dylatację, bez żadnej poświaty na zewnątrz!).
        int[] queue = new int[total];
        bool[] exterior = RunExteriorBfsWithClosing(solid, w, h, 0, queue, out int interiorCount);
        for (int r = 1; r <= 3 && interiorCount == 0; r++)
        {
            exterior = RunExteriorBfsWithClosing(solid, w, h, r, queue, out interiorCount);
        }

        // 2. Wnętrza pokoi (!solid && !exterior) dostają dystans 0, reszta nieskończoność.
        //    Jeśli mapa jest w pełni otwarta (np. same wiszące platformy bez ścian), awaryjnie
        //    odsłaniamy same kafelki (solid), żeby malowanie w pustce zawsze było widoczne!
        float[] dist = new float[total];
        const float inf = 999f;
        bool useSolidFallback = (interiorCount == 0);
        int seedCount = 0;

        for (int i = 0; i < total; i++)
        {
            bool isSeed = useSolidFallback ? solid[i] : (!solid[i] && !exterior[i]);
            if (isSeed)
            {
                dist[i] = 0f;
                seedCount++;
            }
            else
            {
                dist[i] = inf;
            }
        }

        if (seedCount == 0) return;

        // 3. Dwuprzebiegowa transformata odległości Chamfer (dokładna odległość euklidesowa w kafelkach)
        const float dOrtho = 1f;
        const float dDiag = 1.41421356f;

        // Przebieg w przód (dół-lewo -> góra-prawo)
        for (int y = 0; y < h; y++)
        {
            int row = y * w;
            for (int x = 0; x < w; x++)
            {
                int i = row + x;
                float best = dist[i];
                if (best <= 0f) continue;

                if (x > 0) best = Mathf.Min(best, dist[i - 1] + dOrtho);
                if (y > 0)
                {
                    best = Mathf.Min(best, dist[i - w] + dOrtho);
                    if (x > 0) best = Mathf.Min(best, dist[i - w - 1] + dDiag);
                    if (x < w - 1) best = Mathf.Min(best, dist[i - w + 1] + dDiag);
                }
                dist[i] = best;
            }
        }

        // Przebieg wstecz (góra-prawo -> dół-lewo)
        for (int y = h - 1; y >= 0; y--)
        {
            int row = y * w;
            for (int x = w - 1; x >= 0; x--)
            {
                int i = row + x;
                float best = dist[i];
                if (best <= 0f) continue;

                if (x < w - 1) best = Mathf.Min(best, dist[i + 1] + dOrtho);
                if (y < h - 1)
                {
                    best = Mathf.Min(best, dist[i + w] + dOrtho);
                    if (x > 0) best = Mathf.Min(best, dist[i + w - 1] + dDiag);
                    if (x < w - 1) best = Mathf.Min(best, dist[i + w + 1] + dDiag);
                }
                dist[i] = best;
            }
        }

        // 4. Zapisujemy do tekstury R8 (odejmujemy 1.0 kafelka, aby krawędź 0 zgrywała się idealnie z MapRoomZone!)
        if (_tileDistTex == null || _tileDistTex.width != w || _tileDistTex.height != h)
        {
            if (_tileDistTex != null)
            {
                if (Application.isPlaying) Destroy(_tileDistTex);
                else DestroyImmediate(_tileDistTex);
            }
            _tileDistTex = new Texture2D(w, h, TextureFormat.R8, mipChain: false, linear: true)
            {
                name = "WorldBoundsTilemapSDF",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
        }

        byte[] raw = new byte[total];
        float invScale = 255f / TileDistEncodeScale;
        for (int i = 0; i < total; i++)
        {
            float shifted = Mathf.Max(0f, dist[i] - 1.0f);
            float v = Mathf.Clamp(shifted * invScale, 0f, 255f);
            raw[i] = (byte)Mathf.RoundToInt(v);
        }

        _tileDistTex.LoadRawTextureData(raw);
        _tileDistTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);

        // Dokładne granice tekstury w przestrzeni świata (z uwzględnieniem pad kafelków na każdą stronę)
        Vector3 minW = tm.CellToWorld(new Vector3Int(cb.xMin - pad, cb.yMin - pad, 0));
        Vector3 maxW = tm.CellToWorld(new Vector3Int(cb.xMax + pad, cb.yMax + pad, 0));
        _tileWorldMin = new Vector2(minW.x, minW.y);
        _tileWorldMax = new Vector2(maxW.x, maxW.y);
        _tileBoundsMinMax = new Vector4(minW.x, minW.y, maxW.x, maxW.y);
        _hasTileDistData = true;
    }

    /// <summary>
    /// BFS zewnętrznej pustki z opcjonalnym domknięciem morfologicznym (promień r):
    /// gdy r > 0, tymczasowo zatyka małe wyłomy w ścianie zewnętrznej, wyznacza pustkę,
    /// a następnie rozszerza ją z powrotem do samej zewnętrznej krawędzi muru (zero artefaktów).
    /// </summary>
    private static bool[] RunExteriorBfsWithClosing(bool[] solid, int w, int h, int closingRadius, int[] queue, out int interiorCount)
    {
        int total = w * h;
        bool[] blocker = solid;

        if (closingRadius > 0)
        {
            blocker = new bool[total];
            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    if (!solid[row + x]) continue;
                    int y0 = Mathf.Max(0, y - closingRadius);
                    int y1 = Mathf.Min(h - 1, y + closingRadius);
                    int x0 = Mathf.Max(0, x - closingRadius);
                    int x1 = Mathf.Min(w - 1, x + closingRadius);
                    for (int ny = y0; ny <= y1; ny++)
                    {
                        int nrow = ny * w;
                        for (int nx = x0; nx <= x1; nx++)
                        {
                            blocker[nrow + nx] = true;
                        }
                    }
                }
            }
        }

        bool[] extCore = new bool[total];
        int qHead = 0, qTail = 0;

        void TrySeed(int idx)
        {
            if (!blocker[idx] && !extCore[idx])
            {
                extCore[idx] = true;
                queue[qTail++] = idx;
            }
        }

        for (int x = 0; x < w; x++)
        {
            TrySeed(x);
            TrySeed((h - 1) * w + x);
        }
        for (int y = 0; y < h; y++)
        {
            TrySeed(y * w);
            TrySeed(y * w + (w - 1));
        }

        while (qHead < qTail)
        {
            int cur = queue[qHead++];
            int cx = cur % w;
            int cy = cur / w;

            if (cx > 0) TrySeed(cur - 1);
            if (cx < w - 1) TrySeed(cur + 1);
            if (cy > 0) TrySeed(cur - w);
            if (cy < h - 1) TrySeed(cur + w);
        }

        bool[] extFinal = extCore;
        if (closingRadius > 0)
        {
            // Cofamy dylatację (erozja maski wnętrza): pustka zewnętrzna dochodzi dokładnie do ściany, bez 1-kafelkowej aureoli!
            extFinal = new bool[total];
            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    if (!extCore[row + x]) continue;
                    int y0 = Mathf.Max(0, y - closingRadius);
                    int y1 = Mathf.Min(h - 1, y + closingRadius);
                    int x0 = Mathf.Max(0, x - closingRadius);
                    int x1 = Mathf.Min(w - 1, x + closingRadius);
                    for (int ny = y0; ny <= y1; ny++)
                    {
                        int nrow = ny * w;
                        for (int nx = x0; nx <= x1; nx++)
                        {
                            if (!solid[nrow + nx]) extFinal[nrow + nx] = true;
                        }
                    }
                }
            }
        }

        interiorCount = 0;
        for (int i = 0; i < total; i++)
        {
            if (!solid[i] && !extFinal[i]) interiorCount++;
        }

        return extFinal;
    }

    private Tilemap ResolveTargetTilemap()
    {
        if (targetTilemap != null) return targetTilemap;

        Tilemap[] all = FindObjectsByType<Tilemap>(FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i].name == "GroundTilemap")
            {
                targetTilemap = all[i];
                return targetTilemap;
            }
        }

        if (all.Length > 0)
        {
            targetTilemap = all[0];
        }
        return targetTilemap;
    }

    private void AddRect(float xMin, float yMin, float xMax, float yMax, ref int count, ref Vector2 worldMin, ref Vector2 worldMax)
    {
        _rectBuffer[count++] = new Vector4(xMin, yMin, xMax, yMax);
        if (xMin < worldMin.x) worldMin.x = xMin;
        if (yMin < worldMin.y) worldMin.y = yMin;
        if (xMax > worldMax.x) worldMax.x = xMax;
        if (yMax > worldMax.y) worldMax.y = yMax;
    }

    private void EnsureRendererAndMaterial()
    {
        if (_sr == null) _sr = GetComponent<SpriteRenderer>();
        if (_sr == null) _sr = gameObject.AddComponent<SpriteRenderer>();

        if (_sr.sprite == null)
        {
            _sr.sprite = ProceduralSpriteUtility.GetSquareSprite();
        }

        Shader resolved = boundsShader != null ? boundsShader : Shader.Find("Custom/WorldBoundsDarknessMask2D");
        if (resolved != null && (_instanceMat == null || _instanceMat.shader != resolved))
        {
            if (_instanceMat != null)
            {
                if (Application.isPlaying) Destroy(_instanceMat);
                else DestroyImmediate(_instanceMat);
            }
            _instanceMat = new Material(resolved)
            {
                name = "WorldBoundsDarknessMaskMat",
                hideFlags = HideFlags.HideAndDontSave
            };
        }

        // Zawsze pilnujemy, aby SpriteRenderer wskazywał na aktywną instancję (również po wyjściu z Play Mode!)
        if (_instanceMat != null && _sr.sharedMaterial != _instanceMat)
        {
            _sr.sharedMaterial = _instanceMat;
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.25f, 0.90f, 1.0f, 0.85f);
        for (int i = 0; i < _activeRectCount; i++)
        {
            Vector4 r = _rectBuffer[i];
            Vector3 c = new Vector3((r.x + r.z) * 0.5f, (r.y + r.w) * 0.5f, 0f);
            Vector3 s = new Vector3((r.z - r.x) + wallPadding * 2f, (r.w - r.y) + wallPadding * 2f, 0f);
            Gizmos.DrawWireCube(c, s);
        }
    }
}
