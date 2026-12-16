using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Minimalistyczny interfejs HUD dla trybu kooperacji (2 graczy):
/// wyświetla paski HP i Staminy P1 i P2, aktywny typ strzały, odblokowane umiejętności,
/// wskaźnik podłączonego pada [PAD] oraz wspólny licznik monet.
///
/// JAK DZIAŁA:
/// - W Awake() odnajduje Player1 i Player2 (jeśli nie zostały ręcznie podpięte w Inspektorze)
///   i proceduralnie buduje Canvas UI w trybie ScreenSpaceOverlay (1920x1080).
/// - W Update() odświeża paski zdrowia/staminy, typ strzały, status pada i odblokowane zdolności.
/// - Subskrybuje zdarzenie CoinPickup.OnAnyCoinCollected, aby aktualizować licznik monet.
///
/// JAK EDYTOWAĆ:
/// - Zmień nazwy graczy w 'Player 1 Title' / 'Player 2 Title' oraz kolory pasków w sekcji 'Colors'.
/// - Odznacz 'Show Controls Footer', jeśli nie chcesz pokazywać dolnego paska z podpowiedzią klawiszy.
/// - Jeśli dodasz nową umiejętność lub statystykę, dopisz jej wyświetlanie w RefreshPlayerPanel().
/// </summary>
public class CoopHUD : MonoBehaviour
{
    [Header("Gracze")]
    [SerializeField] private PlayerController player1;
    [SerializeField] private PlayerController player2;

    [Header("Opcje wyświetlania")]
    [SerializeField] private string player1Title = "P1 KURO";
    [SerializeField] private string player2Title = "P2 SHIRO";
    [SerializeField] private bool showControlsFooter = true;
    [SerializeField] private int canvasSortingOrder = 10;

    [Header("Kolory")]
    [SerializeField] private Color healthBarColor = new Color(0.92f, 0.28f, 0.34f, 1f);
    [SerializeField] private Color staminaBarColor = new Color(0.28f, 0.82f, 0.95f, 1f);
    [SerializeField] private Color panelBgColor = new Color(0.08f, 0.09f, 0.12f, 0.72f);

    private class PlayerPanelRefs
    {
        public string baseTitle;
        public Text titleText;
        public PlayerController controller;
        public PlayerVitals vitals;
        public PlayerArrowShooter shooter;
        public Image healthFill;
        public Text healthText;
        public Image staminaFill;
        public Text staminaText;
        public Text arrowText;
        public Text abilitiesText;
    }

    private PlayerPanelRefs _p1Refs;
    private PlayerPanelRefs _p2Refs;
    private Text _coinText;
    private Text _footerHintText;
    private Font _font;

    private void Awake()
    {
        _font = GameFontUtility.GetSemiBold();
        ResolvePlayers();
        BuildCanvasUI();
    }

    private void OnEnable()
    {
        CoinPickup.OnAnyCoinCollected += HandleCoinCollected;
        CoinPickup.OnCoinsChanged += HandleCoinsChanged;
        LocalizationManager.OnLanguageChanged += HandleLanguageChanged;
    }

    private void OnDisable()
    {
        CoinPickup.OnAnyCoinCollected -= HandleCoinCollected;
        CoinPickup.OnCoinsChanged -= HandleCoinsChanged;
        LocalizationManager.OnLanguageChanged -= HandleLanguageChanged;
    }

    private void HandleLanguageChanged(GameLanguage _)
    {
        RefreshCoins();
        if (_footerHintText != null) _footerHintText.text = L.Get("hud.footer");
    }

    private void HandleCoinsChanged(int total)
    {
        RefreshCoins();
    }

    private void Start()
    {
        RefreshCoins();
        RefreshPlayerPanel(_p1Refs);
        RefreshPlayerPanel(_p2Refs);
    }

    private void Update()
    {
        RefreshPlayerPanel(_p1Refs);
        RefreshPlayerPanel(_p2Refs);
    }

    private void ResolvePlayers()
    {
        if (player1 == null)
        {
            GameObject p1 = GameObject.Find("Player1");
            if (p1 != null) player1 = p1.GetComponent<PlayerController>();
        }

        if (player2 == null)
        {
            GameObject p2 = GameObject.Find("Player2");
            if (p2 != null) player2 = p2.GetComponent<PlayerController>();
        }
    }

    private void BuildCanvasUI()
    {
        GameObject canvasObj = new GameObject("CoopHUD_Canvas");
        canvasObj.transform.SetParent(transform, false);
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = canvasSortingOrder;

        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        canvasObj.AddComponent<GraphicRaycaster>();

        _p1Refs = CreatePlayerPanel(canvasObj.transform, player1, player1Title, isRightSide: false);
        _p2Refs = CreatePlayerPanel(canvasObj.transform, player2, player2Title, isRightSide: true);

        // Wspólny licznik monet u góry na środku ekranu
        GameObject coinPanel = CreatePanel(canvasObj.transform, "CoinCounterPanel",
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -18f), new Vector2(220f, 52f), panelBgColor);

        _coinText = CreateText(coinPanel.transform, "CoinText", "COINS: 0", 24, TextAnchor.MiddleCenter, new Color(1f, 0.88f, 0.3f, 1f));
        StretchFull(_coinText.rectTransform);

        if (showControlsFooter)
        {
            GameObject footer = CreatePanel(canvasObj.transform, "ControlsHint",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 12f), new Vector2(1540f, 38f), new Color(0.06f, 0.07f, 0.1f, 0.65f));

            _footerHintText = CreateText(footer.transform, "HintText",
                L.Get("hud.footer"),
                14, TextAnchor.MiddleCenter, new Color(0.9f, 0.92f, 0.95f, 0.92f));
            StretchFull(_footerHintText.rectTransform);
        }
    }

    private PlayerPanelRefs CreatePlayerPanel(Transform parent, PlayerController pc, string title, bool isRightSide)
    {
        Vector2 anchor = isRightSide ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
        Vector2 offset = isRightSide ? new Vector2(-20f, -18f) : new Vector2(20f, -18f);

        GameObject panel = CreatePanel(parent, $"{title}_Panel", anchor, anchor, anchor, offset, new Vector2(330f, 132f), panelBgColor);

        Text titleText = CreateText(panel.transform, "Title", title, 18, isRightSide ? TextAnchor.UpperRight : TextAnchor.UpperLeft, Color.white);
        SetAnchoredBox(titleText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(-20f, 24f));

        (Image hpFill, Text hpTxt) = CreateBar(panel.transform, "HealthBar", -36f, healthBarColor);
        (Image stFill, Text stTxt) = CreateBar(panel.transform, "StaminaBar", -66f, staminaBarColor);

        Text arrowTxt = CreateText(panel.transform, "ArrowType", "Arrow: Standard", 15, isRightSide ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft, new Color(1f, 0.94f, 0.7f, 1f));
        SetAnchoredBox(arrowTxt.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -94f), new Vector2(-20f, 20f));

        Text abilTxt = CreateText(panel.transform, "Abilities", "Dash | 2xJump | Wall", 13, isRightSide ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft, new Color(0.78f, 0.86f, 0.95f, 1f));
        SetAnchoredBox(abilTxt.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -114f), new Vector2(-20f, 18f));

        return new PlayerPanelRefs
        {
            baseTitle = title,
            titleText = titleText,
            controller = pc,
            vitals = pc != null ? pc.GetComponent<PlayerVitals>() : null,
            shooter = pc != null ? pc.GetComponent<PlayerArrowShooter>() : null,
            healthFill = hpFill,
            healthText = hpTxt,
            staminaFill = stFill,
            staminaText = stTxt,
            arrowText = arrowTxt,
            abilitiesText = abilTxt
        };
    }

    private (Image fill, Text label) CreateBar(Transform parent, string name, float yPos, Color fillColor)
    {
        GameObject bgObj = CreatePanel(parent, name,
            new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, yPos), new Vector2(-20f, 22f), new Color(0.16f, 0.17f, 0.22f, 0.95f));

        GameObject fillObj = new GameObject("Fill");
        fillObj.transform.SetParent(bgObj.transform, false);
        Image fillImg = fillObj.AddComponent<Image>();
        fillImg.color = fillColor;
        fillImg.type = Image.Type.Filled;
        fillImg.fillMethod = Image.FillMethod.Horizontal;
        fillImg.fillAmount = 1f;

        // Image.Type.Filled wymaga przypisanego sprite'a — używamy prostego białego sprite'a.
        fillImg.sprite = GetWhiteUISprite();
        StretchFull(fillImg.rectTransform);

        Text txt = CreateText(bgObj.transform, "Value", "100 / 100", 13, TextAnchor.MiddleCenter, Color.white);
        StretchFull(txt.rectTransform);
        return (fillImg, txt);
    }

    private void RefreshPlayerPanel(PlayerPanelRefs r)
    {
        if (r == null || r.controller == null) return;

        if (r.titleText != null)
        {
            r.titleText.text = r.controller.HasGamepadConnected ? $"{r.baseTitle} [PAD]" : r.baseTitle;
        }

        if (r.vitals != null)
        {
            if (r.vitals.IsDowned)
            {
                float revPct = r.vitals.ReviveTimeout > 0f ? r.vitals.ReviveTimeRemaining / r.vitals.ReviveTimeout : 0f;
                r.healthFill.fillAmount = Mathf.Clamp01(revPct);
                r.healthFill.color = new Color(1f, 0.72f, 0.2f, 1f);
                r.healthText.text = L.Format("hud.downed", r.vitals.ReviveTimeRemaining);
            }
            else
            {
                float hpPct = r.vitals.MaxHealth > 0f ? r.vitals.CurrentHealth / r.vitals.MaxHealth : 0f;
                r.healthFill.fillAmount = Mathf.Clamp01(hpPct);
                r.healthFill.color = healthBarColor;
                r.healthText.text = $"{Mathf.CeilToInt(r.vitals.CurrentHealth)} / {Mathf.CeilToInt(r.vitals.MaxHealth)}";
            }

            float stPct = r.vitals.MaxStamina > 0f ? r.vitals.CurrentStamina / r.vitals.MaxStamina : 0f;
            r.staminaFill.fillAmount = Mathf.Clamp01(stPct);
            r.staminaText.text = $"{Mathf.CeilToInt(r.vitals.CurrentStamina)} / {Mathf.CeilToInt(r.vitals.MaxStamina)}";
        }

        if (r.shooter != null)
        {
            string arrowName = L.Get($"arrow.{r.shooter.CurrentArrowType}");
            r.arrowText.text = L.Format("hud.arrow_label", arrowName);
        }

        string dashTag = r.controller.DashUnlocked ? "[Dash]" : "[--]";
        string dblTag = r.controller.DoubleJumpEnabled ? "[2xJump]" : "[--]";
        string wallTag = r.controller.WallJumpUnlocked ? "[Wall]" : "[--]";
        string revTag = r.vitals != null
            ? L.Format("hud.revives", r.vitals.RemainingRevives, r.vitals.MaxRevivesPerCheckpoint)
            : "";
        r.abilitiesText.text = $"{dashTag} {dblTag} {wallTag}  {revTag}";
    }

    private void HandleCoinCollected(CoinPickup coin, PlayerController player)
    {
        RefreshCoins();
    }

    private void RefreshCoins()
    {
        if (_coinText != null)
        {
            _coinText.text = L.Format("hud.coins", CoinPickup.TotalCoinsCollected);
        }
    }

    private static Sprite _whiteUISprite;
    private static Sprite GetWhiteUISprite()
    {
        if (_whiteUISprite != null) return _whiteUISprite;
        Texture2D tex = Texture2D.whiteTexture;
        _whiteUISprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
        return _whiteUISprite;
    }

    private GameObject CreatePanel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 anchoredPos, Vector2 sizeDelta, Color color)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = sizeDelta;
        Image img = go.AddComponent<Image>();
        img.color = color;
        return go;
    }

    private Text CreateText(Transform parent, string name, string content, int fontSize, TextAnchor alignment, Color color)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<RectTransform>();
        Text txt = go.AddComponent<Text>();
        txt.font = _font;
        txt.text = content;
        txt.fontSize = fontSize;
        txt.alignment = alignment;
        txt.color = color;
        txt.raycastTarget = false;
        return txt;
    }

    private void StretchFull(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    private void SetAnchoredBox(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 anchoredPos, Vector2 sizeDelta)
    {
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = sizeDelta;
    }
}
