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
    private Text _titleText;
    private Text _resumeBtnText;
    private Text _mapBtnText;
    private Text _checkpointBtnText;
    private Text _splitScreenBtnText;
    private Text _bowStaminaBtnText;
    private Text _sfxVolBtnText;
    private Text _languageBtnText;
    private Text _soloDevBtnText;
    private Text _labelsBtnText;
    private Text _saveBtnText;
    private Text _visibilityBtnText;
    private Text _mainMenuBtnText;
    private Text _restartBtnText;
    private Font _font;

    private CoopSplitScreenCamera _coopCamera;
    private PlayerArrowShooter[] _shooters;
    private DynamicVisibility2D _dynamicVisibility;

    public bool IsPaused => isPaused;

    private void Awake()
    {
        _font = GameFontUtility.GetSemiBold();
        _coopCamera = FindFirstObjectByType<CoopSplitScreenCamera>();
        _shooters = FindObjectsByType<PlayerArrowShooter>(FindObjectsSortMode.None);
        _dynamicVisibility = FindFirstObjectByType<DynamicVisibility2D>();

        EnsureEventSystem();
        BuildMenuUI();
        LocalizationManager.OnLanguageChanged += HandleLanguageChanged;
        RefreshToggleLabels();
        SetPaused(false);
    }

    private void OnDestroy()
    {
        LocalizationManager.OnLanguageChanged -= HandleLanguageChanged;
        if (Time.timeScale == 0f)
        {
            Time.timeScale = 1f;
        }
    }

    private void HandleLanguageChanged(GameLanguage _)
    {
        RefreshToggleLabels();
    }

    public void CycleLanguageSetting()
    {
        AudioManager.Play(SfxType.UiClick);
        LocalizationManager.CycleLanguage();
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

    public void SaveCurrentGame()
    {
        if (SaveGameManager.HasActiveSaveSlot)
        {
            SaveGameManager.SaveCurrentSlot(showVisualIndicator: true, playSfx: true);
        }
        else
        {
            AudioManager.Play(SfxType.ShopDenied);
            GameBannerUI.ShowBanner(L.Get("banner.dev_session_title"), L.Get("banner.dev_session_sub"), new Color(1f, 0.72f, 0.30f, 1f), 2.8f);
        }
        RefreshToggleLabels();
    }

    public void ToggleDynamicVisibilitySetting()
    {
        AudioManager.Play(SfxType.UiClick);
        if (_dynamicVisibility == null) _dynamicVisibility = FindFirstObjectByType<DynamicVisibility2D>();
        if (_dynamicVisibility != null)
        {
            _dynamicVisibility.EnableDynamicVisibility = !_dynamicVisibility.EnableDynamicVisibility;
        }
        RefreshToggleLabels();
    }

    public void OpenMainMenu()
    {
        AudioManager.Play(SfxType.UiClick);
        if (SaveGameManager.HasActiveSaveSlot)
        {
            SaveGameManager.SaveCurrentSlot(showVisualIndicator: true, playSfx: false);
        }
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
        string onTxt = L.Get("common.on");
        string offTxt = L.Get("common.off");

        if (_titleText != null) _titleText.text = L.Get("pause.title");
        if (_resumeBtnText != null) _resumeBtnText.text = L.Get("pause.resume");
        if (_mapBtnText != null) _mapBtnText.text = L.Get("pause.world_map");
        if (_checkpointBtnText != null) _checkpointBtnText.text = L.Get("pause.checkpoint");
        if (_mainMenuBtnText != null) _mainMenuBtnText.text = L.Get("pause.main_menu");
        if (_restartBtnText != null) _restartBtnText.text = L.Get("pause.restart");

        if (_splitScreenBtnText != null && _coopCamera != null)
        {
            _splitScreenBtnText.text = L.Format("pause.split_screen", _coopCamera.EnableDynamicSplitScreen ? onTxt : offTxt);
        }

        if (_bowStaminaBtnText != null && _shooters != null && _shooters.Length > 0 && _shooters[0] != null)
        {
            _bowStaminaBtnText.text = L.Format("pause.bow_stamina", _shooters[0].ConsumeStaminaOnBowDraw ? onTxt : offTxt);
        }

        if (_sfxVolBtnText != null)
        {
            _sfxVolBtnText.text = L.Format("pause.sfx_vol", Mathf.RoundToInt(AudioManager.Instance.SfxVolume * 100f));
        }

        if (_languageBtnText != null)
        {
            _languageBtnText.text = L.Format("common.language_btn", LocalizationManager.CurrentLanguageDisplayName);
        }

        if (_soloDevBtnText != null && SoloDevTester.Instance != null)
        {
            _soloDevBtnText.text = L.Format("pause.solo_dev", SoloDevTester.Instance.IsSoloModeActive ? onTxt : offTxt);
        }

        if (_labelsBtnText != null)
        {
            _labelsBtnText.text = L.Format("pause.labels", WorldObjectLabel.GlobalLabelsVisible ? onTxt : offTxt);
        }

        if (_saveBtnText != null)
        {
            _saveBtnText.text = SaveGameManager.HasActiveSaveSlot
                ? L.Format("pause.save_slot", SaveGameManager.ActiveSlotIndex)
                : L.Get("pause.save_dev");
        }

        if (_visibilityBtnText != null)
        {
            if (_dynamicVisibility == null) _dynamicVisibility = FindFirstObjectByType<DynamicVisibility2D>();
            bool visOn = _dynamicVisibility != null && _dynamicVisibility.EnableDynamicVisibility;
            _visibilityBtnText.text = L.Format("pause.visibility", visOn ? onTxt : offTxt);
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
        boxRt.sizeDelta = new Vector2(450f, 890f);
        Image boxImg = box.AddComponent<Image>();
        boxImg.color = new Color(0.11f, 0.13f, 0.18f, 0.96f);

        GameObject titleObj = new GameObject("Title");
        titleObj.transform.SetParent(box.transform, false);
        RectTransform titleRt = titleObj.AddComponent<RectTransform>();
        titleRt.anchorMin = new Vector2(0f, 1f);
        titleRt.anchorMax = new Vector2(1f, 1f);
        titleRt.pivot = new Vector2(0.5f, 1f);
        titleRt.anchoredPosition = new Vector2(0f, -14f);
        titleRt.sizeDelta = new Vector2(0f, 44f);
        _titleText = titleObj.AddComponent<Text>();
        _titleText.font = GameFontUtility.GetBold();
        _titleText.text = L.Get("pause.title");
        _titleText.fontSize = 30;
        _titleText.alignment = TextAnchor.MiddleCenter;
        _titleText.color = Color.white;

        _resumeBtnText = CreateButton(box.transform, "Resume", new Vector2(0f, -72f), Resume, out GameObject resumeBtn);
        _firstSelectedButton = resumeBtn;
        _saveBtnText = CreateButton(box.transform, "Save Game", new Vector2(0f, -130f), SaveCurrentGame, out _);
        _mapBtnText = CreateButton(box.transform, "World Map", new Vector2(0f, -188f), OpenWorldMap, out _);
        _checkpointBtnText = CreateButton(box.transform, "Checkpoint", new Vector2(0f, -246f), ReturnToCheckpoint, out _);
        _languageBtnText = CreateButton(box.transform, "Language", new Vector2(0f, -304f), CycleLanguageSetting, out _);
        _splitScreenBtnText = CreateButton(box.transform, "SplitScreen", new Vector2(0f, -362f), ToggleSplitScreenSetting, out _);
        _visibilityBtnText = CreateButton(box.transform, "Visibility", new Vector2(0f, -420f), ToggleDynamicVisibilitySetting, out _);
        _bowStaminaBtnText = CreateButton(box.transform, "BowStamina", new Vector2(0f, -478f), ToggleBowDrawStaminaSetting, out _);
        _sfxVolBtnText = CreateButton(box.transform, "SfxVol", new Vector2(0f, -536f), CycleSfxVolumeSetting, out _);
        _soloDevBtnText = CreateButton(box.transform, "SoloDev", new Vector2(0f, -594f), ToggleSoloDevMode, out _);
        _labelsBtnText = CreateButton(box.transform, "Labels", new Vector2(0f, -652f), ToggleObjectLabelsSetting, out _);
        _mainMenuBtnText = CreateButton(box.transform, "MainMenu", new Vector2(0f, -710f), OpenMainMenu, out _);
        _restartBtnText = CreateButton(box.transform, "Restart", new Vector2(0f, -768f), RestartScene, out _);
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
