using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Minimalistyczna Mapa Świata Metroidvanii (WorldMapUI) z Fog of War, kolorowymi granicami pokoi
/// (wyróżniającymi arenę bossa, hub, sekrety i biomy — BEZ nazw pokoi), ikonami kluczowych punktów
/// oraz żywymi kropkami pozycji Kuro (P1) i Shiro (P2).
/// Zaprojektowana tak, by w przyszłości łatwo podmienić tło na ręcznie malowaną grafikę ('customMapBackground').
///
/// JAK DZIAŁA:
/// - Otwiera/zamyka się klawiszem 'M', przyciskiem 'Select/Back' na dowolnym padzie lub przyciskiem w Menu Pauzy.
/// - Automatycznie skaluje wszystkie pokoje z MapRoomZone.AllRooms do ramki mapy.
/// - Wyświetla WYŁĄCZNIE pokoje odkryte przez graczy (Fog of War).
/// - Na bieżąco przesuwa niebieską kropkę Kuro (P1) i złotą kropkę Shiro (P2) na mapie.
///
/// JAK EDYTOWAĆ:
/// - Gdy w przyszłości powstanie ręcznie malowana mapa, wrzuć jej Sprite w pole 'Custom Map Background' w Inspektorze.
/// - Możesz zmienić klawisz skrótu polem 'Toggle Map Key' (domyślnie Key.M).
/// </summary>
public class WorldMapUI : MonoBehaviour
{
    public static WorldMapUI Instance { get; private set; }
    public static bool IsMapOpen => Instance != null && Instance._isOpen;

    [Header("Sterowanie i wyświetlanie")]
    [SerializeField] private Key toggleMapKey = Key.M;
    [SerializeField] private int canvasSortingOrder = 32;

    [Tooltip("Opcjonalna ręcznie malowana grafika tła mapy (do podmiany w przyszłości).")]
    [SerializeField] private Sprite customMapBackground;

    private GameObject _root;
    private RectTransform _mapViewport;
    private RectTransform _p1Dot;
    private RectTransform _p2Dot;
    private Text _statsHeaderText;
    private Text _legendText;

    private readonly List<GameObject> _spawnedRoomWidgets = new List<GameObject>();
    private bool _isOpen;
    private Font _font;

    private Bounds _cachedWorldBounds;
    private PlayerController _p1;
    private PlayerController _p2;

    private void Awake()
    {
        Instance = this;
        _font = GameFontUtility.GetSemiBold();
        BuildUI();
        LocalizationManager.OnLanguageChanged += HandleLanguageChanged;
        _root.SetActive(false);
    }

    private void OnDestroy()
    {
        LocalizationManager.OnLanguageChanged -= HandleLanguageChanged;
        if (Instance == this) Instance = null;
    }

    private void HandleLanguageChanged(GameLanguage _)
    {
        if (_legendText != null) _legendText.text = L.Get("map.legend");
        RefreshStatsHeader();
    }

    private void Update()
    {
        if (MainMenuController.IsMenuOpen) return;

        bool toggle = false;
        Keyboard kb = Keyboard.current;
        if (kb != null && toggleMapKey != Key.None)
        {
            var ctrl = kb[toggleMapKey];
            if (ctrl != null && ctrl.wasPressedThisFrame) toggle = true;
        }

        // Klawisz ESC lub B na padzie zamyka otwartą mapę.
        if (_isOpen && kb != null && kb.escapeKey.wasPressedThisFrame)
        {
            SetMapOpen(false);
            return;
        }

        var pads = Gamepad.all;
        for (int i = 0; i < pads.Count; i++)
        {
            Gamepad pad = pads[i];
            if (pad == null) continue;
            if (pad.selectButton.wasPressedThisFrame) toggle = true;
            else if (_isOpen && pad.buttonEast.wasPressedThisFrame)
            {
                SetMapOpen(false);
                return;
            }
        }

        if (toggle)
        {
            SetMapOpen(!_isOpen);
        }

        if (_isOpen)
        {
            UpdatePlayerDots();
            RefreshStatsHeader();
        }
    }

    public void SetMapOpen(bool open)
    {
        _isOpen = open;
        if (_root != null) _root.SetActive(_isOpen);
        AudioManager.Play(SfxType.UiClick, 0.7f);

        if (_isOpen)
        {
            RebuildDiscoveredRooms();
            UpdatePlayerDots();
            RefreshStatsHeader();
        }
    }

    private void RefreshStatsHeader()
    {
        if (_statsHeaderText == null) return;
        int discovered = 0;
        var rooms = MapRoomZone.AllRooms;
        for (int i = 0; i < rooms.Count; i++)
        {
            if (rooms[i] != null && rooms[i].IsDiscovered) discovered++;
        }

        int pct = SaveGameManager.ComputeLiveCompletionPercent();
        string slotLabel = SaveGameManager.HasActiveSaveSlot
            ? L.Format("map.slot_tag", SaveGameManager.ActiveSlotIndex)
            : L.Get("map.dev_tag");
        _statsHeaderText.text = L.Format("map.stats",
            pct, discovered, rooms.Count, CoinPickup.TotalCoinsCollected,
            SaveGameManager.FormatPlayTime(SaveGameManager.CurrentPlayTimeSeconds),
            SaveGameManager.CurrentDeathCount, slotLabel);
    }

    private void RebuildDiscoveredRooms()
    {
        for (int i = 0; i < _spawnedRoomWidgets.Count; i++)
        {
            if (_spawnedRoomWidgets[i] != null) Destroy(_spawnedRoomWidgets[i]);
        }
        _spawnedRoomWidgets.Clear();

        var rooms = MapRoomZone.AllRooms;
        if (rooms.Count == 0) return;

        // Wyliczamy łączny obszar świata ze wszystkich stref (stała skala mapy — pokoje nie „skaczą" przy odkrywaniu!).
        Bounds total = rooms[0].WorldBounds;
        for (int i = 1; i < rooms.Count; i++)
        {
            if (rooms[i] != null) total.Encapsulate(rooms[i].WorldBounds);
        }

        total.Expand(new Vector3(6f, 6f, 0f));
        _cachedWorldBounds = total;

        Vector2 viewSize = _mapViewport.rect.size;
        if (viewSize.x < 10f) viewSize = new Vector2(1040f, 560f);

        float scaleX = viewSize.x / Mathf.Max(1f, total.size.x);
        float scaleY = viewSize.y / Mathf.Max(1f, total.size.y);
        float uniformScale = Mathf.Min(scaleX, scaleY);

        for (int i = 0; i < rooms.Count; i++)
        {
            MapRoomZone room = rooms[i];
            if (room == null || !room.IsDiscovered) continue; // FOG OF WAR!

            Bounds rb = room.WorldBounds;
            Vector2 localCenter = WorldToMapLocal(rb.center, uniformScale);
            Vector2 rectSize = new Vector2(Mathf.Max(18f, rb.size.x * uniformScale - 3f), Mathf.Max(14f, rb.size.y * uniformScale - 3f));

            // Zewnętrzna kolorowa ramka (wyraźnie odróżnia Arenę Bossa / Hub / Sekrety)
            float borderThickness = room.HasBoss ? 4f : 2.5f;
            GameObject borderObj = CreateBox(_mapViewport, "RoomBorder", localCenter, rectSize, room.GetBorderColor());
            _spawnedRoomWidgets.Add(borderObj);

            // Wewnętrzne wypełnienie pokoju (bez napisów/nazw)
            Vector2 innerSize = new Vector2(Mathf.Max(6f, rectSize.x - borderThickness * 2f), Mathf.Max(6f, rectSize.y - borderThickness * 2f));
            GameObject fillObj = CreateBox(borderObj.transform, "RoomFill", Vector2.zero, innerSize, room.GetFillColor());

            // Zestaw prostych ikon w środku pokoju (Checkpoint, Shrine, Shop, Boss)
            List<(Color col, float sz)> icons = new List<(Color, float)>();
            if (room.HasBoss) icons.Add((new Color(1f, 0.22f, 0.28f, 1f), 15f));
            if (room.HasCheckpoint) icons.Add((new Color(0.32f, 1f, 0.55f, 1f), 11f));
            if (room.HasShrine) icons.Add((new Color(0.35f, 0.88f, 1f, 1f), 11f));
            if (room.HasShopAlcove) icons.Add((new Color(1f, 0.85f, 0.28f, 1f), 11f));

            for (int k = 0; k < icons.Count; k++)
            {
                float xOff = (k - (icons.Count - 1) * 0.5f) * 18f;
                GameObject icon = CreateBox(fillObj.transform, $"Icon_{k}", new Vector2(xOff, 0f), new Vector2(icons[k].sz, icons[k].sz), icons[k].col);
                icon.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            }
        }

        // Kropki graczy zawsze na samej górze (nad pokojami)
        _p1Dot.SetAsLastSibling();
        _p2Dot.SetAsLastSibling();
    }

    private void UpdatePlayerDots()
    {
        if (_p1 == null || _p2 == null)
        {
            PlayerController[] all = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].PlayerNumber == 1) _p1 = all[i];
                else if (all[i].PlayerNumber == 2) _p2 = all[i];
            }
        }

        if (_cachedWorldBounds.size.x < 0.1f) return;

        Vector2 viewSize = _mapViewport.rect.size;
        if (viewSize.x < 10f) viewSize = new Vector2(1040f, 560f);
        float uniformScale = Mathf.Min(viewSize.x / _cachedWorldBounds.size.x, viewSize.y / _cachedWorldBounds.size.y);

        if (_p1 != null)
        {
            _p1Dot.gameObject.SetActive(true);
            _p1Dot.anchoredPosition = WorldToMapLocal(_p1.transform.position, uniformScale);
        }
        else _p1Dot.gameObject.SetActive(false);

        if (_p2 != null)
        {
            _p2Dot.gameObject.SetActive(true);
            _p2Dot.anchoredPosition = WorldToMapLocal(_p2.transform.position, uniformScale);
        }
        else _p2Dot.gameObject.SetActive(false);
    }

    private Vector2 WorldToMapLocal(Vector3 worldPos, float uniformScale)
    {
        Vector3 rel = worldPos - _cachedWorldBounds.center;
        return new Vector2(rel.x * uniformScale, rel.y * uniformScale);
    }

    private void BuildUI()
    {
        GameObject canvasObj = new GameObject("WorldMap_Canvas");
        canvasObj.transform.SetParent(transform, false);
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = canvasSortingOrder;

        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        _root = CreateBox(canvasObj.transform, "MapOverlay", Vector2.zero, Vector2.zero, new Color(0.03f, 0.04f, 0.07f, 0.84f));
        RectTransform rootRt = _root.GetComponent<RectTransform>();
        rootRt.anchorMin = Vector2.zero;
        rootRt.anchorMax = Vector2.one;
        rootRt.offsetMin = Vector2.zero;
        rootRt.offsetMax = Vector2.zero;

        GameObject frame = CreateBox(_root.transform, "MapFrame", Vector2.zero, new Vector2(1140f, 710f), new Color(0.09f, 0.11f, 0.16f, 0.96f));

        // Pasek statystyk postępu gry u góry mapy
        GameObject statsObj = new GameObject("StatsHeader");
        statsObj.transform.SetParent(frame.transform, false);
        RectTransform statsRt = statsObj.AddComponent<RectTransform>();
        statsRt.anchorMin = new Vector2(0f, 1f);
        statsRt.anchorMax = new Vector2(1f, 1f);
        statsRt.pivot = new Vector2(0.5f, 1f);
        statsRt.anchoredPosition = new Vector2(0f, -12f);
        statsRt.sizeDelta = new Vector2(-40f, 32f);

        _statsHeaderText = statsObj.AddComponent<Text>();
        _statsHeaderText.font = _font;
        _statsHeaderText.fontSize = 17;
        _statsHeaderText.alignment = TextAnchor.MiddleCenter;
        _statsHeaderText.color = new Color(1f, 0.92f, 0.56f, 1f);
        _statsHeaderText.text = "";

        // Obszar rysowania mapy (w przyszłości tu wchodzi ręcznie malowany Sprite!)
        GameObject viewportObj = CreateBox(frame.transform, "MapViewport", new Vector2(0f, 0f), new Vector2(1060f, 560f), new Color(0.05f, 0.06f, 0.10f, 1f));
        _mapViewport = viewportObj.GetComponent<RectTransform>();
        if (customMapBackground != null)
        {
            Image bg = viewportObj.GetComponent<Image>();
            bg.sprite = customMapBackground;
            bg.color = Color.white;
        }

        // Kropki graczy (P1 niebieska, P2 złota)
        GameObject p1Obj = CreateBox(_mapViewport, "Dot_P1", Vector2.zero, new Vector2(12f, 12f), new Color(0.28f, 0.62f, 1f, 1f));
        _p1Dot = p1Obj.GetComponent<RectTransform>();
        GameObject p2Obj = CreateBox(_mapViewport, "Dot_P2", Vector2.zero, new Vector2(12f, 12f), new Color(1f, 0.90f, 0.42f, 1f));
        _p2Dot = p2Obj.GetComponent<RectTransform>();

        // Zwięzła legenda ikon na dole ramki (bez nazw pokoi)
        GameObject legendObj = new GameObject("Legend");
        legendObj.transform.SetParent(frame.transform, false);
        RectTransform legRt = legendObj.AddComponent<RectTransform>();
        legRt.anchorMin = new Vector2(0f, 0f);
        legRt.anchorMax = new Vector2(1f, 0f);
        legRt.pivot = new Vector2(0.5f, 0f);
        legRt.anchoredPosition = new Vector2(0f, 12f);
        legRt.sizeDelta = new Vector2(-40f, 34f);

        _legendText = legendObj.AddComponent<Text>();
        _legendText.font = _font;
        _legendText.fontSize = 15;
        _legendText.alignment = TextAnchor.MiddleCenter;
        _legendText.color = new Color(0.84f, 0.88f, 0.94f, 0.92f);
        _legendText.text = L.Get("map.legend");
    }

    private GameObject CreateBox(Transform parent, string name, Vector2 pos, Vector2 size, Color color)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        Image img = go.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return go;
    }
}
