using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Główny kontroler ruchu 2D gracza (platformówka co-op): chodzenie, skok z Game Feel
/// (Coyote Time 0.1s, Jump Buffering 0.1s, Variable Jump Height), podwójny skok, Dash,
/// Wall Slide / Wall Jump (z blokadą wielokrotnego odbijania od tej samej ściany), Grapple oraz Interakcja.
/// Obsługuje jednocześnie klawiaturę ORAZ kontroler (Gamepad: Xbox / PlayStation / Switch Pro).
///
/// JAK DZIAŁA:
/// - Update() odczytuje wejście z klawiatury i przypisanego kontrolera (Gamepad), aktualizuje timery
///   (Coyote Time, Jump Buffer, cooldown Dasha, blokadę sterowania po Wall Jump) oraz obraca sprite'a.
/// - FixedUpdate() wykonuje całą fizykę: wykrywanie podłoża (CheckGrounded), wykrywanie ścian (CheckWalls),
///   ruch poziomy z przyspieszeniem/tarciem, priorytety skoku (Podstawowy/Coyote -> Wall Jump -> Podwójny skok),
///   dynamiczną grawitację obliczaną dokładnie pod zadany 'jumpHeight' i 'jumpSpeed', oraz ograniczenie prędkości.
/// - Blokada wielokrotnego odbijania od tej samej ściany: po wykonaniu Wall Jump zapamiętujemy kolider ściany,
///   stronę (-1/+1) oraz współrzędną X jej powierzchni. Kolejny Wall Jump na tej samej ścianie jest zablokowany,
///   dopóki gracz nie dotknie ziemi, nie odbije się od przeciwnej ściany, nie użyje Grapple lub nie odrodzi się.
///
/// JAK EDYTOWAĆ:
/// - Sterowanie klawiaturą: zmień 'Control Scheme' (WASD dla P1 / Arrows dla P2), 'Dash Key' i 'Interact Key'.
/// - Sterowanie padem: 'Player Number' (1 lub 2) automatycznie przypisuje Gamepad 0 dla P1 i Gamepad 1 dla P2
///   (tryb AutoByPlayerNumber). Aby przypisać konkretny pad ręcznie (np. 1 pad dla P2), ustaw 'Gamepad Mode = FixedIndex'
///   i wybierz 'Fixed Gamepad Index' (0, 1...).
/// - Game Feel: dostrój 'Coyote Time' (0.1s), 'Jump Buffer Time' (0.1s), 'Jump Cut Multiplier' (0.5 = wyraźny krótki skok)
///   oraz 'Low Jump Gravity Multiplier' (większe = szybsze wyhamowanie po wczesnym puszczeniu skoku).
/// - Wall Jump: odznacz 'Prevent Repeated Same Wall Jump' w Inspektorze, jeśli w testach chcesz pozwolić na wspinaczkę po 1 ścianie.
/// </summary>
[RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
public class PlayerController : MonoBehaviour
{
    public enum ControlScheme
    {
        WASD,
        Arrows
    }

    public enum GamepadAssignmentMode
    {
        AutoByPlayerNumber,
        FixedIndex,
        Disabled
    }

    public enum JumpKind
    {
        Primary,
        Wall,
        Double
    }

    // Wspólny materiał fizyczny bez tarcia, aby gracze nie klinowali się na pionowych ścianach (bez wycieków pamięci).
    private static PhysicsMaterial2D _sharedZeroFrictionMaterial;

    [Header("Identyfikacja gracza i Klawiatura")]
    [Tooltip("Numer gracza w ko-opie (1 = P1/Kuro, 2 = P2/Shiro). Używany m.in. do automatycznego przypisania padów i triggerów.")]
    [Range(1, 4)]
    [SerializeField] private int playerNumber = 1;

    [Tooltip("Układ klawiszy ruchu na klawiaturze dla tego gracza.")]
    [SerializeField] private ControlScheme controlScheme = ControlScheme.WASD;

    [Tooltip("Klawisz Dasha (domyślnie LeftShift dla P1 i RightCtrl dla P2).")]
    [SerializeField] private Key dashKey = Key.LeftShift;

    [Tooltip("Klawisz Interakcji (kapliczki/dźwignie/checkpointy, albo zmiana typu strzały gdy nic nie ma w pobliżu).")]
    [SerializeField] private Key interactKey = Key.E;

    [Min(0.2f)]
    [SerializeField] private float interactRadius = 1.6f;

    [Header("Obsługa Kontrolera (Gamepad)")]
    [Tooltip("AutoByPlayerNumber: P1 -> Pad 0, P2 -> Pad 1. FixedIndex: wybierz ręcznie poniżej. Disabled: tylko klawiatura.")]
    [SerializeField] private GamepadAssignmentMode gamepadMode = GamepadAssignmentMode.AutoByPlayerNumber;

    [Tooltip("Indeks kontrolera używany, gdy Gamepad Mode = FixedIndex (0 = pierwszy podłączony pad).")]
    [Min(0)]
    [SerializeField] private int fixedGamepadIndex = 0;

    [Tooltip("Czy klawiatura steruje tym graczem (Menu Główne może wyłączyć klawiaturę np. w trybie 2 padów).")]
    [SerializeField] private bool enableKeyboardInput = true;

    [Tooltip("Martwa strefa gałek analogowych (zapobiega dryfowaniu drążków).")]
    [Range(0.05f, 0.5f)]
    [SerializeField] private float stickDeadzone = 0.2f;

    [Tooltip("Próg wciśnięcia spustów LT / RT traktowany jako naciśnięcie przycisku.")]
    [Range(0.1f, 0.9f)]
    [SerializeField] private float triggerThreshold = 0.35f;

    [Header("Odblokowane umiejętności (Metroidvania)")]
    [SerializeField] private bool dashUnlocked = true;
    [SerializeField] private bool wallJumpUnlocked = true;

    [Header("Ruch poziomy i limity prędkości")]
    [Tooltip("Docelowa prędkość biegu w jednostkach Unity/sekundę.")]
    [Min(0f)]
    [SerializeField] private float moveSpeed = 8f;

    [Tooltip("Przyspieszenie na ziemi (jednostki/s^2).")]
    [Min(0f)]
    [SerializeField] private float acceleration = 65f;

    [Tooltip("Przyspieszenie w powietrzu (jednostki/s^2).")]
    [Min(0f)]
    [SerializeField] private float airAcceleration = 45f;

    [Tooltip("Maksymalna dopuszczalna prędkość bezwzględna na osi X i Y.")]
    [SerializeField] private Vector2 maxVelocity = new Vector2(20f, 24f);

    [Header("Skok i Game Feel (Coyote Time / Jump Buffer / Variable Jump)")]
    [Tooltip("Docelowa wysokość pełnego skoku (w jednostkach Unity). Grawitacja wylicza się automatycznie pod tę wysokość.")]
    [Min(0.05f)]
    [SerializeField] private float jumpHeight = 3.5f;

    [Tooltip("Początkowa prędkość skoku w górę.")]
    [Min(0.1f)]
    [SerializeField] private float jumpSpeed = 13f;

    [Tooltip("Mnożnik grawitacji podczas spadania (większy = bardziej dynamiczne, 'soczyste' lądowanie).")]
    [Min(0.1f)]
    [SerializeField] private float fallGravityMultiplier = 1.5f;

    [Tooltip("Variable Jump Height: mnożnik prędkości pionowej przy wczesnym puszczeniu klawisza skoku (1 = brak skracania skoku).")]
    [Range(0.1f, 1f)]
    [SerializeField] private float jumpCutMultiplier = 0.5f;

    [Tooltip("Variable Jump Height: dodatkowy mnożnik grawitacji przy wznoszeniu, gdy przycisk skoku jest już puszczony (1 = tylko jumpCutMultiplier).")]
    [Min(1f)]
    [SerializeField] private float lowJumpGravityMultiplier = 1.35f;

    [Tooltip("Coyote Time: czas po zejściu z krawędzi, w którym gracz nadal może wykonać skok podstawowy (0.1s).")]
    [Min(0f)]
    [SerializeField] private float coyoteTime = 0.1f;

    [Tooltip("Jump Buffering: czas przed dotknięciem ziemi, przez który wciśnięcie skoku zostaje zapamiętane (0.1s).")]
    [Min(0f)]
    [SerializeField] private float jumpBufferTime = 0.1f;

    [Header("Podwójny skok (Double Jump)")]
    [Tooltip("Włącza lub wyłącza podwójny skok w powietrzu.")]
    [SerializeField] private bool doubleJumpEnabled = true;

    [Tooltip("Liczba dodatkowych skoków w powietrzu.")]
    [Min(1)]
    [SerializeField] private int maxDoubleJumps = 1;

    [Tooltip("Docelowa wysokość podwójnego skoku w jednostkach Unity.")]
    [Min(0.05f)]
    [SerializeField] private float doubleJumpHeight = 2.8f;

    [Tooltip("Początkowa prędkość podwójnego skoku w górę.")]
    [Min(0.1f)]
    [SerializeField] private float doubleJumpSpeed = 11.5f;

    [Tooltip("Zeruje prędkość spadania przed nadaniem prędkości podwójnego skoku.")]
    [SerializeField] private bool resetVerticalVelocityOnDoubleJump = true;

    [Header("Dash (Umiejętność specjalna)")]
    [Min(1f)]
    [SerializeField] private float dashSpeed = 18f;

    [Min(0.05f)]
    [SerializeField] private float dashDuration = 0.16f;

    [Min(0f)]
    [SerializeField] private float dashCooldown = 0.45f;

    [Min(0f)]
    [SerializeField] private float dashStaminaCost = 25f;

    [SerializeField] private bool requireStaminaForDash = true;
    [SerializeField] private bool allowDirectionalDash = true;

    [Min(0)]
    [SerializeField] private int maxAirDashes = 1;

    [Header("Ślizg i skok od ściany (Wall Slide & Wall Jump)")]
    [SerializeField] private LayerMask wallLayer;

    [Min(0.1f)]
    [SerializeField] private float wallCheckDistance = 0.55f;

    [SerializeField] private Vector2 wallCheckSize = new Vector2(0.14f, 0.7f);

    [Min(0.1f)]
    [SerializeField] private float wallSlideMaxFallSpeed = 2.5f;

    [SerializeField] private Vector2 wallJumpForce = new Vector2(10f, 13.5f);

    [Min(0f)]
    [SerializeField] private float wallJumpControlLockTime = 0.14f;

    [SerializeField] private bool resetDoubleJumpOnWallJump = true;

    [Tooltip("Blokuje wielokrotne odbijanie się od tej samej ściany (trzeba dotknąć ziemi lub odbić się od przeciwnej ściany).")]
    [SerializeField] private bool preventRepeatedSameWallJump = true;

    [Tooltip("Tolerancja pozioma (w jednostkach Unity) uznająca segmenty ułożone pionowo jeden na drugim za tę samą ścianę.")]
    [Min(0.05f)]
    [SerializeField] private float sameWallPlaneTolerance = 0.75f;

    [Header("Tarcie / Hamowanie")]
    [Tooltip("Hamowanie poziome na ziemi, gdy nie jest wciśnięty żaden kierunek (jednostki/s^2).")]
    [Min(0f)]
    [SerializeField] private float groundFriction = 60f;

    [Tooltip("Hamowanie poziome w powietrzu bez wejścia kierunkowego (jednostki/s^2).")]
    [Min(0f)]
    [SerializeField] private float airFriction = 12f;

    [Tooltip("Przypisuje koliderowi materiał bez tarcia, aby postać nie zacinała się o pionowe krawędzie.")]
    [SerializeField] private bool useZeroFrictionColliderMaterial = true;

    [Header("Wykrywanie podłoża (Ground Detection)")]
    [Tooltip("Punkt pod stopami gracza używany do sprawdzenia, czy stoi na ziemi.")]
    [SerializeField] private Transform groundCheck;

    [Tooltip("Rozmiar prostokąta wykrywającego podłoże w punkcie GroundCheck.")]
    [SerializeField] private Vector2 groundCheckSize = new Vector2(0.85f, 0.12f);

    [Tooltip("Warstwy traktowane jako podłoże (domyślnie Ground).")]
    [SerializeField] private LayerMask groundLayer;

    [Header("Wygląd")]
    [Tooltip("Automatycznie odbija SpriteRenderer w poziomie w kierunku ruchu.")]
    [SerializeField] private bool flipSpriteToMoveDirection = true;

    [Header("Podgląd w trakcie gry (tylko do odczytu)")]
    [SerializeField] private Vector2 currentVelocity;
    [SerializeField] private bool isGrounded;
    [SerializeField] private bool isTouchingWall;
    [SerializeField] private int wallDirection;
    [SerializeField] private bool canWallJumpCurrentWall;
    [SerializeField] private bool isWallSliding;
    [SerializeField] private bool isDashing;
    [SerializeField] private bool isGrappling;
    [SerializeField] private int remainingDoubleJumps;
    [SerializeField] private int remainingAirDashes;
    [SerializeField] private bool hasGamepadConnected;

    public event Action OnAbilitiesChanged;
    public event Action<JumpKind> OnJumped;
    public event Action<Vector2> OnDashed;

    private Rigidbody2D _rb;
    private Collider2D _collider;
    private SpriteRenderer _spriteRenderer;
    private PlayerVitals _vitals;
    private PlayerArrowShooter _shooter;

    private readonly RaycastHit2D[] _groundCastHits = new RaycastHit2D[12];
    private readonly RaycastHit2D[] _wallCastHits = new RaycastHit2D[12];
    private readonly Collider2D[] _interactHits = new Collider2D[32];

    private float _horizontalInput;
    private float _facingSign = 1f;
    private float _coyoteTimer;
    private float _jumpBufferTimer;
    private float _groundCheckIgnoreTimer;
    private float _wallJumpLockTimer;

    // Śledzenie ostatniej ściany, od której gracz wykonał Wall Jump (blokada wielokrotnego odbicia od 1 ściany).
    private Collider2D _currentWallCollider;
    private float _currentWallSurfaceX;
    private Collider2D _lastWallJumpCollider;
    private int _lastWallJumpDirection;
    private float _lastWallJumpSurfaceX;

    // Śledzenie stanu przycisków (klawiatura + pad) na potrzeby Variable Jump Height i spustów analogowych.
    private bool _isJumpHeld;
    private bool _wasJumpHeld;
    private bool _hasCutCurrentJump;
    private bool _wasLeftTriggerPressed;

    private float _dashTimer;
    private float _dashCooldownTimer;
    private Vector2 _dashDirection;

    private Vector2 _grappleTarget;
    private float _grappleSpeed;
    private float _grappleStopDistance;
    private Action _onGrappleEnded;

    private bool _jumpPressedPending;
    private bool _jumpCutRequested;
    private bool _dashPressedPending;
    private bool _isDoubleJumpAscent;

    public bool IsMovementLocked { get; set; }
    public Vector2 FacingDirection => new Vector2(_facingSign, 0f);
    public bool IsDashing => isDashing;
    public bool IsGrappling => isGrappling;
    public bool IsWallSliding => isWallSliding;
    public int WallDirection => wallDirection;
    public bool IsDowned => _vitals != null && _vitals.IsDowned;
    public int PlayerNumber { get => playerNumber; set => playerNumber = Mathf.Clamp(value, 1, 4); }
    public bool EnableKeyboardInput { get => enableKeyboardInput; set => enableKeyboardInput = value; }
    public GamepadAssignmentMode GamepadMode { get => gamepadMode; set => gamepadMode = value; }
    public int FixedGamepadIndex { get => fixedGamepadIndex; set => fixedGamepadIndex = Mathf.Max(0, value); }
    public float TriggerThreshold => triggerThreshold;
    public Gamepad AssignedGamepad => ResolveGamepad();
    public bool HasGamepadConnected => AssignedGamepad != null;

    /// <summary>
    /// Pozwala Menu Głównemu (MainMenuController) oraz konfiguracji sesji (CoopSessionConfig)
    /// przełączyć w locie tryb sterowania (Klawiatura / Pad 0 / Pad 1).
    /// </summary>
    public void ApplyInputProfile(bool useKeyboard, GamepadAssignmentMode padMode, int padIndex = 0)
    {
        enableKeyboardInput = useKeyboard;
        gamepadMode = padMode;
        fixedGamepadIndex = Mathf.Max(0, padIndex);
    }

    public ControlScheme Scheme
    {
        get => controlScheme;
        set => controlScheme = value;
    }

    public bool DashUnlocked
    {
        get => dashUnlocked;
        set
        {
            if (dashUnlocked != value)
            {
                dashUnlocked = value;
                OnAbilitiesChanged?.Invoke();
            }
        }
    }

    public bool WallJumpUnlocked
    {
        get => wallJumpUnlocked;
        set
        {
            if (wallJumpUnlocked != value)
            {
                wallJumpUnlocked = value;
                OnAbilitiesChanged?.Invoke();
            }
        }
    }

    public bool DoubleJumpEnabled
    {
        get => doubleJumpEnabled;
        set
        {
            if (doubleJumpEnabled != value)
            {
                doubleJumpEnabled = value;
                OnAbilitiesChanged?.Invoke();
            }
        }
    }

    public Key DashKey { get => dashKey; set => dashKey = value; }
    public Key InteractKey { get => interactKey; set => interactKey = value; }
    public float MoveSpeed { get => moveSpeed; set => moveSpeed = Mathf.Max(0f, value); }
    public float Acceleration { get => acceleration; set => acceleration = Mathf.Max(0f, value); }
    public float AirAcceleration { get => airAcceleration; set => airAcceleration = Mathf.Max(0f, value); }
    public Vector2 MaxVelocity { get => maxVelocity; set => maxVelocity = new Vector2(Mathf.Max(0f, value.x), Mathf.Max(0f, value.y)); }
    public float JumpHeight { get => jumpHeight; set => jumpHeight = Mathf.Max(0.05f, value); }
    public float JumpSpeed { get => jumpSpeed; set => jumpSpeed = Mathf.Max(0.1f, value); }
    public int MaxDoubleJumps { get => maxDoubleJumps; set => maxDoubleJumps = Mathf.Max(1, value); }
    public float DoubleJumpHeight { get => doubleJumpHeight; set => doubleJumpHeight = Mathf.Max(0.05f, value); }
    public float DoubleJumpSpeed { get => doubleJumpSpeed; set => doubleJumpSpeed = Mathf.Max(0.1f, value); }
    public float DashSpeed { get => dashSpeed; set => dashSpeed = Mathf.Max(1f, value); }
    public float DashDuration { get => dashDuration; set => dashDuration = Mathf.Max(0.05f, value); }
    public float DashCooldown { get => dashCooldown; set => dashCooldown = Mathf.Max(0f, value); }
    public float DashStaminaCost { get => dashStaminaCost; set => dashStaminaCost = Mathf.Max(0f, value); }
    public float GroundFriction { get => groundFriction; set => groundFriction = Mathf.Max(0f, value); }
    public float AirFriction { get => airFriction; set => airFriction = Mathf.Max(0f, value); }

    public Vector2 CurrentVelocity => currentVelocity;
    public bool IsGrounded => isGrounded;

    private void Reset()
    {
        AutoWireReferences();
    }

    private void Awake()
    {
        _rb = GetComponent<Rigidbody2D>();
        _collider = GetComponent<Collider2D>();
        _spriteRenderer = GetComponent<SpriteRenderer>();
        _vitals = GetComponent<PlayerVitals>();
        _shooter = GetComponent<PlayerArrowShooter>();

        AutoWireReferences();

        _rb.freezeRotation = true;
        _rb.interpolation = RigidbodyInterpolation2D.Interpolate;

        if (_spriteRenderer != null && _spriteRenderer.flipX)
        {
            _facingSign = -1f;
        }

        if (useZeroFrictionColliderMaterial && _collider != null && _collider.sharedMaterial == null)
        {
            if (_sharedZeroFrictionMaterial == null)
            {
                _sharedZeroFrictionMaterial = new PhysicsMaterial2D("PlayerZeroFriction")
                {
                    friction = 0f,
                    bounciness = 0f
                };
            }
            _collider.sharedMaterial = _sharedZeroFrictionMaterial;
        }

        remainingAirDashes = maxAirDashes;
        remainingDoubleJumps = doubleJumpEnabled ? maxDoubleJumps : 0;
    }

    private void OnValidate()
    {
        playerNumber = Mathf.Clamp(playerNumber, 1, 4);
        fixedGamepadIndex = Mathf.Max(0, fixedGamepadIndex);
        stickDeadzone = Mathf.Clamp(stickDeadzone, 0.05f, 0.5f);
        triggerThreshold = Mathf.Clamp(triggerThreshold, 0.1f, 0.9f);
        moveSpeed = Mathf.Max(0f, moveSpeed);
        acceleration = Mathf.Max(0f, acceleration);
        airAcceleration = Mathf.Max(0f, airAcceleration);
        maxVelocity = new Vector2(Mathf.Max(0f, maxVelocity.x), Mathf.Max(0f, maxVelocity.y));
        jumpHeight = Mathf.Max(0.05f, jumpHeight);
        jumpSpeed = Mathf.Max(0.1f, jumpSpeed);
        fallGravityMultiplier = Mathf.Max(0.1f, fallGravityMultiplier);
        jumpCutMultiplier = Mathf.Clamp(jumpCutMultiplier, 0.1f, 1f);
        lowJumpGravityMultiplier = Mathf.Max(1f, lowJumpGravityMultiplier);
        coyoteTime = Mathf.Max(0f, coyoteTime);
        jumpBufferTime = Mathf.Max(0f, jumpBufferTime);
        maxDoubleJumps = Mathf.Max(1, maxDoubleJumps);
        doubleJumpHeight = Mathf.Max(0.05f, doubleJumpHeight);
        doubleJumpSpeed = Mathf.Max(0.1f, doubleJumpSpeed);
        dashSpeed = Mathf.Max(1f, dashSpeed);
        dashDuration = Mathf.Max(0.05f, dashDuration);
        dashCooldown = Mathf.Max(0f, dashCooldown);
        dashStaminaCost = Mathf.Max(0f, dashStaminaCost);
        maxAirDashes = Mathf.Max(0, maxAirDashes);
        wallCheckDistance = Mathf.Max(0.1f, wallCheckDistance);
        wallSlideMaxFallSpeed = Mathf.Max(0.1f, wallSlideMaxFallSpeed);
        wallJumpControlLockTime = Mathf.Max(0f, wallJumpControlLockTime);
        sameWallPlaneTolerance = Mathf.Max(0.05f, sameWallPlaneTolerance);
        groundFriction = Mathf.Max(0f, groundFriction);
        airFriction = Mathf.Max(0f, airFriction);
        groundCheckSize = new Vector2(Mathf.Max(0.05f, groundCheckSize.x), Mathf.Max(0.02f, groundCheckSize.y));
        interactRadius = Mathf.Max(0.2f, interactRadius);
    }

    private void Update()
    {
        if (Time.timeScale <= 0f)
        {
            return;
        }

        ReadInput();
        UpdateTimers(Time.deltaTime);
        UpdateVisuals();
    }

    private void FixedUpdate()
    {
        if (_groundCheckIgnoreTimer > 0f)
        {
            _groundCheckIgnoreTimer -= Time.fixedDeltaTime;
        }

        CheckGrounded();
        CheckWalls();

        if (isGrappling)
        {
            UpdateGrapple();
            currentVelocity = _rb.linearVelocity;
            _jumpPressedPending = false;
            _dashPressedPending = false;
            return;
        }

        if (_dashPressedPending)
        {
            _dashPressedPending = false;
            TryStartDash();
        }

        if (isDashing)
        {
            UpdateDash(Time.fixedDeltaTime);
            currentVelocity = _rb.linearVelocity;
            _jumpPressedPending = false;
            return;
        }

        ApplyHorizontalMovement(Time.fixedDeltaTime);
        HandleJump();
        ApplyGravity();
        ApplyWallSlide();
        ClampVelocity();

        _jumpPressedPending = false;
        currentVelocity = _rb.linearVelocity;
    }

    /// <summary>
    /// Wyrzuca gracza z podaną prędkością (używane np. przez Trampolinę / JumpPad)
    /// i opcjonalnie resetuje podwójny skok, dash w powietrzu oraz blokadę Wall Jumpa.
    /// </summary>
    public void LaunchFromJumpPad(Vector2 launchVelocity, bool resetAirAbilities = true)
    {
        if (isGrappling) StopGrapple();
        isDashing = false;
        _dashTimer = 0f;
        _wallJumpLockTimer = 0f;
        _groundCheckIgnoreTimer = 0.08f;
        isGrounded = false;
        _isDoubleJumpAscent = false;
        _hasCutCurrentJump = true; // Nie ucinamy wysokości wybicia z trampoliny przy puszczeniu klawisza skoku.

        if (resetAirAbilities)
        {
            remainingDoubleJumps = doubleJumpEnabled ? maxDoubleJumps : 0;
            remainingAirDashes = maxAirDashes;
            ResetSameWallJumpTracking();
        }

        if (_rb != null)
        {
            _rb.linearVelocity = launchVelocity;
        }
    }

    /// <summary>
    /// Czyści wszystkie stany tymczasowe gracza przy odrodzeniu na checkpoincie (dash, grapple, blokady, timery).
    /// Wywoływane automatycznie przez PlayerVitals.RespawnAt().
    /// </summary>
    /// <summary>
    /// Czyści przejściowe flagi wejścia (skok, dash, bufor) przy utracie fokusu okna lub otwarciu nakładki Steam (Shift+Tab),
    /// aby żaden klawisz nie pozostał „zablokowany" podczas Steam Remote Play Together.
    /// </summary>
    public void ClearTransientInputs()
    {
        _horizontalInput = 0f;
        _jumpBufferTimer = 0f;
        _jumpPressedPending = false;
        _jumpCutRequested = false;
        _dashPressedPending = false;
        _isJumpHeld = false;
        _wasJumpHeld = false;
        _wasLeftTriggerPressed = false;
    }

    public void ResetMovementStateOnRespawn()
    {
        if (isGrappling)
        {
            StopGrapple();
        }

        isDashing = false;
        _dashTimer = 0f;
        _dashCooldownTimer = 0f;
        _coyoteTimer = 0f;
        _jumpBufferTimer = 0f;
        _wallJumpLockTimer = 0f;
        _groundCheckIgnoreTimer = 0f;
        _jumpPressedPending = false;
        _jumpCutRequested = false;
        _dashPressedPending = false;
        _isDoubleJumpAscent = false;
        _hasCutCurrentJump = false;
        IsMovementLocked = false;

        ResetSameWallJumpTracking();
        remainingDoubleJumps = doubleJumpEnabled ? maxDoubleJumps : 0;
        remainingAirDashes = maxAirDashes;

        if (_rb != null)
        {
            _rb.gravityScale = 1f;
            _rb.linearVelocity = Vector2.zero;
        }
    }

    /// <summary>
    /// Zwraca kontroler (Gamepad) przypisany do tego gracza lub null, jeśli żaden nie jest podłączony.
    /// </summary>
    public Gamepad ResolveGamepad()
    {
        if (gamepadMode == GamepadAssignmentMode.Disabled)
        {
            return null;
        }

        var pads = Gamepad.all;
        if (pads.Count == 0)
        {
            return null;
        }

        int targetIndex = gamepadMode == GamepadAssignmentMode.FixedIndex
            ? fixedGamepadIndex
            : Mathf.Max(0, playerNumber - 1);

        return targetIndex < pads.Count ? pads[targetIndex] : null;
    }

    private void AutoWireReferences()
    {
        if (groundCheck == null)
        {
            Transform child = transform.Find("GroundCheck");
            if (child != null)
            {
                groundCheck = child;
            }
        }

        int groundIndex = LayerMask.NameToLayer("Ground");
        if (groundIndex >= 0)
        {
            if (groundLayer.value == 0)
            {
                groundLayer = 1 << groundIndex;
            }

            if (wallLayer.value == 0)
            {
                wallLayer = 1 << groundIndex;
            }
        }

        if (controlScheme == ControlScheme.Arrows)
        {
            if (dashKey == Key.LeftShift) dashKey = Key.RightCtrl;
            if (interactKey == Key.E) interactKey = Key.Enter;
            if (playerNumber == 1) playerNumber = 2;
        }
        else if (gameObject.name == "Player2" && playerNumber == 1)
        {
            playerNumber = 2;
        }
    }

    /// <summary>
    /// Zwraca wektor kierunku ruchu z klawiatury ORAZ lewej gałki / krzyżaka (D-Pad) kontrolera.
    /// Używane m.in. przy kierunkowym Dashu i jako zapasowy kierunek celowania łukiem.
    /// </summary>
    public Vector2 GetMovementInputVector()
    {
        Vector2 keyVec = Vector2.zero;
        Keyboard keyboard = enableKeyboardInput ? Keyboard.current : null;
        if (keyboard != null)
        {
            if (controlScheme == ControlScheme.WASD)
            {
                keyVec.x = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
                keyVec.y = (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f);
            }
            else
            {
                keyVec.x = (keyboard.rightArrowKey.isPressed ? 1f : 0f) - (keyboard.leftArrowKey.isPressed ? 1f : 0f);
                keyVec.y = (keyboard.upArrowKey.isPressed ? 1f : 0f) - (keyboard.downArrowKey.isPressed ? 1f : 0f);
            }
        }

        Vector2 padVec = ReadGamepadMoveStick(ResolveGamepad());

        // Jeśli klawiatura nie jest wciskana, zwracamy precyzyjny wektor analogowy z pada;
        // w przeciwnym razie łączymy oba źródła, żeby oba działały bez przełączania trybów.
        if (keyVec.sqrMagnitude > 0.001f)
        {
            return keyVec;
        }

        return padVec;
    }

    /// <summary>
    /// Zwraca precyzyjny wektor celowania 360° dla łuku:
    /// jeśli gracz wychyli prawą gałkę pada, ma ona priorytet; w przeciwnym razie używa lewej gałki / D-Pada / klawiatury.
    /// </summary>
    public Vector2 GetAimInputVector()
    {
        // W trybie sieciowym Host może otrzymywać celowanie P2 z ramki sieciowej (CoopPlayerInputFrame).
        if (!CoopNet.IsLocalPlayer(playerNumber) && CoopNet.TryGetRemoteInputFrame(playerNumber, out CoopPlayerInputFrame remote))
        {
            return new Vector2(remote.aimX, remote.aimY);
        }

        Gamepad pad = ResolveGamepad();
        if (pad != null)
        {
            Vector2 rightStick = pad.rightStick.ReadValue();
            if (rightStick.magnitude >= stickDeadzone)
            {
                return rightStick;
            }
        }

        return GetMovementInputVector();
    }

    private Vector2 ReadGamepadMoveStick(Gamepad pad)
    {
        if (pad == null)
        {
            return Vector2.zero;
        }

        Vector2 stick = pad.leftStick.ReadValue();
        if (stick.magnitude < stickDeadzone)
        {
            stick = Vector2.zero;
        }

        Vector2 dpad = pad.dpad.ReadValue();
        if (dpad.sqrMagnitude > 0.01f)
        {
            return dpad;
        }

        return stick;
    }

    public void StartGrapple(Vector2 targetPoint, float pullSpeed, float stopDistance, Action onEnded = null)
    {
        _onGrappleEnded?.Invoke();
        isGrappling = true;
        isDashing = false;
        ResetSameWallJumpTracking();
        _grappleTarget = targetPoint;
        _grappleSpeed = Mathf.Max(2f, pullSpeed);
        _grappleStopDistance = Mathf.Max(0.2f, stopDistance);
        _onGrappleEnded = onEnded;
        _rb.gravityScale = 0f;
    }

    public void StopGrapple()
    {
        if (!isGrappling)
        {
            return;
        }

        isGrappling = false;
        Action callback = _onGrappleEnded;
        _onGrappleEnded = null;
        callback?.Invoke();
    }

    private void ReadInput()
    {
        // Tryb sieciowy Host/Client: jeśli ta postać należy do zdalnego gracza (np. P2 na kliencie Steam Online),
        // aplikujemy jej autorytatywną ramkę wejścia przesłaną po sieci zamiast czytać lokalną klawiaturę!
        // W trybach Local oraz Steam Remote Play Together CoopNet.IsLocalPlayer() ZAWSZE zwraca true dla obu kotów.
        if (!CoopNet.IsLocalPlayer(playerNumber))
        {
            if (CoopNet.TryGetRemoteInputFrame(playerNumber, out CoopPlayerInputFrame remote))
            {
                if (!IsDowned && remote.cycleArrowDir != 0 && _shooter != null)
                {
                    _shooter.CycleArrowType(remote.cycleArrowDir);
                }
                if (!IsMovementLocked && !IsDowned && remote.interactPressed)
                {
                    HandleInteract();
                }
                if (!IsMovementLocked && !IsDowned)
                {
                    _horizontalInput = Mathf.Clamp(remote.moveX, -1f, 1f);
                    if (remote.jumpPressed) { _jumpPressedPending = true; _jumpBufferTimer = jumpBufferTime; }
                    if (!remote.jumpHeld && _wasJumpHeld) { _jumpCutRequested = true; }
                    _isJumpHeld = remote.jumpHeld;
                    _wasJumpHeld = remote.jumpHeld;
                    if (remote.dashPressed) _dashPressedPending = true;
                }
                else
                {
                    _horizontalInput = 0f;
                    _isJumpHeld = false;
                }
            }
            else
            {
                _horizontalInput = 0f;
                _isJumpHeld = false;
            }
            return;
        }

        Keyboard keyboard = enableKeyboardInput ? Keyboard.current : null;
        Gamepad pad = ResolveGamepad();
        hasGamepadConnected = pad != null;

        // Szybka zmiana typu strzały na kontrolerze: RB (następna) / LB (poprzednia) — działa nawet podczas celowania!
        if (!IsDowned && pad != null && _shooter != null)
        {
            if (pad.rightShoulder.wasPressedThisFrame)
            {
                _shooter.CycleArrowType(1);
            }
            else if (pad.leftShoulder.wasPressedThisFrame)
            {
                _shooter.CycleArrowType(-1);
            }
        }

        // Interakcja (E / Enter na klawiaturze LUB przycisk Y / Trójkąt na padzie)
        if (!IsMovementLocked && !IsDowned)
        {
            bool interactPressed = false;
            if (keyboard != null && interactKey != Key.None)
            {
                var interactControl = keyboard[interactKey];
                if (interactControl != null && interactControl.wasPressedThisFrame)
                {
                    interactPressed = true;
                }
            }

            if (pad != null && pad.buttonNorth.wasPressedThisFrame)
            {
                interactPressed = true;
            }

            if (interactPressed)
            {
                HandleInteract();
            }
        }

        if (IsMovementLocked || IsDowned)
        {
            _horizontalInput = 0f;
            _jumpPressedPending = false;
            _jumpBufferTimer = 0f;
            _dashPressedPending = false;
            _isJumpHeld = false;
            _wasJumpHeld = false;
            _wasLeftTriggerPressed = pad != null && pad.leftTrigger.ReadValue() >= triggerThreshold;
            return;
        }

        // --- Ruch poziomy (klawiatura + pad) ---
        float keyX = 0f;
        bool keyJumpPressed = false;
        bool keyJumpHeld = false;

        if (keyboard != null)
        {
            if (controlScheme == ControlScheme.WASD)
            {
                keyX = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
                keyJumpPressed = keyboard.wKey.wasPressedThisFrame;
                keyJumpHeld = keyboard.wKey.isPressed;
            }
            else
            {
                keyX = (keyboard.rightArrowKey.isPressed ? 1f : 0f) - (keyboard.leftArrowKey.isPressed ? 1f : 0f);
                keyJumpPressed = keyboard.upArrowKey.wasPressedThisFrame;
                keyJumpHeld = keyboard.upArrowKey.isPressed;
            }
        }

        float padX = ReadGamepadMoveStick(pad).x;
        _horizontalInput = Mathf.Abs(keyX) > 0.01f ? keyX : Mathf.Clamp(padX, -1f, 1f);

        if (Mathf.Abs(_horizontalInput) > 0.05f)
        {
            _facingSign = Mathf.Sign(_horizontalInput);
        }

        // --- Skok (W / Strzałka w górę LUB A / Cross na padzie) ---
        bool padJumpPressed = pad != null && pad.buttonSouth.wasPressedThisFrame;
        bool padJumpHeld = pad != null && pad.buttonSouth.isPressed;

        bool jumpPressedThisFrame = keyJumpPressed || padJumpPressed;
        _isJumpHeld = keyJumpHeld || padJumpHeld;
        bool jumpReleasedThisFrame = !_isJumpHeld && _wasJumpHeld;
        _wasJumpHeld = _isJumpHeld;

        if (jumpPressedThisFrame)
        {
            if (isGrappling)
            {
                StopGrapple();
            }

            _jumpPressedPending = true;
            _jumpBufferTimer = jumpBufferTime;
        }

        if (jumpReleasedThisFrame)
        {
            _jumpCutRequested = true;
        }

        // --- Dash (LeftShift / RightCtrl LUB B / Circle albo spust LT na padzie) ---
        bool dashPressed = false;
        if (keyboard != null && dashKey != Key.None)
        {
            var dashControl = keyboard[dashKey];
            if (dashControl != null && dashControl.wasPressedThisFrame)
            {
                dashPressed = true;
            }
        }

        if (pad != null)
        {
            bool ltPressedNow = pad.leftTrigger.ReadValue() >= triggerThreshold;
            if (pad.buttonEast.wasPressedThisFrame || (ltPressedNow && !_wasLeftTriggerPressed))
            {
                dashPressed = true;
            }
            _wasLeftTriggerPressed = ltPressedNow;
        }
        else
        {
            _wasLeftTriggerPressed = false;
        }

        if (dashPressed)
        {
            _dashPressedPending = true;
        }
    }

    /// <summary>
    /// Zwraca najbliższy obiekt implementujący IInteractable w zasięgu 'interactRadius' (używane przez HandleInteract i InteractionPromptUI).
    /// </summary>
    public IInteractable FindNearestInteractable(out Transform nearestTransform)
    {
        nearestTransform = null;

        ContactFilter2D filter = new ContactFilter2D
        {
            useLayerMask = false,
            useTriggers = true
        };

        int count = Physics2D.OverlapCircle(transform.position, interactRadius, filter, _interactHits);
        IInteractable nearest = null;
        float bestScore = float.MaxValue;

        for (int i = 0; i < count; i++)
        {
            Collider2D col = _interactHits[i];
            if (col == null || col == _collider || col.transform.IsChildOf(transform))
            {
                continue;
            }

            MonoBehaviour[] behaviours = col.GetComponentsInParent<MonoBehaviour>();
            for (int j = 0; j < behaviours.Length; j++)
            {
                if (behaviours[j] is IInteractable interactable && interactable.CanInteract(this))
                {
                    // Odległość od rzeczywistego środka obiektu interaktywnego (kluczowe dla sąsiadujących postumentów w Sklepie Noita!)
                    // + priorytet dla podnoszenia powalonego partnera (Revive), by nie kliknąć przypadkiem dźwigni obok niego.
                    float dSq = ((Vector2)behaviours[j].transform.position - (Vector2)transform.position).sqrMagnitude;
                    float priorityBias = interactable is PlayerVitals ? -100f : 0f;
                    float score = dSq + priorityBias;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        nearest = interactable;
                        nearestTransform = behaviours[j].transform;
                    }
                }
            }
        }

        return nearest;
    }

    private void HandleInteract()
    {
        IInteractable nearest = FindNearestInteractable(out _);
        if (nearest != null)
        {
            nearest.Interact(this);
        }
        else if (_shooter != null)
        {
            _shooter.CycleArrowType();
        }
    }

    private void UpdateTimers(float deltaTime)
    {
        if (_coyoteTimer > 0f) _coyoteTimer = Mathf.Max(0f, _coyoteTimer - deltaTime);
        if (_jumpBufferTimer > 0f) _jumpBufferTimer = Mathf.Max(0f, _jumpBufferTimer - deltaTime);
        if (_wallJumpLockTimer > 0f) _wallJumpLockTimer = Mathf.Max(0f, _wallJumpLockTimer - deltaTime);
        if (_dashCooldownTimer > 0f) _dashCooldownTimer = Mathf.Max(0f, _dashCooldownTimer - deltaTime);
    }

    private void CheckGrounded()
    {
        if (_groundCheckIgnoreTimer > 0f)
        {
            isGrounded = false;
            return;
        }

        // Używamy BoxCast w dół ze strefy ściśle wewnątrz kolidera gracza (węższej o 0.06u niż ciało i startującej
        // 0.12u nad stopami) oraz sprawdzamy normalną powierzchni (hit.normal.y >= 0.65f).
        // Dzięki temu pionowa ściana (normalna X = ±1, Y = 0) NIGDY nie zostanie błędnie uznana za podłoże!
        Bounds b = _collider.bounds;
        float castWidth = Mathf.Clamp(Mathf.Min(groundCheckSize.x, b.size.x - 0.06f), 0.08f, Mathf.Max(0.08f, b.size.x - 0.04f));
        float castHeight = 0.04f;
        float startOffsetAboveFeet = Mathf.Min(0.12f, b.extents.y * 0.6f);
        float probeDepthBelowFeet = Mathf.Max(0.06f, groundCheckSize.y * 0.5f);

        Vector2 castOrigin = new Vector2(b.center.x, b.min.y + startOffsetAboveFeet);
        float castDistance = startOffsetAboveFeet + probeDepthBelowFeet;

        ContactFilter2D filter = new ContactFilter2D
        {
            useLayerMask = true,
            layerMask = groundLayer,
            useTriggers = false
        };

        int hitCount = Physics2D.BoxCast(castOrigin, new Vector2(castWidth, castHeight), 0f, Vector2.down, filter, _groundCastHits, castDistance);
        bool wasGrounded = isGrounded;
        isGrounded = false;

        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit2D hit = _groundCastHits[i];
            Collider2D col = hit.collider;
            if (col == null || col == _collider)
            {
                continue;
            }

            // Odrzucamy nakładanie początkowe (fraction == 0 może zwrócić fałszywą normalną dla ściany bocznej).
            if (hit.fraction <= 0f)
            {
                continue;
            }

            // Akceptujemy wyłącznie powierzchnie skierowane w górę (podłoga / łagodny stok, nigdy pionowa ściana!).
            if (hit.normal.y < 0.65f)
            {
                continue;
            }

            // Pomijamy kolidery ignorowane dla tego gracza (np. PlayerPhaseBlock należący do drugiego kota!).
            if (Physics2D.GetIgnoreCollision(col, _collider))
            {
                continue;
            }

            // Ignorujemy jednostronne platformy (OneWayPlatform / wbite strzały), gdy lecimy w górę.
            if (col.usedByEffector && _rb.linearVelocity.y > 0.05f)
            {
                continue;
            }

            isGrounded = true;
            break;
        }

        if (isGrounded)
        {
            // Odświeżamy Coyote Time tylko wtedy, gdy postać faktycznie stoi lub opada na ziemię (nie tuż po wybiciu).
            if (_rb.linearVelocity.y <= 0.1f)
            {
                _coyoteTimer = coyoteTime;
            }

            if (!wasGrounded || _rb.linearVelocity.y <= 0.01f)
            {
                remainingDoubleJumps = doubleJumpEnabled ? maxDoubleJumps : 0;
                remainingAirDashes = maxAirDashes;
                _isDoubleJumpAscent = false;
                _hasCutCurrentJump = false;
                ResetSameWallJumpTracking();
            }
        }
    }

    private void CheckWalls()
    {
        isTouchingWall = false;
        wallDirection = 0;
        isWallSliding = false;
        _currentWallCollider = null;
        canWallJumpCurrentWall = false;

        if (!wallJumpUnlocked || isGrounded)
        {
            return;
        }

        if (TryCheckWallSide(Vector2.right, out Collider2D rightCol, out float rightSurfaceX))
        {
            isTouchingWall = true;
            wallDirection = 1;
            _currentWallCollider = rightCol;
            _currentWallSurfaceX = rightSurfaceX;
        }
        else if (TryCheckWallSide(Vector2.left, out Collider2D leftCol, out float leftSurfaceX))
        {
            isTouchingWall = true;
            wallDirection = -1;
            _currentWallCollider = leftCol;
            _currentWallSurfaceX = leftSurfaceX;
        }

        canWallJumpCurrentWall = CanWallJumpFromCurrentWall();

        if (isTouchingWall && _rb.linearVelocity.y < 0f && Mathf.Abs(_horizontalInput) > 0.05f && Mathf.Sign(_horizontalInput) == wallDirection)
        {
            isWallSliding = true;
        }
    }

    private bool TryCheckWallSide(Vector2 dir, out Collider2D wallCollider, out float wallSurfaceX)
    {
        // BoxCast poziomo ze środka kolidera gracza z kontrolą normalnej (tylko prawdziwe pionowe ściany!).
        Bounds b = _collider.bounds;
        float castHeight = Mathf.Max(0.15f, Mathf.Min(wallCheckSize.y, b.size.y * 0.72f));
        float castDistance = b.extents.x + 0.08f;

        ContactFilter2D filter = new ContactFilter2D
        {
            useLayerMask = true,
            layerMask = wallLayer,
            useTriggers = false
        };

        int count = Physics2D.BoxCast(b.center, new Vector2(0.04f, castHeight), 0f, dir, filter, _wallCastHits, castDistance);
        for (int i = 0; i < count; i++)
        {
            RaycastHit2D hit = _wallCastHits[i];
            Collider2D col = hit.collider;
            if (col == null || col == _collider || hit.fraction <= 0f)
            {
                continue;
            }

            if (col.usedByEffector || Physics2D.GetIgnoreCollision(col, _collider))
            {
                continue;
            }

            // Ściana musi być ustawiona naprzeciwko kierunku badania (odrzuca podłogi, sufity i płaskie półki).
            if (Vector2.Dot(hit.normal, -dir) < 0.7f)
            {
                continue;
            }

            wallCollider = col;
            // Dokładna współrzędna X powierzchni ściany z trafienia BoxCast (działa pewnie także na CompositeCollider2D).
            wallSurfaceX = hit.point.x;
            return true;
        }

        wallCollider = null;
        wallSurfaceX = 0f;
        return false;
    }

    /// <summary>
    /// Sprawdza, czy gracz może odbić się od aktualnie dotykanej ściany.
    /// Blokuje wielokrotne odbijanie od tej samej ściany (zarówno jednego BoxCollidera,
    /// ułożonych pionowo segmentów, jak i pionowej ściany na TilemapCollider2D),
    /// jednocześnie pozwalając na klasyczne odbijanie między dwiema przeciwnymi ścianami.
    /// </summary>
    private bool CanWallJumpFromCurrentWall()
    {
        if (!wallJumpUnlocked || !isTouchingWall || wallDirection == 0)
        {
            return false;
        }

        if (!preventRepeatedSameWallJump || _lastWallJumpDirection == 0)
        {
            return true;
        }

        bool sameSide = wallDirection == _lastWallJumpDirection;
        if (!sameSide)
        {
            // Przeciwna strona ściany -> zawsze dozwolone!
            return true;
        }

        bool sameCollider = _currentWallCollider != null && _currentWallCollider == _lastWallJumpCollider;
        bool sameVerticalPlane = Mathf.Abs(_currentWallSurfaceX - _lastWallJumpSurfaceX) <= sameWallPlaneTolerance;

        return !(sameCollider || sameVerticalPlane);
    }

    private void ResetSameWallJumpTracking()
    {
        _lastWallJumpCollider = null;
        _lastWallJumpDirection = 0;
        _lastWallJumpSurfaceX = 0f;
    }

    private void TryStartDash()
    {
        if (!dashUnlocked || isDashing || _dashCooldownTimer > 0f)
        {
            return;
        }

        if (!isGrounded && remainingAirDashes <= 0)
        {
            return;
        }

        if (requireStaminaForDash && _vitals != null)
        {
            if (!_vitals.TryConsumeStamina(dashStaminaCost))
            {
                return;
            }
        }

        Vector2 dir = allowDirectionalDash ? GetMovementInputVector() : Vector2.zero;
        if (dir.sqrMagnitude < 0.01f)
        {
            dir = new Vector2(_facingSign, 0f);
        }
        else
        {
            dir.Normalize();
        }

        if (!isGrounded)
        {
            remainingAirDashes = Mathf.Max(0, remainingAirDashes - 1);
        }

        isDashing = true;
        _dashTimer = dashDuration;
        _dashCooldownTimer = dashCooldown;
        _dashDirection = dir;
        _rb.gravityScale = 0f;
        _rb.linearVelocity = _dashDirection * dashSpeed;
        AudioManager.Play(SfxType.Dash);
        OnDashed?.Invoke(_dashDirection);
    }

    private void UpdateDash(float fixedDeltaTime)
    {
        _dashTimer -= fixedDeltaTime;
        _rb.gravityScale = 0f;
        _rb.linearVelocity = _dashDirection * dashSpeed;

        if (_dashTimer <= 0f)
        {
            isDashing = false;
            _rb.linearVelocity = new Vector2(_rb.linearVelocity.x * 0.5f, Mathf.Min(_rb.linearVelocity.y, jumpSpeed * 0.5f));
        }
    }

    private void UpdateGrapple()
    {
        Vector2 toTarget = _grappleTarget - _rb.position;
        float dist = toTarget.magnitude;

        if (dist <= _grappleStopDistance)
        {
            StopGrapple();
            return;
        }

        _rb.gravityScale = 0f;
        _rb.linearVelocity = (toTarget / dist) * _grappleSpeed;
    }

    private void ApplyHorizontalMovement(float fixedDeltaTime)
    {
        if (_wallJumpLockTimer > 0f)
        {
            return;
        }

        Vector2 vel = _rb.linearVelocity;

        if (Mathf.Abs(_horizontalInput) > 0.01f)
        {
            float targetSpeed = _horizontalInput * moveSpeed;
            float accel = isGrounded ? acceleration : airAcceleration;
            vel.x = Mathf.MoveTowards(vel.x, targetSpeed, accel * fixedDeltaTime);
        }
        else
        {
            float friction = isGrounded ? groundFriction : airFriction;
            vel.x = Mathf.MoveTowards(vel.x, 0f, friction * fixedDeltaTime);
        }

        _rb.linearVelocity = vel;
    }

    private void HandleJump()
    {
        bool wantsJump = _jumpPressedPending || _jumpBufferTimer > 0f;
        bool jumpedThisStep = false;

        if (wantsJump)
        {
            // Priorytet 1: Skok z ziemi lub w oknie Coyote Time (0.1s).
            if (isGrounded || _coyoteTimer > 0f)
            {
                PerformPrimaryJump();
                _jumpBufferTimer = 0f;
                _coyoteTimer = 0f;
                jumpedThisStep = true;
            }
            // Priorytet 2: Wall Jump (tylko jeśli gracz nie odbija się ponownie od tej samej ściany).
            else if (canWallJumpCurrentWall)
            {
                PerformWallJump();
                _jumpBufferTimer = 0f;
                jumpedThisStep = true;
            }
            // Priorytet 3: Podwójny skok (tylko na świeże naciśnięcie albo gdy nie czekamy na lądowanie z bufora bez 2x skoku).
            else if (doubleJumpEnabled && remainingDoubleJumps > 0 && _jumpPressedPending)
            {
                PerformDoubleJump();
                _jumpBufferTimer = 0f;
                jumpedThisStep = true;
            }
        }

        // Variable Jump Height:
        // Jeśli gracz puścił przycisk skoku podczas wznoszenia (lub wykonał bardzo krótkie stuknięcie przed FixedUpdate),
        // natychmiast skracamy wysokość skoku przez jumpCutMultiplier (maksymalnie raz na skok).
        bool shouldCutJump = (_jumpCutRequested || (jumpedThisStep && !_isJumpHeld)) && !_hasCutCurrentJump;
        _jumpCutRequested = false;

        if (shouldCutJump && _rb.linearVelocity.y > 0f && jumpCutMultiplier < 1f)
        {
            Vector2 vel = _rb.linearVelocity;
            vel.y *= jumpCutMultiplier;
            _rb.linearVelocity = vel;
            _hasCutCurrentJump = true;
        }
    }

    private void PerformPrimaryJump()
    {
        Vector2 vel = _rb.linearVelocity;
        vel.y = jumpSpeed;
        _rb.linearVelocity = vel;

        isGrounded = false;
        _groundCheckIgnoreTimer = 0.08f;
        _isDoubleJumpAscent = false;
        _hasCutCurrentJump = false;
        remainingDoubleJumps = doubleJumpEnabled ? maxDoubleJumps : 0;
        AudioManager.Play(SfxType.Jump);
        OnJumped?.Invoke(JumpKind.Primary);
    }

    private void PerformWallJump()
    {
        float awayDir = -wallDirection;
        _rb.linearVelocity = new Vector2(awayDir * wallJumpForce.x, wallJumpForce.y);
        _facingSign = awayDir;
        _wallJumpLockTimer = wallJumpControlLockTime;
        _groundCheckIgnoreTimer = 0.08f;
        isWallSliding = false;
        _isDoubleJumpAscent = false;
        _hasCutCurrentJump = false;

        // Zapamiętujemy ścianę, od której właśnie odbił się gracz, aby zablokować kolejne odbicie od tej samej ściany.
        _lastWallJumpCollider = _currentWallCollider;
        _lastWallJumpDirection = wallDirection;
        _lastWallJumpSurfaceX = _currentWallSurfaceX;

        if (resetDoubleJumpOnWallJump)
        {
            remainingDoubleJumps = doubleJumpEnabled ? maxDoubleJumps : 0;
        }
        AudioManager.Play(SfxType.WallJump);
        OnJumped?.Invoke(JumpKind.Wall);
    }

    private void PerformDoubleJump()
    {
        Vector2 vel = _rb.linearVelocity;
        if (resetVerticalVelocityOnDoubleJump || vel.y < 0f)
        {
            vel.y = doubleJumpSpeed;
        }
        else
        {
            vel.y = Mathf.Max(vel.y, doubleJumpSpeed);
        }

        _rb.linearVelocity = vel;
        remainingDoubleJumps--;
        _isDoubleJumpAscent = true;
        _hasCutCurrentJump = false;
        AudioManager.Play(SfxType.DoubleJump);
        OnJumped?.Invoke(JumpKind.Double);
    }

    private void ApplyGravity()
    {
        float baseGravity = Mathf.Abs(Physics2D.gravity.y);
        if (baseGravity < 0.001f)
        {
            baseGravity = 9.81f;
        }

        float desiredGravity;
        if (_rb.linearVelocity.y > 0f)
        {
            // Wzór kinematyczny g = v^2 / (2 * h) gwarantuje dokładne osiągnięcie jumpHeight.
            float activeHeight = _isDoubleJumpAscent ? doubleJumpHeight : jumpHeight;
            float activeSpeed = _isDoubleJumpAscent ? doubleJumpSpeed : jumpSpeed;
            desiredGravity = (activeSpeed * activeSpeed) / (2f * Mathf.Max(0.05f, activeHeight));

            // Dodatkowe przyspieszenie wygaszania skoku, gdy przycisk skoku został już puszczony (Variable Jump Height).
            if (!_isJumpHeld && lowJumpGravityMultiplier > 1f)
            {
                desiredGravity *= lowJumpGravityMultiplier;
            }
        }
        else
        {
            float primaryGravity = (jumpSpeed * jumpSpeed) / (2f * Mathf.Max(0.05f, jumpHeight));
            desiredGravity = primaryGravity * fallGravityMultiplier;
            _isDoubleJumpAscent = false;
        }

        _rb.gravityScale = desiredGravity / baseGravity;
    }

    private void ApplyWallSlide()
    {
        if (!isWallSliding)
        {
            return;
        }

        Vector2 vel = _rb.linearVelocity;
        if (vel.y < -wallSlideMaxFallSpeed)
        {
            vel.y = -wallSlideMaxFallSpeed;
            _rb.linearVelocity = vel;
        }
    }

    private void ClampVelocity()
    {
        Vector2 vel = _rb.linearVelocity;
        vel.x = Mathf.Clamp(vel.x, -maxVelocity.x, maxVelocity.x);
        vel.y = Mathf.Clamp(vel.y, -maxVelocity.y, maxVelocity.y);
        _rb.linearVelocity = vel;
    }

    private void UpdateVisuals()
    {
        if (!flipSpriteToMoveDirection || _spriteRenderer == null)
        {
            return;
        }

        if (_facingSign > 0f)
        {
            _spriteRenderer.flipX = false;
        }
        else if (_facingSign < 0f)
        {
            _spriteRenderer.flipX = true;
        }
    }

    private void OnDrawGizmosSelected()
    {
        Collider2D col = _collider != null ? _collider : GetComponent<Collider2D>();
        if (col != null)
        {
            Bounds b = col.bounds;
            float castWidth = Mathf.Clamp(Mathf.Min(groundCheckSize.x, b.size.x - 0.06f), 0.08f, Mathf.Max(0.08f, b.size.x - 0.04f));
            float probeDepth = Mathf.Max(0.06f, groundCheckSize.y * 0.5f);
            Gizmos.color = isGrounded ? Color.green : Color.red;
            Gizmos.DrawWireCube(new Vector3(b.center.x, b.min.y - probeDepth * 0.5f, 0f), new Vector3(castWidth, probeDepth, 0f));

            float wallH = Mathf.Max(0.15f, Mathf.Min(wallCheckSize.y, b.size.y * 0.72f));
            float reach = b.extents.x + 0.08f;
            Gizmos.color = isTouchingWall ? (canWallJumpCurrentWall ? Color.cyan : Color.magenta) : Color.yellow;
            Gizmos.DrawWireCube(new Vector3(b.center.x + reach, b.center.y, 0f), new Vector3(0.08f, wallH, 0f));
            Gizmos.DrawWireCube(new Vector3(b.center.x - reach, b.center.y, 0f), new Vector3(0.08f, wallH, 0f));
            return;
        }

        Vector3 checkPos = groundCheck != null
            ? groundCheck.position
            : transform.position + Vector3.down * 0.5f;

        Gizmos.color = isGrounded ? Color.green : Color.red;
        Gizmos.DrawWireCube(checkPos, groundCheckSize);

        Gizmos.color = isTouchingWall ? (canWallJumpCurrentWall ? Color.cyan : Color.magenta) : Color.yellow;
        Gizmos.DrawWireCube(transform.position + Vector3.right * wallCheckDistance, wallCheckSize);
        Gizmos.DrawWireCube(transform.position + Vector3.left * wallCheckDistance, wallCheckSize);
    }
}
