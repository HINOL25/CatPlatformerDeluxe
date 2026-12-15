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
    private GameObject _rootPanel;
    private GameObject _mainPage;
    private GameObject _lanPage;
    private GameObject _playButtonObj;

    private Image _btnSharedBg;
    private Image _btnKeyPadBg;
    private Image _btnTwoPadsBg;
    private Button _swapKeyPadBtn;
    private Text _swapKeyPadBtnText;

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
        _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        CoopSessionConfig.LoadSavedSettings();
        EnsureEventSystem();
        BuildMenuUI();
    }

    private void Start()
    {
        CoopSessionConfig.ApplyToScenePlayers();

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
        if (Instance == this) Instance = null;
        if (_isOpen && Time.timeScale == 0f) Time.timeScale = 1f;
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
        CoopSessionConfig.NetworkMode = CoopNetworkMode.Local;
        CloseMenu(applyAndResume: true);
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
        if (_lanPage != null) _lanPage.SetActive(false);
    }

    private void ShowLanPage()
    {
        AudioManager.Play(SfxType.UiClick);
        if (_mainPage != null) _mainPage.SetActive(false);
        if (_lanPage != null) _lanPage.SetActive(true);
        RefreshLanStatus("Ready — LAN Co-op hook (ICoopNetworkTransport) prepared for future Netcode/Mirror/FishNet.");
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

    private void RefreshUI()
    {
        CoopInputMode mode = CoopSessionConfig.InputMode;
        if (_btnSharedBg != null) _btnSharedBg.color = mode == CoopInputMode.SharedKeyboard ? _selectedBtnColor : _normalBtnColor;
        if (_btnKeyPadBg != null) _btnKeyPadBg.color = mode == CoopInputMode.KeyboardAndGamepad ? _selectedBtnColor : _normalBtnColor;
        if (_btnTwoPadsBg != null) _btnTwoPadsBg.color = mode == CoopInputMode.TwoGamepads ? _selectedBtnColor : _normalBtnColor;

        if (_swapKeyPadBtn != null)
        {
            _swapKeyPadBtn.gameObject.SetActive(mode == CoopInputMode.KeyboardAndGamepad);
            if (_swapKeyPadBtnText != null)
            {
                _swapKeyPadBtnText.text = !CoopSessionConfig.SwapKeyboardAndGamepad
                    ? "Role: P1 = Keyboard, P2 = Pad  (Click to Swap)"
                    : "Role: P1 = Pad, P2 = Keyboard  (Click to Swap)";
            }
        }

        int pads = Gamepad.all.Count;
        if (_padStatusText != null)
        {
            string warn = (mode == CoopInputMode.TwoGamepads && pads < 2) || (mode == CoopInputMode.KeyboardAndGamepad && pads < 1)
                ? "  [Connect controller(s)!]"
                : "  [Ready]";
            _padStatusText.text = $"Connected Controllers: {pads}{warn}";
            _padStatusText.color = warn.Contains("Ready")
                ? new Color(0.45f, 0.95f, 0.60f, 1f)
                : new Color(1f, 0.78f, 0.32f, 1f);
        }

        if (_summaryText != null)
        {
            _summaryText.text = CoopSessionConfig.GetReadableControlSummary();
        }

        AudioManager mgr = AudioManager.Instance;
        if (_masterVolText != null) _masterVolText.text = $"Master: {Mathf.RoundToInt(mgr.MasterVolume * 100f)}%";
        if (_sfxVolText != null) _sfxVolText.text = $"SFX: {Mathf.RoundToInt(mgr.SfxVolume * 100f)}%";
        if (_musicVolText != null) _musicVolText.text = $"Music: {Mathf.RoundToInt(mgr.MusicVolume * 100f)}%";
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
        _mainPage = CreatePanel(_rootPanel.transform, "MainCard", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900f, 760f), new Color(0.10f, 0.12f, 0.18f, 0.98f));

        CreateLabel(_mainPage.transform, "Title", "KURO & SHIRO STRIKE BACK", 40, new Vector2(0f, -26f), new Vector2(840f, 54f), Color.white);
        CreateLabel(_mainPage.transform, "Subtitle", "Deluxe Definitive Diamont Edition  —  Local Co-op & LAN Ready", 19, new Vector2(0f, -74f), new Vector2(840f, 30f), new Color(0.72f, 0.82f, 0.96f, 1f));

        CreateLabel(_mainPage.transform, "SectionControls", "SELECT CONTROL MODE", 20, new Vector2(0f, -124f), new Vector2(820f, 30f), new Color(1f, 0.90f, 0.50f, 1f));

        CreateButton(_mainPage.transform, "Btn_SharedKeyboard", "1. Shared Keyboard (WASD + Arrows)", new Vector2(0f, -166f), new Vector2(680f, 52f), _normalBtnColor, () => SelectInputMode(CoopInputMode.SharedKeyboard), out _btnSharedBg, out _);
        CreateButton(_mainPage.transform, "Btn_KeyPad", "2. Keyboard + Controller (1 Pad)", new Vector2(0f, -228f), new Vector2(680f, 52f), _normalBtnColor, () => SelectInputMode(CoopInputMode.KeyboardAndGamepad), out _btnKeyPadBg, out _);
        CreateButton(_mainPage.transform, "Btn_TwoPads", "3. Two Controllers (2 Pads)", new Vector2(0f, -290f), new Vector2(680f, 52f), _normalBtnColor, () => SelectInputMode(CoopInputMode.TwoGamepads), out _btnTwoPadsBg, out _);

        GameObject swapObj = CreateButton(_mainPage.transform, "Btn_SwapRoles", "Role: P1 = Keyboard, P2 = Pad (Click to Swap)", new Vector2(0f, -352f), new Vector2(560f, 40f), new Color(0.26f, 0.30f, 0.42f, 1f), ToggleSwapKeyboardAndGamepad, out _, out _swapKeyPadBtnText);
        _swapKeyPadBtn = swapObj.GetComponent<Button>();

        _padStatusText = CreateLabel(_mainPage.transform, "PadStatus", "Connected Controllers: 0", 17, new Vector2(0f, -402f), new Vector2(820f, 26f), Color.white);
        _summaryText = CreateLabel(_mainPage.transform, "ControlSummary", "", 16, new Vector2(0f, -434f), new Vector2(840f, 28f), new Color(0.84f, 0.88f, 0.94f, 1f));

        // Audio bar
        CreateLabel(_mainPage.transform, "SectionAudio", "AUDIO SETTINGS", 18, new Vector2(0f, -482f), new Vector2(820f, 26f), new Color(0.75f, 0.88f, 1f, 1f));
        CreateButton(_mainPage.transform, "Btn_MasterVol", "Master: 85%", new Vector2(-225f, -518f), new Vector2(205f, 44f), _normalBtnColor, CycleMasterVolume, out _, out _masterVolText);
        CreateButton(_mainPage.transform, "Btn_SfxVol", "SFX: 85%", new Vector2(0f, -518f), new Vector2(205f, 44f), _normalBtnColor, CycleSfxVolume, out _, out _sfxVolText);
        CreateButton(_mainPage.transform, "Btn_MusicVol", "Music: 55%", new Vector2(225f, -518f), new Vector2(205f, 44f), _normalBtnColor, CycleMusicVolume, out _, out _musicVolText);

        // Play / LAN / Quit
        _playButtonObj = CreateButton(_mainPage.transform, "Btn_Play", "PLAY LOCAL CO-OP", new Vector2(0f, -586f), new Vector2(440f, 60f), _accentPlayColor, OnPlayClicked, out _, out _);
        CreateButton(_mainPage.transform, "Btn_LanMenu", "ONLINE / LAN CO-OP (Host / Join)", new Vector2(-150f, -664f), new Vector2(360f, 48f), new Color(0.22f, 0.34f, 0.52f, 1f), ShowLanPage, out _, out _);
        CreateButton(_mainPage.transform, "Btn_Quit", "QUIT", new Vector2(215f, -664f), new Vector2(210f, 48f), new Color(0.50f, 0.20f, 0.22f, 1f), OnQuitClicked, out _, out _);

        // --- Podstrona LAN Co-op (Furtka sieciowa) ---
        _lanPage = CreatePanel(_rootPanel.transform, "LanCard", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(780f, 540f), new Color(0.10f, 0.12f, 0.18f, 0.98f));

        CreateLabel(_lanPage.transform, "LanTitle", "ONLINE / LAN CO-OP", 34, new Vector2(0f, -28f), new Vector2(720f, 48f), Color.white);
        CreateLabel(_lanPage.transform, "LanSub", "Architecture hook ready for LAN (Netcode / Mirror / FishNet via ICoopNetworkTransport)", 16, new Vector2(0f, -78f), new Vector2(720f, 28f), new Color(0.75f, 0.85f, 0.98f, 1f));

        CreateLabel(_lanPage.transform, "IpLabel", "Host IP Address:", 18, new Vector2(-210f, -138f), new Vector2(240f, 34f), Color.white);
        _lanIpInput = CreateInputField(_lanPage.transform, "IpInput", CoopSessionConfig.LanIpAddress, new Vector2(90f, -138f), new Vector2(340f, 42f));

        CreateLabel(_lanPage.transform, "PortLabel", "LAN Port:", 18, new Vector2(-210f, -196f), new Vector2(240f, 34f), Color.white);
        _lanPortInput = CreateInputField(_lanPage.transform, "PortInput", CoopSessionConfig.LanPort.ToString(), new Vector2(90f, -196f), new Vector2(340f, 42f));

        CreateButton(_lanPage.transform, "Btn_HostLan", "HOST LAN GAME", new Vector2(-150f, -270f), new Vector2(270f, 54f), _accentPlayColor, OnHostLanClicked, out _, out _);
        CreateButton(_lanPage.transform, "Btn_JoinLan", "JOIN LAN GAME", new Vector2(150f, -270f), new Vector2(270f, 54f), new Color(0.22f, 0.44f, 0.72f, 1f), OnJoinLanClicked, out _, out _);

        _lanStatusText = CreateLabel(_lanPage.transform, "LanStatus", "", 16, new Vector2(0f, -352f), new Vector2(700f, 70f), new Color(1f, 0.88f, 0.55f, 1f));
        _lanStatusText.horizontalOverflow = HorizontalWrapMode.Wrap;

        CreateButton(_lanPage.transform, "Btn_LanBack", "BACK TO MAIN MENU", new Vector2(0f, -456f), new Vector2(320f, 48f), _normalBtnColor, () => { AudioManager.Play(SfxType.UiClick); ShowMainPage(); }, out _, out _);
        _lanPage.SetActive(false);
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
