using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Elegancki system powiadomień banerowych (styl Hollow Knight / Ori) oraz dyskretnej ikonki „Zapisywanie...” w rogu ekranu.
///
/// JAK DZIAŁA:
/// - Wywołaj z dowolnego miejsca w kodzie:
///   GameBannerUI.ShowBanner("ODBLOKOWANO: WALL JUMP", "Odbijaj się od pionowych ścian!", Color.cyan);
///   GameBannerUI.ShowSavingIndicator();
/// - Kolejkuje kolejne banery (Queue), więc np. jednoczesne pokonanie bossa + odkrycie pokoju + zakup
///   nie nadpisują się nawzajem, tylko wyświetlają płynnie jeden po drugim.
/// - Korzysta z Time.unscaledDeltaTime, więc animuje się płynnie nawet podczas Hitstopu lub otwartego Menu Pauzy.
///
/// JAK EDYTOWAĆ:
/// - Zmień 'Default Hold Duration' (domyślnie 2.4s), aby wydłużyć lub skrócić czas widoczności banera.
/// - Nie wymaga ręcznego dodawania na scenę — automatycznie tworzy własny Canvas (ScreenSpaceOverlay, sortingOrder = 38).
/// </summary>
public class GameBannerUI : MonoBehaviour
{
    private struct BannerEntry
    {
        public string title;
        public string subtitle;
        public Color accent;
        public float holdDuration;
    }

    private static GameBannerUI _instance;

    [Header("Ustawienia animacji banera")]
    [Min(0.2f)]
    [SerializeField] private float defaultHoldDuration = 2.4f;
    [SerializeField] private int canvasSortingOrder = 38;

    private Font _font;
    private CanvasGroup _bannerGroup;
    private RectTransform _bannerRect;
    private Image _topBar;
    private Image _bottomBar;
    private Text _titleText;
    private Text _subtitleText;

    private CanvasGroup _saveGroup;
    private Image _saveDot;
    private Text _saveText;
    private float _saveIndicatorTimer;

    private readonly Queue<BannerEntry> _queue = new Queue<BannerEntry>();
    private bool _showingBanner;
    private float _bannerTimer;
    private float _bannerTotalDuration;
    private const float FadeInTime = 0.28f;
    private const float FadeOutTime = 0.42f;

    public static void ShowBanner(string title, string subtitle = "", Color? accentColor = null, float holdSeconds = -1f)
    {
        if (string.IsNullOrEmpty(title)) return;
        GameBannerUI ui = EnsureInstance();
        if (ui == null) return;

        ui.EnqueueBanner(title, subtitle, accentColor ?? new Color(0.95f, 0.85f, 0.42f, 1f), holdSeconds);
    }

    public static void ShowSavingIndicator(string label = null)
    {
        GameBannerUI ui = EnsureInstance();
        if (ui == null) return;
        ui.TriggerSaveIndicator(string.IsNullOrEmpty(label) ? L.Get("common.saving") : label);
    }

    private static GameBannerUI EnsureInstance()
    {
        if (_instance != null) return _instance;
        _instance = FindFirstObjectByType<GameBannerUI>();
        if (_instance != null) return _instance;

        GameObject go = new GameObject("GameBannerUI");
        _instance = go.AddComponent<GameBannerUI>();
        DontDestroyOnLoad(go);
        return _instance;
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        DontDestroyOnLoad(gameObject);
        _font = GameFontUtility.GetBold();
        BuildUI();
    }

    private void OnDestroy()
    {
        if (_instance == this) _instance = null;
    }

    private void EnqueueBanner(string title, string subtitle, Color accent, float holdSeconds)
    {
        // Unikamy spamowania identycznym banerem pod rząd.
        if (_queue.Count > 5) return;

        _queue.Enqueue(new BannerEntry
        {
            title = title,
            subtitle = subtitle ?? string.Empty,
            accent = accent,
            holdDuration = holdSeconds > 0f ? holdSeconds : defaultHoldDuration
        });

        if (!_showingBanner)
        {
            BeginNextBanner();
        }
    }

    private void TriggerSaveIndicator(string label)
    {
        if (_saveText != null) _saveText.text = label;
        _saveIndicatorTimer = 1.45f;
    }

    private void BeginNextBanner()
    {
        if (_queue.Count == 0)
        {
            _showingBanner = false;
            if (_bannerGroup != null) _bannerGroup.alpha = 0f;
            return;
        }

        BannerEntry entry = _queue.Dequeue();
        _showingBanner = true;
        _bannerTimer = 0f;
        _bannerTotalDuration = FadeInTime + entry.holdDuration + FadeOutTime;

        if (_titleText != null)
        {
            _titleText.text = entry.title;
            _titleText.color = Color.Lerp(entry.accent, Color.white, 0.35f);
        }
        if (_subtitleText != null)
        {
            _subtitleText.text = entry.subtitle;
            _subtitleText.gameObject.SetActive(!string.IsNullOrEmpty(entry.subtitle));
        }
        if (_topBar != null) _topBar.color = entry.accent;
        if (_bottomBar != null) _bottomBar.color = new Color(entry.accent.r, entry.accent.g, entry.accent.b, 0.65f);
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;

        if (_showingBanner && _bannerGroup != null)
        {
            _bannerTimer += dt;
            float alpha;
            float yShift = 0f;

            if (_bannerTimer < FadeInTime)
            {
                float t = Mathf.Clamp01(_bannerTimer / FadeInTime);
                alpha = Mathf.SmoothStep(0f, 1f, t);
                yShift = Mathf.Lerp(18f, 0f, alpha);
            }
            else if (_bannerTimer < _bannerTotalDuration - FadeOutTime)
            {
                alpha = 1f;
            }
            else
            {
                float outT = Mathf.Clamp01((_bannerTimer - (_bannerTotalDuration - FadeOutTime)) / FadeOutTime);
                alpha = 1f - Mathf.SmoothStep(0f, 1f, outT);
                yShift = Mathf.Lerp(0f, -10f, outT);
            }

            _bannerGroup.alpha = alpha;
            if (_bannerRect != null)
            {
                _bannerRect.anchoredPosition = new Vector2(0f, -92f + yShift);
            }

            if (_bannerTimer >= _bannerTotalDuration)
            {
                BeginNextBanner();
            }
        }

        if (_saveGroup != null)
        {
            if (_saveIndicatorTimer > 0f)
            {
                _saveIndicatorTimer -= dt;
                float a = _saveIndicatorTimer < 0.4f ? Mathf.Clamp01(_saveIndicatorTimer / 0.4f) : 1f;
                _saveGroup.alpha = a;
                if (_saveDot != null)
                {
                    float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 9f);
                    _saveDot.color = new Color(1f, 0.88f, 0.32f, pulse);
                }
            }
            else if (_saveGroup.alpha > 0f)
            {
                _saveGroup.alpha = 0f;
            }
        }
    }

    private void BuildUI()
    {
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = canvasSortingOrder;

        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        // 1. Górny baner powiadomień (poniżej licznika monet)
        GameObject bannerObj = new GameObject("TopBanner");
        bannerObj.transform.SetParent(transform, false);
        _bannerRect = bannerObj.AddComponent<RectTransform>();
        _bannerRect.anchorMin = new Vector2(0.5f, 1f);
        _bannerRect.anchorMax = new Vector2(0.5f, 1f);
        _bannerRect.pivot = new Vector2(0.5f, 1f);
        _bannerRect.anchoredPosition = new Vector2(0f, -92f);
        _bannerRect.sizeDelta = new Vector2(680f, 84f);

        Image bg = bannerObj.AddComponent<Image>();
        bg.color = new Color(0.05f, 0.06f, 0.11f, 0.84f);
        bg.raycastTarget = false;

        _bannerGroup = bannerObj.AddComponent<CanvasGroup>();
        _bannerGroup.alpha = 0f;
        _bannerGroup.blocksRaycasts = false;
        _bannerGroup.interactable = false;

        _topBar = CreateLine(bannerObj.transform, "TopLine", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -2f), 3f);
        _bottomBar = CreateLine(bannerObj.transform, "BottomLine", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 2f), 2f);

        _titleText = CreateText(bannerObj.transform, "Title", "", 26, TextAnchor.MiddleCenter, Color.white);
        RectTransform titleRt = _titleText.rectTransform;
        titleRt.anchorMin = new Vector2(0f, 0.42f);
        titleRt.anchorMax = new Vector2(1f, 0.95f);
        titleRt.offsetMin = new Vector2(20f, 0f);
        titleRt.offsetMax = new Vector2(-20f, 0f);

        _subtitleText = CreateText(bannerObj.transform, "Subtitle", "", 16, TextAnchor.MiddleCenter, new Color(0.84f, 0.88f, 0.95f, 0.95f));
        RectTransform subRt = _subtitleText.rectTransform;
        subRt.anchorMin = new Vector2(0f, 0.08f);
        subRt.anchorMax = new Vector2(1f, 0.48f);
        subRt.offsetMin = new Vector2(20f, 0f);
        subRt.offsetMax = new Vector2(-20f, 0f);

        // 2. Dyskretna ikonka „Zapisywanie...” w prawym dolnym rogu (powyżej stopki sterowania)
        GameObject saveObj = new GameObject("SavingIndicator");
        saveObj.transform.SetParent(transform, false);
        RectTransform saveRt = saveObj.AddComponent<RectTransform>();
        saveRt.anchorMin = new Vector2(1f, 0f);
        saveRt.anchorMax = new Vector2(1f, 0f);
        saveRt.pivot = new Vector2(1f, 0f);
        saveRt.anchoredPosition = new Vector2(-24f, 62f);
        saveRt.sizeDelta = new Vector2(210f, 38f);

        Image saveBg = saveObj.AddComponent<Image>();
        saveBg.color = new Color(0.06f, 0.08f, 0.13f, 0.82f);
        saveBg.raycastTarget = false;

        _saveGroup = saveObj.AddComponent<CanvasGroup>();
        _saveGroup.alpha = 0f;
        _saveGroup.blocksRaycasts = false;
        _saveGroup.interactable = false;

        GameObject dotObj = new GameObject("SaveDot");
        dotObj.transform.SetParent(saveObj.transform, false);
        RectTransform dotRt = dotObj.AddComponent<RectTransform>();
        dotRt.anchorMin = new Vector2(0f, 0.5f);
        dotRt.anchorMax = new Vector2(0f, 0.5f);
        dotRt.pivot = new Vector2(0.5f, 0.5f);
        dotRt.anchoredPosition = new Vector2(22f, 0f);
        dotRt.sizeDelta = new Vector2(14f, 14f);
        _saveDot = dotObj.AddComponent<Image>();
        _saveDot.sprite = ProceduralSpriteUtility.GetCircleSprite();
        _saveDot.color = new Color(1f, 0.88f, 0.32f, 1f);
        _saveDot.raycastTarget = false;

        _saveText = CreateText(saveObj.transform, "SaveLabel", "Zapisywanie...", 16, TextAnchor.MiddleLeft, new Color(0.96f, 0.94f, 0.82f, 1f));
        RectTransform stRt = _saveText.rectTransform;
        stRt.anchorMin = Vector2.zero;
        stRt.anchorMax = Vector2.one;
        stRt.offsetMin = new Vector2(40f, 0f);
        stRt.offsetMax = new Vector2(-10f, 0f);
    }

    private Image CreateLine(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, float height)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(-24f, height);
        Image img = go.AddComponent<Image>();
        img.color = Color.white;
        img.raycastTarget = false;
        return img;
    }

    private Text CreateText(Transform parent, string name, string content, int size, TextAnchor align, Color color)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        Text txt = go.AddComponent<Text>();
        txt.font = _font;
        txt.text = content;
        txt.fontSize = size;
        txt.alignment = align;
        txt.color = color;
        txt.raycastTarget = false;
        return txt;
    }
}
