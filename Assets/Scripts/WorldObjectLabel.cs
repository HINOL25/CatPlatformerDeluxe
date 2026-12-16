using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Czytelny dopisek (etykieta 2D w przestrzeni świata) wyświetlany nad obiektami interaktywnymi,
/// powierzchniami, mechanizmami, wrogami i kapliczkami — ułatwia orientację na etapie prototypu.
///
/// JAK DZIAŁA:
/// - Jeśli pole 'customLabel' jest puste, skrypt SAM automatycznie rozpoznaje komponenty na obiekcie
///   (np. RotatableMirror, ArrowStickySurface, PlayerPhaseBlock, AbilityShrine, InteractableSwitch,
///   JumpPad, WindGenerator, ShieldedEnemy itd.) i dobiera odpowiedni polski opis oraz kolor ramki/tekstu.
/// - Tworzy własny nieobrócony i nieskalowany obiekt z napisem (TextMesh + ciemne tło), który w LateUpdate()
///   płynnie podąża nad górną krawędzią kolidera obiektu — dzięki temu napis NIGDY nie jest rozciągnięty
///   ani obrócony do góry nogami (nawet na obracającym się lustrze lub rozciągniętej ścianie!) i działa
///   poprawnie także na dzielonym ekranie (Dynamic Split-Screen).
/// - Posiada deduplikację skupisk ('clusterDedupeRadius'): gdy np. 6 kolców leży obok siebie, etykieta
///   pokazuje się tylko raz dla grupy, bez nakładania się napisów.
/// - Wszystkie dopiski w grze można w dowolnym momencie ukryć/pokazać klawiszem F9 lub w Menu Pauzy.
///
/// JAK EDYTOWAĆ:
/// - Wpisz własny tekst w 'Custom Label' (możesz używać znaku nowej linii \n), aby nadpisać opis automatyczny.
/// - Zmień 'Vertical Offset' (domyślnie 0.45), jeśli chcesz podnieść lub obniżyć napis nad obiektem.
/// - Zmień 'Text Color' i zaznacz 'Override Accent Color', aby nadać własny kolor etykiecie.
/// - Odznacz 'Show Label', aby wyłączyć dopisek tylko na tym jednym obiekcie.
/// </summary>
public class WorldObjectLabel : MonoBehaviour
{
    private static readonly List<WorldObjectLabel> ActiveLabels = new List<WorldObjectLabel>();
    private static Sprite _sharedBackdropSprite;
    private static int _lastToggleFrame = -1;

    /// <summary>
    /// Globalny przełącznik widoczności wszystkich dopisków w grze (klawisz F9 lub Menu Pauzy).
    /// </summary>
    public static bool GlobalLabelsVisible { get; private set; } = true;

    [Header("Treść dopisku")]
    [Tooltip("Własny tekst etykiety. Jeśli puste, skrypt automatycznie opisze obiekt na podstawie jego komponentów.")]
    [TextArea(1, 3)]
    [SerializeField] private string customLabel = "";

    [Tooltip("Włącza/wyłącza dopisek dla tego konkretnego obiektu.")]
    [SerializeField] private bool showLabel = true;

    [Header("Pozycja i Wygląd")]
    [Tooltip("Przesunięcie w górę nad górną krawędzią kolidera obiektu (w jednostkach Unity).")]
    [SerializeField] private float verticalOffset = 0.42f;

    [Tooltip("Jeśli true, napis pojawia się na środku obiektu zamiast nad jego górną krawędzią (przydatne na wysokich ścianach).")]
    [SerializeField] private bool anchorAtCenter = false;

    [Tooltip("Skala tekstu w świecie gry (0.025–0.04 to optymalny, czytelny rozmiar).")]
    [Min(0.01f)]
    [SerializeField] private float textScale = 0.032f;

    [Tooltip("Jeśli true, używa ręcznie wybranego koloru 'Accent Color' zamiast automatycznego.")]
    [SerializeField] private bool overrideAccentColor = false;

    [SerializeField] private Color accentColor = new Color(0.95f, 0.96f, 0.98f, 1f);

    [Tooltip("Promień łączenia identycznych etykiet stojących tuż obok siebie (np. rząd kolców). 0 = zawsze pokazuj.")]
    [Min(0f)]
    [SerializeField] private float clusterDedupeRadius = 0f;

    [Tooltip("Warstwa sortowania (Sorting Order) tła i tekstu, aby etykieta była zawsze nad kafelkami.")]
    [SerializeField] private int sortingOrder = 55;

    private GameObject _labelRoot;
    private TextMesh _textMesh;
    private MeshRenderer _textRenderer;
    private SpriteRenderer _bgRenderer;
    private SpriteRenderer _accentBarRenderer;
    private Collider2D _cachedCollider;
    private SpriteRenderer _cachedSprite;
    private string _resolvedText;
    private Color _resolvedColor;
    private bool _suppressedByCluster;
    private bool _isInteractable;

    public string CustomLabel
    {
        get => customLabel;
        set
        {
            customLabel = value;
            RefreshLabelContent();
        }
    }

    public static void SetGlobalLabelsVisible(bool visible)
    {
        GlobalLabelsVisible = visible;
        for (int i = 0; i < ActiveLabels.Count; i++)
        {
            if (ActiveLabels[i] != null)
            {
                ActiveLabels[i].UpdateVisibility();
            }
        }
    }

    public static void ToggleGlobalLabels()
    {
        SetGlobalLabelsVisible(!GlobalLabelsVisible);
    }

    private void Awake()
    {
        _cachedCollider = GetComponent<Collider2D>();
        if (_cachedCollider == null) _cachedCollider = GetComponentInChildren<Collider2D>();
        _cachedSprite = GetComponent<SpriteRenderer>();
        _isInteractable = GetComponent<IInteractable>() != null;

        ResolveLabelAndColor(out _resolvedText, out _resolvedColor);
        BuildWorldLabelObject();
    }

    private void OnEnable()
    {
        if (!ActiveLabels.Contains(this))
        {
            ActiveLabels.Add(this);
        }

        LocalizationManager.OnLanguageChanged += HandleLanguageChanged;
        EvaluateClusterDedupe();
        UpdateLabelPosition();
        UpdateVisibility();
    }

    private void OnDisable()
    {
        LocalizationManager.OnLanguageChanged -= HandleLanguageChanged;
        ActiveLabels.Remove(this);
        if (_labelRoot != null)
        {
            _labelRoot.SetActive(false);
        }
    }

    private void HandleLanguageChanged(GameLanguage _)
    {
        RefreshLabelContent();
        EvaluateClusterDedupe();
        UpdateVisibility();
    }

    private void OnDestroy()
    {
        ActiveLabels.Remove(this);
        if (_labelRoot != null)
        {
            Destroy(_labelRoot);
            _labelRoot = null;
        }
    }

    private void Update()
    {
        // Globalny skrót F9 (obsługiwany raz na klatkę niezależnie od liczby etykiet na scenie).
        if (Time.frameCount != _lastToggleFrame)
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.f9Key.wasPressedThisFrame)
            {
                _lastToggleFrame = Time.frameCount;
                ToggleGlobalLabels();
            }
        }
    }

    private void LateUpdate()
    {
        if (_labelRoot == null || !_labelRoot.activeSelf) return;
        UpdateLabelPosition();
    }

    public void RefreshLabelContent()
    {
        ResolveLabelAndColor(out _resolvedText, out _resolvedColor);
        if (_textMesh != null)
        {
            _textMesh.text = _resolvedText;
            _textMesh.color = _resolvedColor;
            ResizeBackdrop();
        }
        if (_accentBarRenderer != null)
        {
            _accentBarRenderer.color = _resolvedColor;
        }
        UpdateVisibility();
    }

    private void BuildWorldLabelObject()
    {
        if (_labelRoot != null) return;

        _labelRoot = new GameObject($"Label_{gameObject.name}");
        // Celowo NIE przypinamy pod transform obiektu, aby skala (np. 0.35 x 5) ani obrót (lustro 45°) nie zniekształcały tekstu!
        _labelRoot.transform.rotation = Quaternion.identity;
        _labelRoot.transform.localScale = Vector3.one;

        // Ciemne, półprzezroczyste tło (pigułka czytelności)
        GameObject bgGo = new GameObject("Bg");
        bgGo.transform.SetParent(_labelRoot.transform, false);
        _bgRenderer = bgGo.AddComponent<SpriteRenderer>();
        _bgRenderer.sprite = GetSharedBackdropSprite();
        _bgRenderer.color = new Color(0.05f, 0.07f, 0.11f, 0.80f);
        _bgRenderer.sortingOrder = sortingOrder;

        // Kolorowy pasek akcentu pod spodem
        GameObject barGo = new GameObject("AccentBar");
        barGo.transform.SetParent(_labelRoot.transform, false);
        _accentBarRenderer = barGo.AddComponent<SpriteRenderer>();
        _accentBarRenderer.sprite = GetSharedBackdropSprite();
        _accentBarRenderer.color = _resolvedColor;
        _accentBarRenderer.sortingOrder = sortingOrder + 1;

        // Ostry tekst w przestrzeni świata (działa w trybie dzielonego ekranu!)
        GameObject textGo = new GameObject("Text");
        textGo.transform.SetParent(_labelRoot.transform, false);
        _textMesh = textGo.AddComponent<TextMesh>();
        _textMesh.text = _resolvedText;
        _textMesh.fontSize = 64;
        _textMesh.characterSize = textScale;
        _textMesh.anchor = TextAnchor.MiddleCenter;
        _textMesh.alignment = TextAlignment.Center;
        _textMesh.color = _resolvedColor;

        _textRenderer = textGo.GetComponent<MeshRenderer>();
        if (_textRenderer != null)
        {
            _textRenderer.sortingOrder = sortingOrder + 2;
        }
        GameFontUtility.ApplyToTextMesh(_textMesh, useBold: true);

        ResizeBackdrop();
        UpdateLabelPosition();
        UpdateVisibility();
    }

    private void ResizeBackdrop()
    {
        if (_bgRenderer == null || _textMesh == null) return;

        float bgW;
        float bgH;

        if (_textRenderer != null && _textRenderer.bounds.size.x > 0.05f && _textRenderer.bounds.size.y > 0.05f)
        {
            Vector3 bSize = _textRenderer.bounds.size;
            bgW = bSize.x + 0.32f;
            bgH = bSize.y + 0.16f;
        }
        else
        {
            string txt = string.IsNullOrEmpty(_resolvedText) ? " " : _resolvedText;
            string[] lines = txt.Split('\n');
            int maxChars = 1;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Length > maxChars) maxChars = lines[i].Length;
            }
            bgW = Mathf.Max(0.85f, maxChars * textScale * 3.6f + 0.32f);
            bgH = Mathf.Max(0.36f, lines.Length * textScale * 7.6f + 0.16f);
        }

        _bgRenderer.transform.localScale = new Vector3(bgW, bgH, 1f);
        if (_accentBarRenderer != null)
        {
            _accentBarRenderer.transform.localScale = new Vector3(bgW, 0.05f, 1f);
            _accentBarRenderer.transform.localPosition = new Vector3(0f, -bgH * 0.5f, 0f);
        }
    }

    private void UpdateLabelPosition()
    {
        if (_labelRoot == null) return;

        Vector3 targetPos = transform.position;
        if (_cachedCollider != null && _cachedCollider.enabled)
        {
            Bounds b = _cachedCollider.bounds;
            if (anchorAtCenter)
            {
                targetPos = new Vector3(b.center.x, b.center.y, 0f);
            }
            else
            {
                float extraForInteractPrompt = _isInteractable ? 0.42f : 0f;
                targetPos = new Vector3(b.center.x, b.max.y + verticalOffset + extraForInteractPrompt, 0f);
            }
        }
        else if (_cachedSprite != null)
        {
            Bounds b = _cachedSprite.bounds;
            targetPos = anchorAtCenter
                ? new Vector3(b.center.x, b.center.y, 0f)
                : new Vector3(b.center.x, b.max.y + verticalOffset, 0f);
        }
        else
        {
            targetPos += Vector3.up * verticalOffset;
        }

        _labelRoot.transform.position = targetPos;
    }

    private void EvaluateClusterDedupe()
    {
        _suppressedByCluster = false;
        if (clusterDedupeRadius <= 0.01f || string.IsNullOrEmpty(_resolvedText)) return;

        float rSq = clusterDedupeRadius * clusterDedupeRadius;
        Vector3 myPos = transform.position;
        for (int i = 0; i < ActiveLabels.Count; i++)
        {
            WorldObjectLabel other = ActiveLabels[i];
            if (other == null || other == this || other._suppressedByCluster) continue;
            if (other._resolvedText != _resolvedText) continue;

            if ((other.transform.position - myPos).sqrMagnitude <= rSq)
            {
                _suppressedByCluster = true;
                return;
            }
        }
    }

    private void UpdateVisibility()
    {
        if (_labelRoot == null) return;
        bool visible = GlobalLabelsVisible && showLabel && !_suppressedByCluster && !string.IsNullOrEmpty(_resolvedText) && gameObject.activeInHierarchy;
        _labelRoot.SetActive(visible);
    }

    private void ResolveLabelAndColor(out string text, out Color col)
    {
        if (!string.IsNullOrWhiteSpace(customLabel))
        {
            text = customLabel;
            col = overrideAccentColor ? accentColor : GuessColorFromComponents();
            return;
        }

        // Automatyczne rozpoznawanie wszystkich typów obiektów interaktywnych w grze (zlokalizowane PL / EN / DE)!
        if (TryGetComponent(out AbilityShrine shrine))
        {
            text = L.Format("lbl.shrine", shrine.InteractionPrompt);
            col = new Color(0.40f, 0.94f, 1.0f, 1f);
        }
        else if (TryGetComponent(out Checkpoint _))
        {
            text = L.Get("lbl.checkpoint");
            col = new Color(0.35f, 0.96f, 0.56f, 1f);
        }
        else if (TryGetComponent(out RotatableMirror _))
        {
            text = L.Get("lbl.rot_mirror");
            col = new Color(0.32f, 0.92f, 1.0f, 1f);
        }
        else if (TryGetComponent(out ArrowReflectiveSurface _))
        {
            text = L.Get("lbl.mirror");
            col = new Color(0.32f, 0.92f, 1.0f, 1f);
        }
        else if (TryGetComponent(out ArrowStickySurface _))
        {
            text = L.Get("lbl.sticky");
            col = new Color(0.96f, 0.78f, 0.48f, 1f);
        }
        else if (TryGetComponent(out BreakableWall _))
        {
            text = L.Get("lbl.breakable");
            col = new Color(0.95f, 0.58f, 0.32f, 1f);
        }
        else if (TryGetComponent(out FlammableObject _))
        {
            text = L.Get("lbl.flammable");
            col = new Color(1.0f, 0.52f, 0.20f, 1f);
        }
        else if (TryGetComponent(out NeutralSurface _))
        {
            text = L.Get("lbl.neutral");
            col = new Color(0.75f, 0.80f, 0.88f, 1f);
        }
        else if (TryGetComponent(out PlayerPhaseBlock phase))
        {
            bool isKuro = phase.CurrentTargetPlayer == PlayerPhaseBlock.TargetPlayer.Player1_Kuro;
            string cat = isKuro ? "KURO (P1)" : "SHIRO (P2)";
            col = isKuro ? new Color(0.45f, 0.76f, 1.0f, 1f) : new Color(1.0f, 0.88f, 0.42f, 1f);
            if (phase.Role == PlayerPhaseBlock.BlockRole.PlatformForTarget)
                text = L.Format("lbl.phase_platform", cat);
            else if (phase.Role == PlayerPhaseBlock.BlockRole.PassThroughForTarget)
                text = L.Format("lbl.phase_barrier", cat);
            else
                text = L.Format("lbl.phase_block", cat);
        }
        else if (TryGetComponent(out InteractableSwitch _))
        {
            text = L.Get("lbl.lever");
            col = new Color(1.0f, 0.72f, 0.34f, 1f);
        }
        else if (TryGetComponent(out PressurePlate _))
        {
            text = L.Get("lbl.plate");
            col = new Color(1.0f, 0.90f, 0.38f, 1f);
        }
        else if (TryGetComponent(out DualPlayerArrowTrigger _))
        {
            text = L.Get("lbl.dual_target");
            col = new Color(0.78f, 0.58f, 1.0f, 1f);
        }
        else if (TryGetComponent(out ArrowToggleTrigger toggle))
        {
            if (toggle.RequireRicochetBounce)
            {
                text = L.Get("lbl.target_ricochet");
                col = new Color(0.42f, 0.92f, 1.0f, 1f);
            }
            else if (toggle.RequireTrajectoryAim)
            {
                text = L.Get("lbl.target_aim");
                col = new Color(1.0f, 0.48f, 0.48f, 1f);
            }
            else
            {
                text = L.Get("lbl.target_basic");
                col = new Color(1.0f, 0.48f, 0.48f, 1f);
            }
        }
        else if (TryGetComponent(out JumpPad _))
        {
            text = L.Get("lbl.jumppad");
            col = new Color(0.48f, 1.0f, 0.42f, 1f);
        }
        else if (TryGetComponent(out WindGenerator _))
        {
            text = L.Get("lbl.wind_gen");
            col = new Color(0.48f, 0.90f, 1.0f, 1f);
        }
        else if (TryGetComponent(out WindZone2D _))
        {
            text = L.Get("lbl.wind_zone");
            col = new Color(0.48f, 0.90f, 1.0f, 1f);
        }
        else if (TryGetComponent(out OneWayPlatform _))
        {
            text = L.Get("lbl.oneway");
            col = new Color(0.74f, 0.92f, 0.76f, 1f);
        }
        else if (TryGetComponent(out MovingPlatform _))
        {
            text = L.Get("lbl.moving");
            col = new Color(0.55f, 0.88f, 0.92f, 1f);
        }
        else if (TryGetComponent(out VerticalDoor _))
        {
            text = L.Get("lbl.door");
            col = new Color(0.92f, 0.82f, 0.55f, 1f);
        }
        else if (TryGetComponent(out TwinPhaseBoss _))
        {
            text = L.Get("lbl.boss");
            col = new Color(1.0f, 0.36f, 0.40f, 1f);
        }
        else if (TryGetComponent(out ShieldedEnemy _))
        {
            text = L.Get("lbl.enemy_shield");
            col = new Color(1.0f, 0.56f, 0.34f, 1f);
        }
        else if (TryGetComponent(out FlyingEnemy _))
        {
            text = L.Get("lbl.enemy_fly");
            col = new Color(1.0f, 0.48f, 0.48f, 1f);
        }
        else if (TryGetComponent(out PatrolEnemy _))
        {
            text = L.Get("lbl.enemy_patrol");
            col = new Color(1.0f, 0.48f, 0.48f, 1f);
        }
        else if (TryGetComponent(out TorchLight2D torch))
        {
            text = torch.IsLit ? "" : L.Get("lbl.torch_unlit");
            col = new Color(1.0f, 0.72f, 0.32f, 1f);
        }
        else if (TryGetComponent(out HazardZone hz))
        {
            text = hz.name.ToLowerInvariant().Contains("kill") ? L.Get("lbl.pit") : L.Get("lbl.spikes");
            col = new Color(1.0f, 0.34f, 0.34f, 1f);
        }
        else if (TryGetComponent(out HealthPickup healOrb))
        {
            text = L.Format("lbl.health_pickup", Mathf.RoundToInt(healOrb.HealAmount));
            col = new Color(0.32f, 0.96f, 0.58f, 1f);
        }
        else if (TryGetComponent(out CoinPickup coin))
        {
            if (coin.AllowedPlayers == CoinPickup.PlayerFilter.Player1Only)
            {
                text = L.Get("lbl.coin_p1");
                col = new Color(0.45f, 0.78f, 1.0f, 1f);
            }
            else if (coin.AllowedPlayers == CoinPickup.PlayerFilter.Player2Only)
            {
                text = L.Get("lbl.coin_p2");
                col = new Color(1.0f, 0.88f, 0.42f, 1f);
            }
            else
            {
                text = L.Get("lbl.coin");
                col = new Color(1.0f, 0.88f, 0.32f, 1f);
            }
        }
        else
        {
            text = gameObject.name;
            col = Color.white;
        }

        if (overrideAccentColor)
        {
            col = accentColor;
        }
    }

    private Color GuessColorFromComponents()
    {
        if (GetComponent<AbilityShrine>() != null) return new Color(0.40f, 0.94f, 1.0f, 1f);
        if (GetComponent<Checkpoint>() != null) return new Color(0.35f, 0.96f, 0.56f, 1f);
        if (GetComponent<TwinPhaseBoss>() != null) return new Color(1.0f, 0.36f, 0.40f, 1f);
        if (GetComponent<VerticalDoor>() != null) return new Color(0.95f, 0.84f, 0.52f, 1f);
        return accentColor;
    }

    private static Sprite GetSharedBackdropSprite()
    {
        if (_sharedBackdropSprite != null) return _sharedBackdropSprite;

        Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Point;
        Color[] px = { Color.white, Color.white, Color.white, Color.white };
        tex.SetPixels(px);
        tex.Apply();
        _sharedBackdropSprite = Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 2f);
        return _sharedBackdropSprite;
    }
}
