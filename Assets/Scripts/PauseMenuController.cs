using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Menu pauzy wywoływane klawiszem ESC lub przyciskiem Start/Options na kontrolerze (Gamepad).
/// Zawiera przyciski: Resume, Return to Checkpoint, przełączniki ustawień (Split-Screen, Bow Stamina) i Restart Scene.
///
/// JAK DZIAŁA:
/// - W Awake() tworzy własny Canvas UI oraz upewnia się, że na scenie istnieje EventSystem z InputSystemUIInputModule
///   (dzięki czemu działają zarówno kliknięcia myszą, jak i nawigacja krzyżakiem/gałką + A na padzie).
/// - Otwarcie pauzy ustawia Time.timeScale = 0 i automatycznie zaznacza przycisk Resume w EventSystemie (dla kontrolera).
/// - Wciśnięcie B / Kółka na padzie (lub ponowne Start / ESC) zamyka pauzę.
///
/// JAK EDYTOWAĆ:
/// - Zmień 'Pause Key' w Inspektorze, aby przypisać inny klawisz klawiatury.
/// - Aby dodać nowy przycisk do menu, dopisz wywołanie CreateButton(...) w BuildMenuUI() i zwiększ wysokość 'MenuBox'.
/// </summary>
public class PauseMenuController : MonoBehaviour
{
    [Header("Sterowanie")]
    [Tooltip("Klawisz klawiatury otwierający/zamykający pauzę (na padzie zawsze działa też przycisk Start/Options).")]
    [SerializeField] private Key pauseKey = Key.Escape;

    [Tooltip("Kolejność wyświetlania Canvasu pauzy (wyższa niż CoopHUD, aby przykrywał interfejs gry).")]
    [SerializeField] private int canvasSortingOrder = 25;

    [Header("Stan w trakcie gry (tylko do odczytu)")]
    [SerializeField] private bool isPaused;

    private GameObject _menuRoot;
    private GameObject _firstSelectedButton;
    private Text _splitScreenBtnText;
    private Text _bowStaminaBtnText;
    private Text _sfxVolBtnText;
    private Text _soloDevBtnText;
    private Text _labelsBtnText;
    private Font _font;

    private CoopSplitScreenCamera _coopCamera;
    private PlayerArrowShooter[] _shooters;

    public bool IsPaused => isPaused;

    private void Awake()
    {
        _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        _coopCamera = FindFirstObjectByType<CoopSplitScreenCamera>();
        _shooters = FindObjectsByType<PlayerArrowShooter>(FindObjectsSortMode.None);

        EnsureEventSystem();
        BuildMenuUI();
        SetPaused(false);
    }

    private void OnDestroy()
    {
        if (Time.timeScale == 0f)
        {
            Time.timeScale = 1f;
        }
    }

    private void Update()
    {
        // Nie otwieramy Menu Pauzy nad otwartym Menu Głównym ani otwartą Mapą Świata.
        if (MainMenuController.IsMenuOpen || WorldMapUI.IsMapOpen) return;

        bool toggleRequested = false;
        bool cancelRequested = false;

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && pauseKey != Key.None)
        {
            var keyCtrl = keyboard[pauseKey];
            if (keyCtrl != null && keyCtrl.wasPressedThisFrame)
            {
                toggleRequested = true;
            }
        }

        // Sprawdzamy wszystkie podłączone kontrolery: Start/Options przełącza pauzę, B/Kółko ją zamyka.
        var pads = Gamepad.all;
        for (int i = 0; i < pads.Count; i++)
        {
            Gamepad pad = pads[i];
            if (pad == null) continue;

            if (pad.startButton.wasPressedThisFrame)
            {
                toggleRequested = true;
            }
            else if (isPaused && pad.buttonEast.wasPressedThisFrame)
            {
                cancelRequested = true;
            }
        }

        if (toggleRequested)
        {
            SetPaused(!isPaused);
        }
        else if (cancelRequested)
        {
            SetPaused(false);
        }
    }

    public void SetPaused(bool paused)
    {
        isPaused = paused;
        Time.timeScale = isPaused ? 0f : 1f;

        if (_menuRoot != null)
        {
            _menuRoot.SetActive(isPaused);
        }

        if (isPaused)
        {
            RefreshToggleLabels();
            if (EventSystem.current != null && _firstSelectedButton != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
                EventSystem.current.SetSelectedGameObject(_firstSelectedButton);
            }
        }
        else if (EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(null);
        }
    }

    public void Resume()
    {
        SetPaused(false);
    }

    public void ReturnToCheckpoint()
    {
        SetPaused(false);
        Checkpoint.RespawnAllPlayersToActiveCheckpoint();
    }

    public void ToggleSplitScreenSetting()
    {
        if (_coopCamera != null)
        {
            _coopCamera.EnableDynamicSplitScreen = !_coopCamera.EnableDynamicSplitScreen;
        }
        RefreshToggleLabels();
    }

    public void ToggleBowDrawStaminaSetting()
    {
        if (_shooters == null || _shooters.Length == 0)
        {
            _shooters = FindObjectsByType<PlayerArrowShooter>(FindObjectsSortMode.None);
        }

        if (_shooters.Length > 0)
        {
            bool nextState = !_shooters[0].ConsumeStaminaOnBowDraw;
            for (int i = 0; i < _shooters.Length; i++)
            {
                if (_shooters[i] != null)
                {
                    _shooters[i].ConsumeStaminaOnBowDraw = nextState;
                }
            }
        }
        RefreshToggleLabels();
    }

    public void OpenWorldMap()
    {
        AudioManager.Play(SfxType.UiClick);
        SetPaused(false);
        if (WorldMapUI.Instance != null)
        {
            WorldMapUI.Instance.SetMapOpen(true);
        }
    }

    public void OpenMainMenu()
    {
        AudioManager.Play(SfxType.UiClick);
        SetPaused(false);
        if (MainMenuController.Instance != null)
        {
            MainMenuController.Instance.OpenMenu();
        }
    }

    public void CycleSfxVolumeSetting()
    {
        AudioManager mgr = AudioManager.Instance;
        float next = mgr.SfxVolume + 0.25f;
        if (next > 1.05f) next = 0f;
        mgr.SfxVolume = Mathf.Clamp01(next);
        AudioManager.Play(SfxType.UiClick);
        RefreshToggleLabels();
    }

    public void ToggleSoloDevMode()
    {
        AudioManager.Play(SfxType.UiClick);
        if (SoloDevTester.Instance != null)
        {
            SoloDevTester.Instance.SetSoloMode(!SoloDevTester.Instance.IsSoloModeActive);
        }
        RefreshToggleLabels();
    }

    public void ToggleObjectLabelsSetting()
    {
        AudioManager.Play(SfxType.UiClick);
        WorldObjectLabel.ToggleGlobalLabels();
        RefreshToggleLabels();
    }

    public void RestartScene()
    {
        Time.timeScale = 1f;
        CoinPickup.ResetTotalCoins();
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    private void RefreshToggleLabels()
    {
        if (_splitScreenBtnText != null && _coopCamera != null)
        {
            _splitScreenBtnText.text = $"Dynamic Split-Screen: {(_coopCamera.EnableDynamicSplitScreen ? "ON" : "OFF")}";
        }

        if (_bowStaminaBtnText != null && _shooters != null && _shooters.Length > 0 && _shooters[0] != null)
        {
            _bowStaminaBtnText.text = $"Bow Draw Stamina: {(_shooters[0].ConsumeStaminaOnBowDraw ? "ON" : "OFF")}";
        }

        if (_sfxVolBtnText != null)
        {
            _sfxVolBtnText.text = $"SFX Volume: {Mathf.RoundToInt(AudioManager.Instance.SfxVolume * 100f)}%";
        }

        if (_soloDevBtnText != null && SoloDevTester.Instance != null)
        {
            _soloDevBtnText.text = $"Solo Dev Mode (F1): {(SoloDevTester.Instance.IsSoloModeActive ? "ON" : "OFF")}";
        }

        if (_labelsBtnText != null)
        {
            _labelsBtnText.text = $"Object Labels (F9): {(WorldObjectLabel.GlobalLabelsVisible ? "ON" : "OFF")}";
        }
    }

    private void EnsureEventSystem()
    {
        EventSystem es = FindFirstObjectByType<EventSystem>();
        if (es == null)
        {
            GameObject esObj = new GameObject("EventSystem");
            es = esObj.AddComponent<EventSystem>();
        }

        if (es.GetComponent<InputSystemUIInputModule>() == null)
        {
            es.gameObject.AddComponent<InputSystemUIInputModule>();
        }
    }

    private void BuildMenuUI()
    {
        GameObject canvasObj = new GameObject("PauseMenu_Canvas");
        canvasObj.transform.SetParent(transform, false);
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = canvasSortingOrder;

        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        canvasObj.AddComponent<GraphicRaycaster>();

        _menuRoot = new GameObject("PauseOverlay");
        _menuRoot.transform.SetParent(canvasObj.transform, false);
        RectTransform overlayRt = _menuRoot.AddComponent<RectTransform>();
        overlayRt.anchorMin = Vector2.zero;
        overlayRt.anchorMax = Vector2.one;
        overlayRt.offsetMin = Vector2.zero;
        overlayRt.offsetMax = Vector2.zero;
        Image overlayImg = _menuRoot.AddComponent<Image>();
        overlayImg.color = new Color(0.03f, 0.04f, 0.06f, 0.72f);

        GameObject box = new GameObject("MenuBox");
        box.transform.SetParent(_menuRoot.transform, false);
        RectTransform boxRt = box.AddComponent<RectTransform>();
        boxRt.anchorMin = new Vector2(0.5f, 0.5f);
        boxRt.anchorMax = new Vector2(0.5f, 0.5f);
        boxRt.sizeDelta = new Vector2(440f, 745f);
        Image boxImg = box.AddComponent<Image>();
        boxImg.color = new Color(0.11f, 0.13f, 0.18f, 0.96f);

        GameObject titleObj = new GameObject("Title");
        titleObj.transform.SetParent(box.transform, false);
        RectTransform titleRt = titleObj.AddComponent<RectTransform>();
        titleRt.anchorMin = new Vector2(0f, 1f);
        titleRt.anchorMax = new Vector2(1f, 1f);
        titleRt.pivot = new Vector2(0.5f, 1f);
        titleRt.anchoredPosition = new Vector2(0f, -20f);
        titleRt.sizeDelta = new Vector2(0f, 50f);
        Text titleTxt = titleObj.AddComponent<Text>();
        titleTxt.font = _font;
        titleTxt.text = "PAUSED";
        titleTxt.fontSize = 32;
        titleTxt.alignment = TextAnchor.MiddleCenter;
        titleTxt.color = Color.white;

        CreateButton(box.transform, "Resume", new Vector2(0f, -95f), Resume, out GameObject resumeBtn);
        _firstSelectedButton = resumeBtn;
        CreateButton(box.transform, "World Map (M)", new Vector2(0f, -160f), OpenWorldMap, out _);
        CreateButton(box.transform, "Return to Checkpoint", new Vector2(0f, -225f), ReturnToCheckpoint, out _);
        _splitScreenBtnText = CreateButton(box.transform, "Dynamic Split-Screen: ON", new Vector2(0f, -290f), ToggleSplitScreenSetting, out _);
        _bowStaminaBtnText = CreateButton(box.transform, "Bow Draw Stamina: ON", new Vector2(0f, -355f), ToggleBowDrawStaminaSetting, out _);
        _sfxVolBtnText = CreateButton(box.transform, "SFX Volume: 85%", new Vector2(0f, -420f), CycleSfxVolumeSetting, out _);
        _soloDevBtnText = CreateButton(box.transform, "Solo Dev Mode (F1): OFF", new Vector2(0f, -485f), ToggleSoloDevMode, out _);
        _labelsBtnText = CreateButton(box.transform, "Object Labels (F9): ON", new Vector2(0f, -550f), ToggleObjectLabelsSetting, out _);
        CreateButton(box.transform, "Main Menu / Controls", new Vector2(0f, -615f), OpenMainMenu, out _);
        CreateButton(box.transform, "Restart Scene", new Vector2(0f, -680f), RestartScene, out _);
    }

    private Text CreateButton(Transform parent, string label, Vector2 anchoredPos, UnityEngine.Events.UnityAction onClick, out GameObject buttonObj)
    {
        buttonObj = new GameObject($"Btn_{label}");
        buttonObj.transform.SetParent(parent, false);
        RectTransform rt = buttonObj.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = new Vector2(360f, 50f);

        Image img = buttonObj.AddComponent<Image>();
        img.color = new Color(0.22f, 0.27f, 0.36f, 1f);

        Button btn = buttonObj.AddComponent<Button>();
        ColorBlock cb = btn.colors;
        cb.highlightedColor = new Color(0.32f, 0.42f, 0.56f, 1f);
        cb.selectedColor = new Color(0.36f, 0.50f, 0.68f, 1f);
        cb.pressedColor = new Color(0.18f, 0.24f, 0.33f, 1f);
        btn.colors = cb;
        btn.onClick.AddListener(onClick);

        GameObject txtObj = new GameObject("Text");
        txtObj.transform.SetParent(buttonObj.transform, false);
        RectTransform txtRt = txtObj.AddComponent<RectTransform>();
        txtRt.anchorMin = Vector2.zero;
        txtRt.anchorMax = Vector2.one;
        txtRt.offsetMin = Vector2.zero;
        txtRt.offsetMax = Vector2.zero;

        Text txt = txtObj.AddComponent<Text>();
        txt.font = _font;
        txt.text = label;
        txt.fontSize = 20;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.color = Color.white;
        return txt;
    }
}
