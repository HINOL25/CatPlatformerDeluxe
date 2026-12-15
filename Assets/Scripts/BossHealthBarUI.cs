using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Minimalistyczny pasek zdrowia Bossa na dole ekranu (zgodnie z Sekcją 7 GDD):
/// wyświetla nazwę bossa, płynny pasek HP z opóźnionym białym wskaźnikiem utraconego zdrowia (efekt Soulslike/Hollow Knight)
/// oraz czytelną etykietę aktualnej tarczy polarności (np. "SHIELD: KURO (P1) CAN ATTACK" / "SHIRO (P2) CAN ATTACK").
///
/// JAK DZIAŁA:
/// - Tworzy się automatycznie przy pierwszym wywołaniu BossHealthBarUI.Show(...) (lub można dodać na GameUI).
/// - Ukrywa się automatycznie po pokonaniu bossa albo resecie walki.
///
/// JAK EDYTOWAĆ:
/// - Kolory i pozycję paska możesz dopasować w BuildUI() lub przekazywać kolor tarczy bezpośrednio w UpdatePolarity().
/// </summary>
public class BossHealthBarUI : MonoBehaviour
{
    private static BossHealthBarUI _instance;

    private GameObject _root;
    private Text _nameText;
    private Text _polarityText;
    private Image _fillImage;
    private Image _trailFillImage;
    private Image _polarityBadgeBg;

    private float _targetPct = 1f;
    private float _trailPct = 1f;

    public static void Show(string bossName, float currentHp, float maxHp)
    {
        BossHealthBarUI ui = EnsureInstance();
        ui._root.SetActive(true);
        ui._nameText.text = bossName;
        float pct = maxHp > 0f ? Mathf.Clamp01(currentHp / maxHp) : 0f;
        ui._targetPct = pct;
        ui._trailPct = pct;
        ui._fillImage.fillAmount = pct;
        ui._trailFillImage.fillAmount = pct;
    }

    public static void UpdateHealth(float currentHp, float maxHp)
    {
        if (_instance == null || _instance._root == null) return;
        float pct = maxHp > 0f ? Mathf.Clamp01(currentHp / maxHp) : 0f;
        _instance._targetPct = pct;
        _instance._fillImage.fillAmount = pct;
    }

    public static void UpdatePolarityLabel(string label, Color badgeColor)
    {
        if (_instance == null || _instance._polarityText == null) return;
        _instance._polarityText.text = label;
        if (_instance._polarityBadgeBg != null) _instance._polarityBadgeBg.color = badgeColor;
    }

    public static void Hide()
    {
        if (_instance != null && _instance._root != null)
        {
            _instance._root.SetActive(false);
        }
    }

    private static BossHealthBarUI EnsureInstance()
    {
        if (_instance != null) return _instance;
        _instance = FindFirstObjectByType<BossHealthBarUI>();
        if (_instance != null) return _instance;

        GameObject go = new GameObject("BossHealthBarUI");
        _instance = go.AddComponent<BossHealthBarUI>();
        return _instance;
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(this);
            return;
        }
        _instance = this;
        BuildUI();
        _root.SetActive(false);
    }

    private void OnDestroy()
    {
        if (_instance == this) _instance = null;
    }

    private void Update()
    {
        if (_root == null || !_root.activeSelf) return;

        // Płynne doganianie białego paska utraconego HP
        if (_trailPct > _targetPct)
        {
            _trailPct = Mathf.MoveTowards(_trailPct, _targetPct, 0.45f * Time.unscaledDeltaTime);
            _trailFillImage.fillAmount = _trailPct;
        }
        else
        {
            _trailPct = _targetPct;
            _trailFillImage.fillAmount = _trailPct;
        }
    }

    private void BuildUI()
    {
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        Sprite whiteSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, Texture2D.whiteTexture.width, Texture2D.whiteTexture.height), new Vector2(0.5f, 0.5f));

        GameObject canvasObj = new GameObject("BossHealthBar_Canvas");
        canvasObj.transform.SetParent(transform, false);
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 15;

        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        _root = new GameObject("BossBarContainer");
        _root.transform.SetParent(canvasObj.transform, false);
        RectTransform rootRt = _root.AddComponent<RectTransform>();
        rootRt.anchorMin = new Vector2(0.5f, 0f);
        rootRt.anchorMax = new Vector2(0.5f, 0f);
        rootRt.pivot = new Vector2(0.5f, 0f);
        rootRt.anchoredPosition = new Vector2(0f, 62f);
        rootRt.sizeDelta = new Vector2(880f, 84f);

        // Nazwa bossa po lewej u góry paska
        GameObject nameObj = new GameObject("BossName");
        nameObj.transform.SetParent(_root.transform, false);
        RectTransform nameRt = nameObj.AddComponent<RectTransform>();
        nameRt.anchorMin = new Vector2(0f, 1f);
        nameRt.anchorMax = new Vector2(0.6f, 1f);
        nameRt.pivot = new Vector2(0f, 1f);
        nameRt.anchoredPosition = new Vector2(4f, 0f);
        nameRt.sizeDelta = new Vector2(0f, 34f);
        _nameText = nameObj.AddComponent<Text>();
        _nameText.font = font;
        _nameText.fontSize = 24;
        _nameText.alignment = TextAnchor.MiddleLeft;
        _nameText.color = Color.white;
        _nameText.text = "TWIN-PHASE CHIMERA";

        // Odznaka polarności po prawej u góry paska
        GameObject badgeObj = new GameObject("PolarityBadge");
        badgeObj.transform.SetParent(_root.transform, false);
        RectTransform badgeRt = badgeObj.AddComponent<RectTransform>();
        badgeRt.anchorMin = new Vector2(1f, 1f);
        badgeRt.anchorMax = new Vector2(1f, 1f);
        badgeRt.pivot = new Vector2(1f, 1f);
        badgeRt.anchoredPosition = new Vector2(0f, -2f);
        badgeRt.sizeDelta = new Vector2(360f, 30f);
        _polarityBadgeBg = badgeObj.AddComponent<Image>();
        _polarityBadgeBg.color = new Color(0.18f, 0.35f, 0.75f, 0.92f);

        GameObject polTxtObj = new GameObject("Label");
        polTxtObj.transform.SetParent(badgeObj.transform, false);
        RectTransform polRt = polTxtObj.AddComponent<RectTransform>();
        polRt.anchorMin = Vector2.zero;
        polRt.anchorMax = Vector2.one;
        polRt.offsetMin = Vector2.zero;
        polRt.offsetMax = Vector2.zero;
        _polarityText = polTxtObj.AddComponent<Text>();
        _polarityText.font = font;
        _polarityText.fontSize = 16;
        _polarityText.alignment = TextAnchor.MiddleCenter;
        _polarityText.color = Color.white;

        // Tło paska HP
        GameObject barBg = new GameObject("BarBG");
        barBg.transform.SetParent(_root.transform, false);
        RectTransform bgRt = barBg.AddComponent<RectTransform>();
        bgRt.anchorMin = new Vector2(0f, 0f);
        bgRt.anchorMax = new Vector2(1f, 0f);
        bgRt.pivot = new Vector2(0.5f, 0f);
        bgRt.anchoredPosition = new Vector2(0f, 6f);
        bgRt.sizeDelta = new Vector2(0f, 32f);
        Image bgImg = barBg.AddComponent<Image>();
        bgImg.color = new Color(0.08f, 0.09f, 0.13f, 0.92f);

        // Opóźniony biały pasek obrażeń
        GameObject trailObj = new GameObject("TrailFill");
        trailObj.transform.SetParent(barBg.transform, false);
        RectTransform trRt = trailObj.AddComponent<RectTransform>();
        trRt.anchorMin = Vector2.zero;
        trRt.anchorMax = Vector2.one;
        trRt.offsetMin = new Vector2(4f, 4f);
        trRt.offsetMax = new Vector2(-4f, -4f);
        _trailFillImage = trailObj.AddComponent<Image>();
        _trailFillImage.sprite = whiteSprite;
        _trailFillImage.type = Image.Type.Filled;
        _trailFillImage.fillMethod = Image.FillMethod.Horizontal;
        _trailFillImage.color = new Color(1f, 0.92f, 0.72f, 0.95f);

        // Główny czerwony pasek HP
        GameObject fillObj = new GameObject("HPFill");
        fillObj.transform.SetParent(barBg.transform, false);
        RectTransform fillRt = fillObj.AddComponent<RectTransform>();
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = Vector2.one;
        fillRt.offsetMin = new Vector2(4f, 4f);
        fillRt.offsetMax = new Vector2(-4f, -4f);
        _fillImage = fillObj.AddComponent<Image>();
        _fillImage.sprite = whiteSprite;
        _fillImage.type = Image.Type.Filled;
        _fillImage.fillMethod = Image.FillMethod.Horizontal;
        _fillImage.color = new Color(0.88f, 0.18f, 0.28f, 1f);

        // Znacznik 50% (Faza 2)
        GameObject markObj = new GameObject("Phase2Marker");
        markObj.transform.SetParent(barBg.transform, false);
        RectTransform mRt = markObj.AddComponent<RectTransform>();
        mRt.anchorMin = new Vector2(0.5f, 0f);
        mRt.anchorMax = new Vector2(0.5f, 1f);
        mRt.pivot = new Vector2(0.5f, 0.5f);
        mRt.sizeDelta = new Vector2(3f, 0f);
        Image mImg = markObj.AddComponent<Image>();
        mImg.color = new Color(1f, 1f, 1f, 0.65f);
    }
}
