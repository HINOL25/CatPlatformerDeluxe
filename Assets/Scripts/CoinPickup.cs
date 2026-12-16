using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Moneta / znajdźka do zbierania (np. WispCoin), obsługująca filtr gracza (Both / P1Only / P2Only),
/// opcjonalną aktywację triggerem (ITriggerable) oraz limit czasu działania ('workingTime').
///
/// JAK DZIAŁA:
/// - Gdy gracz dotknie kolidera (isTrigger = true) i spełnia filtr 'allowedPlayers', moneta zwiększa
///   wspólny licznik TotalCoinsCollected i wysyła zdarzenie OnAnyCoinCollected (odbierane m.in. przez CoopHUD).
/// - Unosi się lekko góra-dół (bobbing) i opcjonalnie animuje klatki z 'animationFrames' (jeśli brak Animatora).
///
/// JAK EDYTOWAĆ:
/// - Ustaw 'Allowed Players' na Player1Only lub Player2Only, aby stworzyć monety przypisane do jednego z kotów.
/// - Zaznacz 'Require Trigger' i ustaw 'Working Time' > 0, aby stworzyć czasowe wyzwanie zbierania monet po strzale w tarczę.
/// - Zmień 'Coin Value' dla rzadszych monet o większej wartości.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class CoinPickup : MonoBehaviour, ITriggerable
{
    public enum PlayerFilter
    {
        Both,
        Player1Only,
        Player2Only
    }

    public static int TotalCoinsCollected { get; private set; }
    public static event Action<CoinPickup, PlayerController> OnAnyCoinCollected;
    public static event Action<int> OnCoinsChanged;

    [Header("Ustawienia monety")]
    [Min(1)]
    [SerializeField] private int coinValue = 1;

    [Tooltip("Który gracz może zebrać tę monetę (obaj, tylko P1 lub tylko P2).")]
    [SerializeField] private PlayerFilter allowedPlayers = PlayerFilter.Both;

    [Tooltip("Opcjonalny własny sprite; jeśli pusty, używany jest proceduralny złoty krążek.")]
    [SerializeField] private Sprite coinSprite;

    [Tooltip("Opcjonalne klatki animacji (używane tylko, gdy brak AnimatorControllera).")]
    [SerializeField] private Sprite[] animationFrames;

    [Min(1f)]
    [SerializeField] private float animationFps = 8f;

    [Header("Trigger i Czas działania (Working Time)")]
    [Tooltip("Jeśli true, moneta jest nieaktywna aż do uruchomienia triggerem.")]
    [SerializeField] private bool requireTrigger = false;

    [Tooltip("Przez ile sekund po aktywacji moneta jest możliwa do zebrania (0 = bez limitu).")]
    [Min(0f)]
    [SerializeField] private float workingTime = 0f;

    [Tooltip("Po upływie Working Time: true = zniszcz monetę, false = zablokuj do ponownego wywołania triggera.")]
    [SerializeField] private bool destroyWhenWorkingTimeExpires = false;

    [Header("Odradzanie monety")]
    [SerializeField] private bool respawnAfterCollect = false;

    [Min(0.1f)]
    [SerializeField] private float respawnDelay = 3f;

    [Header("Wygląd i Lewitacja")]
    [SerializeField] private SpriteRenderer visualRenderer;
    [SerializeField] private Color activeColor = Color.white;
    [SerializeField] private Color lockedColor = new Color(1f, 1f, 1f, 0.25f);

    [Min(0f)]
    [SerializeField] private float bobAmplitude = 0.1f;

    [Min(0f)]
    [SerializeField] private float bobSpeed = 3f;

    [Header("Zdarzenia (Events)")]
    public UnityEvent<PlayerController> onCollected;

    [Header("Stan w trakcie gry (tylko do odczytu)")]
    [SerializeField] private bool isActive;
    [SerializeField] private bool isCollected;
    [SerializeField] private float remainingWorkingTime;

    private Collider2D _collider;
    private Animator _animator;
    private Vector3 _basePosition;
    private float _respawnTimer;
    private float _animTimer;

    // Obsługa fizycznych monet upuszczanych przez pokonanych wrogów i bossów (podskok + grawitacja + krótkie opóźnienie zebrania).
    private bool _isRuntimeDrop;
    private bool _dropPhysicsActive;
    private Vector2 _dropVelocity;
    private float _pickupDelayTimer;
    private LayerMask _groundMask;

    public bool RequireTrigger { get => requireTrigger; set => requireTrigger = value; }
    public float WorkingTime { get => workingTime; set => workingTime = Mathf.Max(0f, value); }
    public int CoinValue { get => coinValue; set => coinValue = Mathf.Max(1, value); }
    public PlayerFilter AllowedPlayers => allowedPlayers;
    public bool IsCollected => isCollected;
    public bool IsRuntimeDrop => _isRuntimeDrop;

    public static void ResetTotalCoins()
    {
        SetTotalCoins(0);
    }

    /// <summary>
    /// Ustawia dokładną pulę wspólnych WispCoinów (używane przez SaveGameManager przy wczytywaniu slotu).
    /// </summary>
    public static void SetTotalCoins(int amount)
    {
        TotalCoinsCollected = Mathf.Max(0, amount);
        OnCoinsChanged?.Invoke(TotalCoinsCollected);
    }

    /// <summary>
    /// Próbuje wydać określoną liczbę WispCoinów (np. w Sklepie Noita). Zwraca false, gdy brakuje środków.
    /// </summary>
    public static bool TrySpendCoins(int amount)
    {
        if (amount <= 0) return true;
        if (TotalCoinsCollected < amount) return false;
        TotalCoinsCollected -= amount;
        OnCoinsChanged?.Invoke(TotalCoinsCollected);
        return true;
    }

    // Zapamiętany szablon grafiki i animacji Wispa (pobierany automatycznie ze scenicznych WispCoinów lub GameFontTheme),
    // dzięki czemu monety wypadające z wrogów i bossów używają dokładnie tego samego Wispa (w mniejszej skali!).
    private static Sprite _cachedWispSprite;
    private static Sprite[] _cachedWispFrames;
    private static float _cachedWispFps = 8f;
    private static RuntimeAnimatorController _cachedWispAnimator;
    private static Material _cachedWispMaterial;

    /// <summary>
    /// Wyrzuca fizyczną wiązkę mniejszych Wispów (monet) z pokonanego wroga lub bossa z lekkim podskokiem i iskrami.
    /// Używa dokładnie tej samej grafiki i animacji Wispa co pozostałe monety na mapie (w mniejszej skali 0.56 vs 0.85).
    /// </summary>
    public static void SpawnDroppedCoins(Vector3 origin, int count, int valuePerCoin = 1)
    {
        if (!CoopNet.IsAuthoritative || count <= 0) return;

        EnsureWispVisualTemplate();

        AudioManager.Play(SfxType.CoinDrop, 0.85f);
        GameParticlesUtility.SpawnJumpBurst(origin, new Color(1f, 0.88f, 0.30f, 1f), Mathf.Min(18, 4 + count * 2));

        for (int i = 0; i < count; i++)
        {
            GameObject go = new GameObject("DroppedWispCoin");
            go.transform.position = origin + new Vector3(UnityEngine.Random.Range(-0.22f, 0.22f), UnityEngine.Random.Range(0.05f, 0.28f), 0f);
            // Wyraźnie mniejszy wizualnie wisp względem statycznych WispCoinów (0.56 vs 0.85).
            go.transform.localScale = Vector3.one * 0.56f;

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = _cachedWispSprite != null ? _cachedWispSprite : ProceduralSpriteUtility.GetCoinSprite();
            sr.color = _cachedWispSprite != null ? Color.white : new Color(1f, 0.90f, 0.30f, 1f);
            sr.sortingOrder = 14;
            if (_cachedWispMaterial != null) sr.sharedMaterial = _cachedWispMaterial;

            if (_cachedWispAnimator != null)
            {
                Animator anim = go.AddComponent<Animator>();
                anim.runtimeAnimatorController = _cachedWispAnimator;
            }

            // Delikatne ciepłe światło 2D na wypadającym Wispie
            GameObject lightGo = new GameObject("DropWispLight2D");
            lightGo.transform.SetParent(go.transform, false);
            Light2D light2D = lightGo.AddComponent<Light2D>();
            light2D.lightType = Light2D.LightType.Point;
            light2D.color = new Color(1f, 0.88f, 0.36f, 1f);
            light2D.intensity = 0.62f;
            light2D.pointLightInnerRadius = 0.18f;
            light2D.pointLightOuterRadius = 1.75f;
            light2D.falloffIntensity = 0.62f;
            light2D.shadowsEnabled = false;

            CircleCollider2D col = go.AddComponent<CircleCollider2D>();
            col.isTrigger = true;
            col.radius = 0.58f;

            CoinPickup coin = go.AddComponent<CoinPickup>();
            coin.coinValue = Mathf.Max(1, valuePerCoin);
            coin.allowedPlayers = PlayerFilter.Both;
            coin.requireTrigger = false;
            coin.respawnAfterCollect = false;
            coin.coinSprite = _cachedWispSprite;
            coin.animationFrames = _cachedWispFrames;
            coin.animationFps = _cachedWispFps;

            float spreadT = count > 1 ? ((float)i / (count - 1)) * 2f - 1f : 0f;
            float vx = spreadT * UnityEngine.Random.Range(2.4f, 4.6f) + UnityEngine.Random.Range(-0.8f, 0.8f);
            float vy = UnityEngine.Random.Range(4.8f, 7.6f);
            coin.InitAsRuntimeDrop(new Vector2(vx, vy));
        }
    }

    private static void EnsureWispVisualTemplate()
    {
        if (_cachedWispSprite != null && (_cachedWispAnimator != null || (_cachedWispFrames != null && _cachedWispFrames.Length > 0)))
        {
            return;
        }

        GameObject prefab = GameFontUtility.GetWispCoinPrefab();
        if (prefab != null)
        {
            CoinPickup tpl = prefab.GetComponent<CoinPickup>();
            SpriteRenderer tplSr = prefab.GetComponent<SpriteRenderer>();
            Animator tplAnim = prefab.GetComponent<Animator>();

            if (tpl != null)
            {
                if (tpl.coinSprite != null) _cachedWispSprite = tpl.coinSprite;
                if (tpl.animationFrames != null && tpl.animationFrames.Length > 0) _cachedWispFrames = tpl.animationFrames;
                _cachedWispFps = tpl.animationFps;
            }
            if (_cachedWispSprite == null && tplSr != null && tplSr.sprite != null)
            {
                _cachedWispSprite = tplSr.sprite;
            }
            if (tplSr != null && tplSr.sharedMaterial != null)
            {
                _cachedWispMaterial = tplSr.sharedMaterial;
            }
            if (tplAnim != null && tplAnim.runtimeAnimatorController != null)
            {
                _cachedWispAnimator = tplAnim.runtimeAnimatorController;
            }
        }
    }

    private void InitAsRuntimeDrop(Vector2 initialVelocity)
    {
        _isRuntimeDrop = true;
        _dropPhysicsActive = true;
        _dropVelocity = initialVelocity;
        _pickupDelayTimer = 0.22f;
        int groundLayer = LayerMask.NameToLayer("Ground");
        _groundMask = groundLayer >= 0 ? (1 << groundLayer) : ~0;
        Activate();
    }

    /// <summary>
    /// Oznacza monetę jako wcześniej zebraną podczas wczytywania zapisu JSON (bez dźwięku i bez dodawania monet).
    /// </summary>
    public void MarkCollectedFromSave()
    {
        isCollected = true;
        isActive = false;
        UpdateVisualState();
        gameObject.SetActive(false);
    }

    private void Reset()
    {
        _collider = GetComponent<Collider2D>();
        if (_collider != null) _collider.isTrigger = true;
        visualRenderer = GetComponent<SpriteRenderer>();
    }

    private void Awake()
    {
        _collider = GetComponent<Collider2D>();
        _animator = GetComponent<Animator>();
        if (_collider != null) _collider.isTrigger = true;

        if (visualRenderer == null) visualRenderer = GetComponent<SpriteRenderer>();

        if (visualRenderer != null)
        {
            if (animationFrames != null && animationFrames.Length > 0 && animationFrames[0] != null)
            {
                visualRenderer.sprite = animationFrames[0];
            }
            else if (coinSprite != null)
            {
                visualRenderer.sprite = coinSprite;
            }
            else if (visualRenderer.sprite == null)
            {
                visualRenderer.sprite = ProceduralSpriteUtility.GetCoinSprite();
            }

            // Zapisujemy szablon graficzny z dowolnego WispCoina ze sceny dla dropów z przeciwników.
            if (!_isRuntimeDrop)
            {
                if (_cachedWispSprite == null && (coinSprite != null || visualRenderer.sprite != null))
                {
                    _cachedWispSprite = coinSprite != null ? coinSprite : visualRenderer.sprite;
                }
                if ((_cachedWispFrames == null || _cachedWispFrames.Length == 0) && animationFrames != null && animationFrames.Length > 0)
                {
                    _cachedWispFrames = animationFrames;
                    _cachedWispFps = animationFps;
                }
                if (_cachedWispAnimator == null && _animator != null && _animator.runtimeAnimatorController != null)
                {
                    _cachedWispAnimator = _animator.runtimeAnimatorController;
                }
                if (_cachedWispMaterial == null && visualRenderer.sharedMaterial != null)
                {
                    _cachedWispMaterial = visualRenderer.sharedMaterial;
                }
            }
        }

        _basePosition = transform.position;
    }

    private void Start()
    {
        if (!requireTrigger) Activate();
        else Deactivate();
    }

    private void OnValidate()
    {
        coinValue = Mathf.Max(1, coinValue);
        workingTime = Mathf.Max(0f, workingTime);
        respawnDelay = Mathf.Max(0.1f, respawnDelay);
        bobAmplitude = Mathf.Max(0f, bobAmplitude);
        bobSpeed = Mathf.Max(0f, bobSpeed);
        animationFps = Mathf.Max(1f, animationFps);
    }

    private void Update()
    {
        if (_pickupDelayTimer > 0f)
        {
            _pickupDelayTimer -= Time.deltaTime;
        }

        if (_dropPhysicsActive && !isCollected)
        {
            float dt = Time.deltaTime;
            _dropVelocity.y -= 18f * dt;
            Vector2 pos = transform.position;
            Vector2 step = _dropVelocity * dt;

            // Sprawdzenie ściany w poziomie
            if (Mathf.Abs(step.x) > 0.001f)
            {
                RaycastHit2D wallHit = Physics2D.Raycast(pos, new Vector2(Mathf.Sign(step.x), 0f), Mathf.Abs(step.x) + 0.25f, _groundMask);
                if (wallHit.collider != null && !wallHit.collider.isTrigger)
                {
                    _dropVelocity.x = -_dropVelocity.x * 0.45f;
                    step.x = 0f;
                }
            }

            // Sprawdzenie ziemi w dół
            if (_dropVelocity.y <= 0f)
            {
                RaycastHit2D floorHit = Physics2D.Raycast(pos, Vector2.down, Mathf.Abs(step.y) + 0.30f, _groundMask);
                if (floorHit.collider != null && !floorHit.collider.isTrigger)
                {
                    pos.y = floorHit.point.y + 0.32f;
                    if (Mathf.Abs(_dropVelocity.y) > 2.2f)
                    {
                        _dropVelocity.y = -_dropVelocity.y * 0.42f;
                        _dropVelocity.x *= 0.65f;
                    }
                    else
                    {
                        _dropVelocity = Vector2.zero;
                        _dropPhysicsActive = false;
                        _basePosition = new Vector3(pos.x, pos.y, 0f);
                    }
                    step.y = 0f;
                }
            }

            transform.position = new Vector3(pos.x + step.x, pos.y + step.y, 0f);
            if (!_dropPhysicsActive) _basePosition = transform.position;
        }

        if (isCollected)
        {
            if (respawnAfterCollect)
            {
                _respawnTimer -= Time.deltaTime;
                if (_respawnTimer <= 0f)
                {
                    isCollected = false;
                    if (!requireTrigger) Activate();
                    else UpdateVisualState();
                }
            }
            return;
        }

        if (isActive && workingTime > 0f)
        {
            remainingWorkingTime -= Time.deltaTime;
            if (remainingWorkingTime <= 0f)
            {
                if (destroyWhenWorkingTimeExpires)
                {
                    Destroy(gameObject);
                    return;
                }

                Deactivate();
            }
        }

        if (isActive && !_dropPhysicsActive && bobAmplitude > 0f && bobSpeed > 0f)
        {
            float yOffset = Mathf.Sin(Time.time * bobSpeed) * bobAmplitude;
            transform.position = _basePosition + new Vector3(0f, yOffset, 0f);
        }

        if (visualRenderer != null && animationFrames != null && animationFrames.Length > 0 &&
            (_animator == null || _animator.runtimeAnimatorController == null))
        {
            _animTimer += Time.deltaTime;
            int frameIndex = Mathf.FloorToInt(_animTimer * animationFps) % animationFrames.Length;
            if (animationFrames[frameIndex] != null)
            {
                visualRenderer.sprite = animationFrames[frameIndex];
            }
        }
    }

    public void SetTriggered(bool active)
    {
        if (active) Activate();
        else Deactivate();
    }

    public void Activate()
    {
        if (isCollected) return;

        isActive = true;
        remainingWorkingTime = workingTime;
        UpdateVisualState();
    }

    public void Deactivate()
    {
        isActive = false;
        remainingWorkingTime = 0f;
        transform.position = _basePosition;
        UpdateVisualState();
    }

    private void UpdateVisualState()
    {
        bool canCollect = isActive && !isCollected;

        if (_collider != null) _collider.enabled = canCollect;

        if (visualRenderer != null)
        {
            visualRenderer.enabled = !isCollected;
            visualRenderer.color = canCollect ? activeColor : lockedColor;
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        TryCollectFromCollider(other);
    }

    private void OnTriggerStay2D(Collider2D other)
    {
        TryCollectFromCollider(other);
    }

    private void TryCollectFromCollider(Collider2D other)
    {
        if (!isActive || isCollected || _pickupDelayTimer > 0f || other == null) return;

        PlayerController player = other.GetComponentInParent<PlayerController>();
        if (player == null || !IsPlayerAllowed(player)) return;

        Collect(player);
    }

    private bool IsPlayerAllowed(PlayerController player)
    {
        switch (allowedPlayers)
        {
            case PlayerFilter.Player1Only:
                return player.PlayerNumber == 1 || player.Scheme == PlayerController.ControlScheme.WASD || player.gameObject.name == "Player1";
            case PlayerFilter.Player2Only:
                return player.PlayerNumber == 2 || player.Scheme == PlayerController.ControlScheme.Arrows || player.gameObject.name == "Player2";
            default:
                return true;
        }
    }

    private void Collect(PlayerController player)
    {
        if (!CoopNet.IsAuthoritative) return;
        isCollected = true;
        isActive = false;
        TotalCoinsCollected += coinValue;

        UpdateVisualState();
        AudioManager.Play(SfxType.CoinPickup);
        GameParticlesUtility.SpawnJumpBurst(transform.position, new Color(1f, 0.90f, 0.35f, 1f), 7);
        onCollected?.Invoke(player);
        OnAnyCoinCollected?.Invoke(this, player);
        OnCoinsChanged?.Invoke(TotalCoinsCollected);
        CoopNet.BroadcastEvent(CoopNetEvent.Create(CoopNetEventKind.CoinCollected, SaveGameManager.GetPersistentId(transform), coinValue));
        SaveGameManager.NotifyCoinCollected(this);

        if (respawnAfterCollect)
        {
            _respawnTimer = respawnDelay;
        }
        else if (_isRuntimeDrop)
        {
            Destroy(gameObject);
        }
        else
        {
            // Statyczne monety na mapie wyłączamy zamiast niszczyć, aby SaveGameManager mógł zapisać ich ID.
            gameObject.SetActive(false);
        }
    }
}
