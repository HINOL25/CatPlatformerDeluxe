using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// Menu Główne gry (Start Screen Overlay) z wyborem trybu sterowania:
/// 1) Dzielona klawiatura (Shared Keyboard: WASD + Strzałki),
/// 2) Klawiatura + Kontroler (z możliwością zamiany kto trzyma pada: P1 lub P2),
/// 3) Dwa kontrolery (Pad #1 + Pad #2 z podglądem na żywo wykrytych padów),
/// 4) Furtka na Online / LAN Co-op (panel Host LAN / Join IP podpięty pod ICoopNetworkTransport)
/// oraz szybką regulacją głośności AudioManager (Master / SFX / Music).
///
/// JAK DZIAŁA:
/// - Gdy 'showMenuOnStart' == true, w Start() otwiera pełnoekranowe Menu Główne i zatrzymuje czas gry (Time.timeScale = 0).
/// - Po kliknięciu 'PLAY' zapisuje i aplikuje konfigurację do graczy (CoopSessionConfig.ApplyToScenePlayers()) i wznawia grę.
/// - Obsługuje mysz, klawiaturę oraz nawigację kontrolerem (EventSystem.SetSelectedGameObject).
/// - Można do niego wrócić w dowolnym momencie z Menu Pauzy (PauseMenuController -> "Main Menu / Controls").
///
/// JAK EDYTOWAĆ:
/// - Jeśli podczas szybkiego testowania poziomów w Edytorze chcesz pomijać Menu Główne, odznacz 'Show Menu On Start' na obiekcie GameUI!
/// - Gdy dodasz w przyszłości bibliotekę sieciową (Netcode / Mirror / FishNet), podepnij ją pod CoopSessionConfig.RegisteredNetworkTransport.
/// </summary>
public class MainMenuController : MonoBehaviour
{
    public static MainMenuController Instance { get; private set; }
    public static bool IsMenuOpen => Instance != null && Instance._isOpen;

    [Header("Ustawienia Menu Głównego")]
    [Tooltip("Jeśli true, Menu Główne pojawia się od razu po uruchomieniu gry (odznacz podczas szybkich testów poziomu).")]
    [SerializeField] private bool showMenuOnStart = true;

    [SerializeField] private int canvasSortingOrder = 45;

    private Font _font;
    private Font _boldFont;
    private GameObject _rootPanel;
    private GameObject _mainPage;
    private GameObject _slotsPage;
    private GameObject _lanPage;
    private GameObject _confirmDeleteOverlay;
    private GameObject _playButtonObj;
    private GameObject _firstSlotButtonObj;
    private Text _confirmDeleteText;
    private int _pendingDeleteSlot = -1;

    private readonly Text[] _slotTitleTexts = new Text[SaveGameManager.SlotCount];
    private readonly Text[] _slotDetailTexts = new Text[SaveGameManager.SlotCount];
    private readonly Text[] _slotActionTexts = new Text[SaveGameManager.SlotCount];
    private readonly Image[] _slotActionBgs = new Image[SaveGameManager.SlotCount];
    private readonly GameObject[] _slotDeleteButtons = new GameObject[SaveGameManager.SlotCount];
    private readonly Text[] _slotDeleteTexts = new Text[SaveGameManager.SlotCount];

    private Image _btnSharedBg;
    private Image _btnKeyPadBg;
    private Image _btnTwoPadsBg;
    private Image _btnRemotePlayBg;
    private Button _swapKeyPadBtn;
    private Text _swapKeyPadBtnText;

    private Text _subtitleText;
    private Text _sectionControlsText;
    private Text _btnRemotePlayText;
    private Text _btnSharedText;
    private Text _btnKeyPadText;
    private Text _btnTwoPadsText;
    private Text _sectionAudioText;
    private Text _languageBtnText;
    private Text _playBtnText;
    private Text _steamMenuBtnText;
    private Text _quitBtnText;

    private Text _slotsTitleText;
    private Text _slotsSubText;
    private Text _quickResumeBtnText;
    private Text _slotsBackBtnText;
    private Text _confirmTitleText;
    private Text _confirmYesText;
    private Text _confirmNoText;

    private Text _lanTitleText;
    private Text _lanSubText;
    private Text _rptHeaderText;
    private Text _btnStartRptText;
    private Text _btnInviteRptText;
    private Text _onlineHeaderText;
    private Text _ipLabelText;
    private Text _portLabelText;
    private Text _btnSteamLobbyText;
    private Text _btnHostLanText;
    private Text _btnJoinLanText;
    private Text _btnLanBackText;

    private Text _padStatusText;
    private Text _summaryText;
    private Text _masterVolText;
    private Text _sfxVolText;
    private Text _musicVolText;

    private InputField _lanIpInput;
    private InputField _lanPortInput;
    private Text _lanStatusText;

    private bool _isOpen;
    private int _lastGamepadCount = -1;

    private readonly Color _normalBtnColor = new Color(0.20f, 0.25f, 0.34f, 1f);
    private readonly Color _selectedBtnColor = new Color(0.18f, 0.56f, 0.42f, 1f);
    private readonly Color _accentPlayColor = new Color(0.20f, 0.68f, 0.36f, 1f);

    private void Awake()
    {
        Instance = this;
        _font = GameFontUtility.GetSemiBold();
        _boldFont = GameFontUtility.GetBold();
        CoopSessionConfig.LoadSavedSettings();
        EnsureEventSystem();
        BuildMenuUI();
        LocalizationManager.OnLanguageChanged += HandleLanguageChanged;
        ApplyLocalization();
    }

    private void Start()
    {
        CoopSessionConfig.ApplyToScenePlayers();

        if (SaveGameManager.SkipMainMenuOnNextLoad)
        {
            SaveGameManager.SkipMainMenuOnNextLoad = false;
            CloseMenu(applyAndResume: false);
            return;
        }

        if (showMenuOnStart)
        {
            OpenMenu();
        }
        else
        {
            CloseMenu(applyAndResume: false);
        }
    }

    private void OnDestroy()
    {
        LocalizationManager.OnLanguageChanged -= HandleLanguageChanged;
        if (Instance == this) Instance = null;
        if (_isOpen && Time.timeScale == 0f) Time.timeScale = 1f;
    }

    private void HandleLanguageChanged(GameLanguage _)
    {
        ApplyLocalization();
        RefreshUI();
        RefreshSlotsUI();
    }

    private void CycleLanguageClicked()
    {
        AudioManager.Play(SfxType.UiClick);
        LocalizationManager.CycleLanguage();
    }

    private void Update()
    {
        if (!_isOpen) return;

        int padCount = Gamepad.all.Count;
        if (padCount != _lastGamepadCount)
        {
            _lastGamepadCount = padCount;
            RefreshUI();
        }
    }

    public void OpenMenu()
    {
        _isOpen = true;
        Time.timeScale = 0f;

        if (_rootPanel != null) _rootPanel.SetActive(true);
        ShowMainPage();
        RefreshUI();

        if (EventSystem.current != null && _playButtonObj != null)
        {
            EventSystem.current.SetSelectedGameObject(null);
            EventSystem.current.SetSelectedGameObject(_playButtonObj);
        }
    }

    public void CloseMenu(bool applyAndResume = true)
    {
        _isOpen = false;
        if (_rootPanel != null) _rootPanel.SetActive(false);

        if (applyAndResume)
        {
            CoopSessionConfig.SaveSettings();
            CoopSessionConfig.ApplyToScenePlayers();
            Time.timeScale = 1f;
        }
    }

    private void OnPlayClicked()
    {
        AudioManager.Play(SfxType.UiClick);
        CoopSessionConfig.NetworkMode = CoopSessionConfig.InputMode == CoopInputMode.SteamRemotePlayAuto
            ? CoopNetworkMode.SteamRemotePlayTogether
            : CoopNetworkMode.Local;
        CoopSessionConfig.SaveSettings();
        CoopSessionConfig.ApplyToScenePlayers();
        ShowSlotsPage();
    }

    private void OnLaunchRemotePlayTogetherClicked()
    {
        AudioManager.Play(SfxType.UiClick);
        CoopSessionConfig.InputMode = CoopInputMode.SteamRemotePlayAuto;
        CoopSessionConfig.NetworkMode = CoopNetworkMode.SteamRemotePlayTogether;
        CoopSessionConfig.SaveSettings();
        CoopSessionConfig.ApplyToScenePlayers();
        ShowSlotsPage();
    }

    private void OnInviteRemotePlayFriendClicked()
    {
        AudioManager.Play(SfxType.UiClick);
        CoopNet.SteamBridge.OpenRemotePlayInviteOverlay();
        RefreshLanStatus(CoopNet.SteamBridge.LastStatusMessage);
    }

    private void OnHostSteamLobbyClicked()
    {
        AudioManager.Play(SfxType.UiClick);
        CoopSessionConfig.NetworkMode = CoopNetworkMode.SteamOnlineHost;
        CoopNet.LocalOwnedPlayerNumber = 1;
        CoopSessionConfig.SaveSettings();

        if (CoopSessionConfig.RegisteredNetworkTransport != null && CoopSessionConfig.RegisteredNetworkTransport.StartSteamLobbyHost(2))
        {
            RefreshLanStatus(CoopSessionConfig.RegisteredNetworkTransport.StatusMessage);
            ShowSlotsPage();
        }
        else
        {
            CoopNet.SteamBridge.CreateSteamLobby(2);
            RefreshLanStatus(CoopNet.SteamBridge.LastStatusMessage);
        }
    }

    private void ShowSlotsPage()
    {
        if (_mainPage != null) _mainPage.SetActive(false);
        if (_lanPage != null) _lanPage.SetActive(false);
        if (_confirmDeleteOverlay != null) _confirmDeleteOverlay.SetActive(false);
        if (_slotsPage != null) _slotsPage.SetActive(true);
        RefreshSlotsUI();

        if (EventSystem.current != null && _firstSlotButtonObj != null)
        {
            EventSystem.current.SetSelectedGameObject(null);
            EventSystem.current.SetSelectedGameObject(_firstSlotButtonObj);
        }
    }

    private void OnSlotPlayClicked(int slotIndex)
    {
        AudioManager.Play(SfxType.UiClick);
        if (SaveGameManager.SlotExists(slotIndex))
        {
            SaveGameManager.LoadSlot(slotIndex);
        }
        else
        {
            SaveGameManager.StartNewGameInSlot(slotIndex);
        }
    }

    private void OnSlotDeleteRequested(int slotIndex)
    {
        if (!SaveGameManager.SlotExists(slotIndex)) return;
        AudioManager.Play(SfxType.UiClick);
        _pendingDeleteSlot = slotIndex;
        if (_confirmDeleteText != null)
        {
            _confirmDeleteText.text = L.Format("slots.confirm_body", slotIndex);
        }
        if (_confirmDeleteOverlay != null) _confirmDeleteOverlay.SetActive(true);
    }

    private void OnConfirmDeleteSlot()
    {
        AudioManager.Play(SfxType.UiClick);
        if (_pendingDeleteSlot >= 1)
        {
            SaveGameManager.DeleteSlot(_pendingDeleteSlot);
            _pendingDeleteSlot = -1;
        }
        if (_confirmDeleteOverlay != null) _confirmDeleteOverlay.SetActive(false);
        RefreshSlotsUI();
    }

    private void OnCancelDeleteSlot()
    {
        AudioManager.Play(SfxType.UiClick);
        _pendingDeleteSlot = -1;
        if (_confirmDeleteOverlay != null) _confirmDeleteOverlay.SetActive(false);
    }

    private void OnQuickResumeUnsavedClicked()
    {
        AudioManager.Play(SfxType.UiClick);
        CloseMenu(applyAndResume: true);
    }

    private void RefreshSlotsUI()
    {
        for (int i = 0; i < SaveGameManager.SlotCount; i++)
        {
            int slotNum = i + 1;
            SaveSlotData data = SaveGameManager.PeekSlot(slotNum);
            bool exists = data != null;

            if (_slotTitleTexts[i] != null)
            {
                _slotTitleTexts[i].text = exists
                    ? L.Format("slots.header_used", slotNum, data.completionPercent)
                    : L.Format("slots.header_empty", slotNum);
                _slotTitleTexts[i].color = exists
                    ? new Color(1f, 0.92f, 0.50f, 1f)
                    : new Color(0.75f, 0.80f, 0.88f, 1f);
            }

            if (_slotDetailTexts[i] != null)
            {
                if (exists)
                {
                    string powers = BuildPowersSummary(data);
                    int disc = data.discoveredRoomIds != null ? data.discoveredRoomIds.Count : 0;
                    int totRooms = Mathf.Max(disc, data.totalRoomCount);
                    _slotDetailTexts[i].text = L.Format("slots.details",
                        SaveGameManager.FormatPlayTime(data.playTimeSeconds),
                        data.totalCoins, disc, totRooms, data.deathCount, powers, data.lastSavedIso);
                }
                else
                {
                    _slotDetailTexts[i].text = L.Get("slots.empty_desc");
                }
            }

            if (_slotActionTexts[i] != null)
            {
                _slotActionTexts[i].text = exists ? L.Get("slots.continue") : L.Get("slots.new_game");
            }

            if (_slotDeleteTexts[i] != null)
            {
                _slotDeleteTexts[i].text = L.Get("slots.delete");
            }

            if (_slotActionBgs[i] != null)
            {
                _slotActionBgs[i].color = exists ? _accentPlayColor : new Color(0.22f, 0.44f, 0.72f, 1f);
            }

            if (_slotDeleteButtons[i] != null)
            {
                _slotDeleteButtons[i].SetActive(exists);
            }
        }
    }

    private static string BuildPowersSummary(SaveSlotData data)
    {
        var list = new System.Collections.Generic.List<string>();
        if (data.wallJumpUnlocked) list.Add("WallJump");
        if (data.doubleJumpUnlocked) list.Add("DoubleJump");
        if (data.dashUnlocked) list.Add("Dash");
        if (data.fireArrowUnlocked) list.Add("Fire");
        if (data.heavyArrowUnlocked) list.Add("Heavy");
        if (data.grappleArrowUnlocked) list.Add("Grapple");
        if (data.armorPiercingArrowUnlocked) list.Add("Piercing");
        return list.Count > 0 ? string.Join(", ", list) : L.Get("slots.powers_none");
    }

    private void SelectInputMode(CoopInputMode mode)
    {
        AudioManager.Play(SfxType.UiClick);
        CoopSessionConfig.InputMode = mode;
        CoopSessionConfig.SaveSettings();
        CoopSessionConfig.ApplyToScenePlayers();
        RefreshUI();
    }

    private void ToggleSwapKeyboardAndGamepad()
    {
        AudioManager.Play(SfxType.UiClick);
        CoopSessionConfig.SwapKeyboardAndGamepad = !CoopSessionConfig.SwapKeyboardAndGamepad;
        CoopSessionConfig.SaveSettings();
        CoopSessionConfig.ApplyToScenePlayers();
        RefreshUI();
    }

    private void CycleMasterVolume()
    {
        AudioManager.Play(SfxType.UiClick);
        AudioManager mgr = AudioManager.Instance;
        float next = mgr.MasterVolume + 0.25f;
        if (next > 1.05f) next = 0f;
        mgr.MasterVolume = Mathf.Clamp01(next);
        RefreshUI();
    }

    private void CycleSfxVolume()
    {
        AudioManager mgr = AudioManager.Instance;
        float next = mgr.SfxVolume + 0.25f;
        if (next > 1.05f) next = 0f;
        mgr.SfxVolume = Mathf.Clamp01(next);
        AudioManager.Play(SfxType.UiClick);
        RefreshUI();
    }

    private void CycleMusicVolume()
    {
        AudioManager.Play(SfxType.UiClick);
        AudioManager mgr = AudioManager.Instance;
        float next = mgr.MusicVolume + 0.25f;
        if (next > 1.05f) next = 0f;
        mgr.MusicVolume = Mathf.Clamp01(next);
        RefreshUI();
    }

    private void ShowMainPage()
    {
        if (_mainPage != null) _mainPage.SetActive(true);
        if (_slotsPage != null) _slotsPage.SetActive(false);
        if (_lanPage != null) _lanPage.SetActive(false);
        if (_confirmDeleteOverlay != null) _confirmDeleteOverlay.SetActive(false);
    }

    private void ShowLanPage()
    {
        AudioManager.Play(SfxType.UiClick);
        if (_mainPage != null) _mainPage.SetActive(false);
        if (_slotsPage != null) _slotsPage.SetActive(false);
        if (_lanPage != null) _lanPage.SetActive(true);
        RefreshLanStatus(CoopNet.SteamBridge.LastStatusMessage);
    }

    private void OnHostLanClicked()
    {
        AudioManager.Play(SfxType.UiClick);
        ReadLanInputs();
        CoopSessionConfig.NetworkMode = CoopNetworkMode.LanHost;
        CoopSessionConfig.SaveSettings();

        if (CoopSessionConfig.RegisteredNetworkTransport != null)
        {
            bool ok = CoopSessionConfig.RegisteredNetworkTransport.StartLanHost(CoopSessionConfig.LanPort);
            RefreshLanStatus(CoopSessionConfig.RegisteredNetworkTransport.StatusMessage);
            if (ok) CloseMenu(applyAndResume: true);
        }
        else
        {
            RefreshLanStatus($"[LAN Stub] Host config saved (Port {CoopSessionConfig.LanPort}). Connect a network library to ICoopNetworkTransport to enable live LAN play.");
        }
    }

    private void OnJoinLanClicked()
    {
        AudioManager.Play(SfxType.UiClick);
        ReadLanInputs();
        CoopSessionConfig.NetworkMode = CoopNetworkMode.LanClient;
        CoopSessionConfig.SaveSettings();

        if (CoopSessionConfig.RegisteredNetworkTransport != null)
        {
            bool ok = CoopSessionConfig.RegisteredNetworkTransport.JoinLanHost(CoopSessionConfig.LanIpAddress, CoopSessionConfig.LanPort);
            RefreshLanStatus(CoopSessionConfig.RegisteredNetworkTransport.StatusMessage);
            if (ok) CloseMenu(applyAndResume: true);
        }
        else
        {
            RefreshLanStatus($"[LAN Stub] Target saved ({CoopSessionConfig.LanIpAddress}:{CoopSessionConfig.LanPort}). Connect a network library to ICoopNetworkTransport to join LAN.");
        }
    }

    private void ReadLanInputs()
    {
        if (_lanIpInput != null && !string.IsNullOrWhiteSpace(_lanIpInput.text))
        {
            CoopSessionConfig.LanIpAddress = _lanIpInput.text.Trim();
        }
        if (_lanPortInput != null && ushort.TryParse(_lanPortInput.text.Trim(), out ushort parsedPort))
        {
            CoopSessionConfig.LanPort = parsedPort;
        }
    }

    private void OnQuitClicked()
    {
        AudioManager.Play(SfxType.UiClick);
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void RefreshLanStatus(string msg)
    {
        if (_lanStatusText != null) _lanStatusText.text = msg;
    }

    private void ApplyLocalization()
    {
        if (_subtitleText != null) _subtitleText.text = L.Get("menu.subtitle");
        if (_sectionControlsText != null) _sectionControlsText.text = L.Get("menu.select_controls");
        if (_btnRemotePlayText != null) _btnRemotePlayText.text = L.Get("menu.mode_remote_play");
        if (_btnSharedText != null) _btnSharedText.text = L.Get("menu.mode_shared_kb");
        if (_btnKeyPadText != null) _btnKeyPadText.text = L.Get("menu.mode_kb_pad");
        if (_btnTwoPadsText != null) _btnTwoPadsText.text = L.Get("menu.mode_two_pads");
        if (_sectionAudioText != null) _sectionAudioText.text = L.Get("menu.audio_section");
        if (_languageBtnText != null) _languageBtnText.text = L.Format("common.language_btn", LocalizationManager.CurrentLanguageDisplayName);
        if (_playBtnText != null) _playBtnText.text = L.Get("menu.play_coop");
        if (_steamMenuBtnText != null) _steamMenuBtnText.text = L.Get("menu.steam_online");
        if (_quitBtnText != null) _quitBtnText.text = L.Get("menu.quit");

        if (_slotsTitleText != null) _slotsTitleText.text = L.Get("slots.title");
        if (_slotsSubText != null) _slotsSubText.text = L.Get("slots.subtitle");
        if (_quickResumeBtnText != null) _quickResumeBtnText.text = L.Get("slots.resume_current");
        if (_slotsBackBtnText != null) _slotsBackBtnText.text = L.Get("common.back");
        if (_confirmTitleText != null) _confirmTitleText.text = L.Get("slots.confirm_title");
        if (_confirmYesText != null) _confirmYesText.text = L.Get("slots.confirm_yes");
        if (_confirmNoText != null) _confirmNoText.text = L.Get("common.cancel");
        if (_pendingDeleteSlot >= 1 && _confirmDeleteText != null) _confirmDeleteText.text = L.Format("slots.confirm_body", _pendingDeleteSlot);

        if (_lanTitleText != null) _lanTitleText.text = L.Get("steam.title");
        if (_lanSubText != null) _lanSubText.text = L.Get("steam.sub");
        if (_rptHeaderText != null) _rptHeaderText.text = L.Get("steam.rpt_header");
        if (_btnStartRptText != null) _btnStartRptText.text = L.Get("steam.start_rpt");
        if (_btnInviteRptText != null) _btnInviteRptText.text = L.Get("steam.invite_friend");
        if (_onlineHeaderText != null) _onlineHeaderText.text = L.Get("steam.online_header");
        if (_ipLabelText != null) _ipLabelText.text = L.Get("steam.host_ip");
        if (_portLabelText != null) _portLabelText.text = L.Get("steam.lan_port");
        if (_btnSteamLobbyText != null) _btnSteamLobbyText.text = L.Get("steam.host_lobby");
        if (_btnHostLanText != null) _btnHostLanText.text = L.Get("steam.host_lan");
        if (_btnJoinLanText != null) _btnJoinLanText.text = L.Get("steam.join_lan");
        if (_btnLanBackText != null) _btnLanBackText.text = L.Get("steam.back_main");
    }

    private void RefreshUI()
    {
        CoopInputMode mode = CoopSessionConfig.InputMode;
        if (_btnSharedBg != null) _btnSharedBg.color = mode == CoopInputMode.SharedKeyboard ? _selectedBtnColor : _normalBtnColor;
        if (_btnKeyPadBg != null) _btnKeyPadBg.color = mode == CoopInputMode.KeyboardAndGamepad ? _selectedBtnColor : _normalBtnColor;
        if (_btnTwoPadsBg != null) _btnTwoPadsBg.color = mode == CoopInputMode.TwoGamepads ? _selectedBtnColor : _normalBtnColor;
        if (_btnRemotePlayBg != null) _btnRemotePlayBg.color = mode == CoopInputMode.SteamRemotePlayAuto ? _selectedBtnColor : _normalBtnColor;

        if (_swapKeyPadBtn != null)
        {
            bool showSwap = mode == CoopInputMode.KeyboardAndGamepad || (mode == CoopInputMode.SteamRemotePlayAuto && Gamepad.all.Count == 1);
            _swapKeyPadBtn.gameObject.SetActive(showSwap);
            if (_swapKeyPadBtnText != null)
            {
                _swapKeyPadBtnText.text = !CoopSessionConfig.SwapKeyboardAndGamepad
                    ? L.Get("menu.swap_p1_kb")
                    : L.Get("menu.swap_p1_pad");
            }
        }

        int pads = Gamepad.all.Count;
        if (_padStatusText != null)
        {
            bool needsPad = (mode == CoopInputMode.TwoGamepads && pads < 2) || (mode == CoopInputMode.KeyboardAndGamepad && pads < 1);
            _padStatusText.text = needsPad ? L.Format("menu.pads_need", pads) : L.Format("menu.pads_ready", pads);
            _padStatusText.color = !needsPad
                ? new Color(0.45f, 0.95f, 0.60f, 1f)
                : new Color(1f, 0.78f, 0.32f, 1f);
        }

        if (_summaryText != null)
        {
            _summaryText.text = CoopSessionConfig.GetReadableControlSummary();
        }

        AudioManager mgr = AudioManager.Instance;
        if (_masterVolText != null) _masterVolText.text = L.Format("menu.vol_master", Mathf.RoundToInt(mgr.MasterVolume * 100f));
        if (_sfxVolText != null) _sfxVolText.text = L.Format("menu.vol_sfx", Mathf.RoundToInt(mgr.SfxVolume * 100f));
        if (_musicVolText != null) _musicVolText.text = L.Format("menu.vol_music", Mathf.RoundToInt(mgr.MusicVolume * 100f));
        if (_languageBtnText != null) _languageBtnText.text = L.Format("common.language_btn", LocalizationManager.CurrentLanguageDisplayName);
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
        GameObject canvasObj = new GameObject("MainMenu_Canvas");
        canvasObj.transform.SetParent(transform, false);
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = canvasSortingOrder;

        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasObj.AddComponent<GraphicRaycaster>();

        _rootPanel = CreatePanel(canvasObj.transform, "MainMenuBackdrop", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.04f, 0.05f, 0.09f, 0.94f));

        // --- Strona główna ---
        _mainPage = CreatePanel(_rootPanel.transform, "MainCard", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(920f, 820f), new Color(0.10f, 0.12f, 0.18f, 0.98f));

        Text mainTitle = CreateLabel(_mainPage.transform, "Title", "KURO & SHIRO STRIKE BACK", 42, new Vector2(0f, -22f), new Vector2(860f, 56f), Color.white);
        mainTitle.font = _boldFont;
        _subtitleText = CreateLabel(_mainPage.transform, "Subtitle", "", 18, new Vector2(0f, -74f), new Vector2(860f, 28f), new Color(0.72f, 0.82f, 0.96f, 1f));

        _sectionControlsText = CreateLabel(_mainPage.transform, "SectionControls", "", 20, new Vector2(0f, -118f), new Vector2(820f, 28f), new Color(1f, 0.90f, 0.50f, 1f));

        CreateButton(_mainPage.transform, "Btn_RemotePlay", "", new Vector2(0f, -154f), new Vector2(700f, 48f), _normalBtnColor, () => SelectInputMode(CoopInputMode.SteamRemotePlayAuto), out _btnRemotePlayBg, out _btnRemotePlayText);
        CreateButton(_mainPage.transform, "Btn_SharedKeyboard", "", new Vector2(0f, -210f), new Vector2(700f, 48f), _normalBtnColor, () => SelectInputMode(CoopInputMode.SharedKeyboard), out _btnSharedBg, out _btnSharedText);
        CreateButton(_mainPage.transform, "Btn_KeyPad", "", new Vector2(0f, -266f), new Vector2(700f, 48f), _normalBtnColor, () => SelectInputMode(CoopInputMode.KeyboardAndGamepad), out _btnKeyPadBg, out _btnKeyPadText);
        CreateButton(_mainPage.transform, "Btn_TwoPads", "", new Vector2(0f, -322f), new Vector2(700f, 48f), _normalBtnColor, () => SelectInputMode(CoopInputMode.TwoGamepads), out _btnTwoPadsBg, out _btnTwoPadsText);

        GameObject swapObj = CreateButton(_mainPage.transform, "Btn_SwapRoles", "", new Vector2(0f, -380f), new Vector2(560f, 38f), new Color(0.26f, 0.30f, 0.42f, 1f), ToggleSwapKeyboardAndGamepad, out _, out _swapKeyPadBtnText);
        _swapKeyPadBtn = swapObj.GetComponent<Button>();

        _padStatusText = CreateLabel(_mainPage.transform, "PadStatus", "", 17, new Vector2(0f, -428f), new Vector2(840f, 26f), Color.white);
        _summaryText = CreateLabel(_mainPage.transform, "ControlSummary", "", 15, new Vector2(0f, -458f), new Vector2(860f, 28f), new Color(0.84f, 0.88f, 0.94f, 1f));

        // Audio + Wybór Języka (PL / EN / DE)
        _sectionAudioText = CreateLabel(_mainPage.transform, "SectionAudio", "", 18, new Vector2(0f, -504f), new Vector2(820f, 26f), new Color(0.75f, 0.88f, 1f, 1f));
        CreateButton(_mainPage.transform, "Btn_MasterVol", "", new Vector2(-300f, -538f), new Vector2(185f, 44f), _normalBtnColor, CycleMasterVolume, out _, out _masterVolText);
        CreateButton(_mainPage.transform, "Btn_SfxVol", "", new Vector2(-102f, -538f), new Vector2(185f, 44f), _normalBtnColor, CycleSfxVolume, out _, out _sfxVolText);
        CreateButton(_mainPage.transform, "Btn_MusicVol", "", new Vector2(96f, -538f), new Vector2(185f, 44f), _normalBtnColor, CycleMusicVolume, out _, out _musicVolText);
        CreateButton(_mainPage.transform, "Btn_Language", "", new Vector2(300f, -538f), new Vector2(198f, 44f), new Color(0.24f, 0.34f, 0.48f, 1f), CycleLanguageClicked, out _, out _languageBtnText);

        // Play / Steam & LAN / Quit
        _playButtonObj = CreateButton(_mainPage.transform, "Btn_Play", "", new Vector2(0f, -606f), new Vector2(460f, 58f), _accentPlayColor, OnPlayClicked, out _, out _playBtnText);
        CreateButton(_mainPage.transform, "Btn_LanMenu", "", new Vector2(-150f, -682f), new Vector2(380f, 48f), new Color(0.18f, 0.36f, 0.56f, 1f), ShowLanPage, out _, out _steamMenuBtnText);
        CreateButton(_mainPage.transform, "Btn_Quit", "", new Vector2(225f, -682f), new Vector2(210f, 48f), new Color(0.50f, 0.20f, 0.22f, 1f), OnQuitClicked, out _, out _quitBtnText);

        // --- Podstrona Steam Remote Play Together & Online Netcode ---
        _lanPage = CreatePanel(_rootPanel.transform, "LanCard", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(860f, 680f), new Color(0.10f, 0.12f, 0.18f, 0.98f));

        _lanTitleText = CreateLabel(_lanPage.transform, "LanTitle", "", 34, new Vector2(0f, -24f), new Vector2(800f, 46f), Color.white);
        _lanTitleText.font = _boldFont;
        _lanSubText = CreateLabel(_lanPage.transform, "LanSub", "", 15, new Vector2(0f, -74f), new Vector2(800f, 26f), new Color(0.75f, 0.85f, 0.98f, 1f));

        _rptHeaderText = CreateLabel(_lanPage.transform, "RptHeader", "", 18, new Vector2(0f, -118f), new Vector2(780f, 26f), new Color(0.45f, 0.94f, 1f, 1f));
        CreateButton(_lanPage.transform, "Btn_StartRPT", "", new Vector2(-175f, -154f), new Vector2(330f, 52f), _accentPlayColor, OnLaunchRemotePlayTogetherClicked, out _, out _btnStartRptText);
        CreateButton(_lanPage.transform, "Btn_InviteRPT", "", new Vector2(175f, -154f), new Vector2(330f, 52f), new Color(0.18f, 0.44f, 0.68f, 1f), OnInviteRemotePlayFriendClicked, out _, out _btnInviteRptText);

        _onlineHeaderText = CreateLabel(_lanPage.transform, "OnlineHeader", "", 18, new Vector2(0f, -230f), new Vector2(780f, 26f), new Color(1f, 0.88f, 0.50f, 1f));
        _ipLabelText = CreateLabel(_lanPage.transform, "IpLabel", "", 18, new Vector2(-210f, -270f), new Vector2(240f, 34f), Color.white);
        _lanIpInput = CreateInputField(_lanPage.transform, "IpInput", CoopSessionConfig.LanIpAddress, new Vector2(90f, -270f), new Vector2(340f, 42f));

        _portLabelText = CreateLabel(_lanPage.transform, "PortLabel", "", 18, new Vector2(-210f, -326f), new Vector2(240f, 34f), Color.white);
        _lanPortInput = CreateInputField(_lanPage.transform, "PortInput", CoopSessionConfig.LanPort.ToString(), new Vector2(90f, -326f), new Vector2(340f, 42f));

        CreateButton(_lanPage.transform, "Btn_SteamLobby", "", new Vector2(-235f, -392f), new Vector2(225f, 50f), new Color(0.20f, 0.48f, 0.72f, 1f), OnHostSteamLobbyClicked, out _, out _btnSteamLobbyText);
        CreateButton(_lanPage.transform, "Btn_HostLan", "", new Vector2(0f, -392f), new Vector2(215f, 50f), _accentPlayColor, OnHostLanClicked, out _, out _btnHostLanText);
        CreateButton(_lanPage.transform, "Btn_JoinLan", "", new Vector2(235f, -392f), new Vector2(225f, 50f), new Color(0.28f, 0.42f, 0.66f, 1f), OnJoinLanClicked, out _, out _btnJoinLanText);

        _lanStatusText = CreateLabel(_lanPage.transform, "LanStatus", "", 16, new Vector2(0f, -468f), new Vector2(780f, 92f), new Color(1f, 0.88f, 0.55f, 1f));
        _lanStatusText.horizontalOverflow = HorizontalWrapMode.Wrap;

        CreateButton(_lanPage.transform, "Btn_LanBack", "", new Vector2(0f, -592f), new Vector2(320f, 48f), _normalBtnColor, () => { AudioManager.Play(SfxType.UiClick); ShowMainPage(); }, out _, out _btnLanBackText);
        _lanPage.SetActive(false);

        // --- Podstrona wyboru 3 Slotów Zapisu (Hollow Knight style) ---
        _slotsPage = CreatePanel(_rootPanel.transform, "SaveSlotsCard", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(960f, 760f), new Color(0.10f, 0.12f, 0.18f, 0.98f));

        _slotsTitleText = CreateLabel(_slotsPage.transform, "SlotsTitle", "", 34, new Vector2(0f, -24f), new Vector2(900f, 48f), Color.white);
        _slotsTitleText.font = _boldFont;
        _slotsSubText = CreateLabel(_slotsPage.transform, "SlotsSub", "", 16, new Vector2(0f, -74f), new Vector2(900f, 26f), new Color(0.74f, 0.84f, 0.96f, 1f));

        for (int i = 0; i < SaveGameManager.SlotCount; i++)
        {
            int slotNum = i + 1;
            float cardY = -124f - i * 164f;
            GameObject card = CreatePanel(_slotsPage.transform, $"SlotCard_{slotNum}",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, cardY), new Vector2(880f, 146f), new Color(0.14f, 0.17f, 0.24f, 1f));

            Text titleT = CreateLabel(card.transform, "SlotTitle", $"SLOT {slotNum}", 22, new Vector2(-120f, -14f), new Vector2(580f, 32f), Color.white);
            titleT.alignment = TextAnchor.MiddleLeft;
            _slotTitleTexts[i] = titleT;

            Text detailT = CreateLabel(card.transform, "SlotDetails", "", 15, new Vector2(-120f, -54f), new Vector2(580f, 76f), new Color(0.84f, 0.88f, 0.94f, 1f));
            detailT.alignment = TextAnchor.UpperLeft;
            detailT.horizontalOverflow = HorizontalWrapMode.Wrap;
            _slotDetailTexts[i] = detailT;

            GameObject playBtn = CreateButton(card.transform, $"Btn_PlaySlot_{slotNum}", "",
                new Vector2(310f, -24f), new Vector2(200f, 52f), _accentPlayColor,
                () => OnSlotPlayClicked(slotNum), out _slotActionBgs[i], out _slotActionTexts[i]);

            if (i == 0) _firstSlotButtonObj = playBtn;

            _slotDeleteButtons[i] = CreateButton(card.transform, $"Btn_DeleteSlot_{slotNum}", "",
                new Vector2(310f, -86f), new Vector2(200f, 40f), new Color(0.54f, 0.20f, 0.22f, 1f),
                () => OnSlotDeleteRequested(slotNum), out _, out _slotDeleteTexts[i]);
        }

        CreateButton(_slotsPage.transform, "Btn_QuickResume", "",
            new Vector2(-130f, -636f), new Vector2(490f, 48f), new Color(0.24f, 0.30f, 0.40f, 1f),
            OnQuickResumeUnsavedClicked, out _, out _quickResumeBtnText);

        CreateButton(_slotsPage.transform, "Btn_SlotsBack", "",
            new Vector2(290f, -636f), new Vector2(240f, 48f), _normalBtnColor,
            () => { AudioManager.Play(SfxType.UiClick); ShowMainPage(); }, out _, out _slotsBackBtnText);

        _slotsPage.SetActive(false);

        // --- Okno potwierdzenia usunięcia slotu ---
        _confirmDeleteOverlay = CreatePanel(_rootPanel.transform, "ConfirmDeleteOverlay",
            Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.02f, 0.02f, 0.04f, 0.78f));

        GameObject confirmBox = CreatePanel(_confirmDeleteOverlay.transform, "ConfirmBox",
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            Vector2.zero, new Vector2(580f, 250f), new Color(0.14f, 0.13f, 0.18f, 0.98f));

        _confirmTitleText = CreateLabel(confirmBox.transform, "ConfirmTitle", "", 26, new Vector2(0f, -22f), new Vector2(520f, 38f), new Color(1f, 0.42f, 0.42f, 1f));
        _confirmTitleText.font = _boldFont;
        _confirmDeleteText = CreateLabel(confirmBox.transform, "ConfirmBody", "", 18, new Vector2(0f, -76f), new Vector2(520f, 70f), Color.white);
        _confirmDeleteText.horizontalOverflow = HorizontalWrapMode.Wrap;

        CreateButton(confirmBox.transform, "Btn_ConfirmYes", "", new Vector2(-120f, -172f), new Vector2(210f, 48f), new Color(0.66f, 0.18f, 0.22f, 1f), OnConfirmDeleteSlot, out _, out _confirmYesText);
        CreateButton(confirmBox.transform, "Btn_ConfirmNo", "", new Vector2(120f, -172f), new Vector2(210f, 48f), _normalBtnColor, OnCancelDeleteSlot, out _, out _confirmNoText);

        _confirmDeleteOverlay.SetActive(false);
    }

    private GameObject CreatePanel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size, Color color)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        Image img = go.AddComponent<Image>();
        img.color = color;
        return go;
    }

    private Text CreateLabel(Transform parent, string name, string text, int fontSize, Vector2 pos, Vector2 size, Color color)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;

        Text txt = go.AddComponent<Text>();
        txt.font = _font;
        txt.text = text;
        txt.fontSize = fontSize;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.color = color;
        txt.raycastTarget = false;
        return txt;
    }

    private GameObject CreateButton(Transform parent, string name, string label, Vector2 pos, Vector2 size, Color bgColor, UnityEngine.Events.UnityAction onClick, out Image bgImage, out Text labelText)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;

        bgImage = go.AddComponent<Image>();
        bgImage.color = bgColor;

        Button btn = go.AddComponent<Button>();
        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.18f, 1.18f, 1.18f, 1f);
        cb.selectedColor = new Color(1.22f, 1.22f, 1.22f, 1f);
        cb.pressedColor = new Color(0.82f, 0.82f, 0.82f, 1f);
        btn.colors = cb;
        btn.onClick.AddListener(onClick);

        GameObject txtObj = new GameObject("Text");
        txtObj.transform.SetParent(go.transform, false);
        RectTransform txtRt = txtObj.AddComponent<RectTransform>();
        txtRt.anchorMin = Vector2.zero;
        txtRt.anchorMax = Vector2.one;
        txtRt.offsetMin = Vector2.zero;
        txtRt.offsetMax = Vector2.zero;

        labelText = txtObj.AddComponent<Text>();
        labelText.font = _font;
        labelText.text = label;
        labelText.fontSize = 20;
        labelText.alignment = TextAnchor.MiddleCenter;
        labelText.color = Color.white;
        labelText.raycastTarget = false;
        return go;
    }

    private InputField CreateInputField(Transform parent, string name, string initialValue, Vector2 pos, Vector2 size)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;

        Image bg = go.AddComponent<Image>();
        bg.color = new Color(0.16f, 0.20f, 0.28f, 1f);

        GameObject txtObj = new GameObject("Text");
        txtObj.transform.SetParent(go.transform, false);
        RectTransform txtRt = txtObj.AddComponent<RectTransform>();
        txtRt.anchorMin = Vector2.zero;
        txtRt.anchorMax = Vector2.one;
        txtRt.offsetMin = new Vector2(12f, 4f);
        txtRt.offsetMax = new Vector2(-12f, -4f);

        Text txt = txtObj.AddComponent<Text>();
        txt.font = _font;
        txt.fontSize = 20;
        txt.alignment = TextAnchor.MiddleLeft;
        txt.color = Color.white;
        txt.supportRichText = false;

        InputField input = go.AddComponent<InputField>();
        input.textComponent = txt;
        input.text = initialValue;
        return input;
    }
}
