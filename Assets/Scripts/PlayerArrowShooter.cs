using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// System strzelania z łuku dla gracza: przytrzymanie przycisku ładuje moc strzału i wyświetla kropki trajektorii
/// (z podglądem odbić od luster) oraz strzałkę kierunku; puszczenie przycisku wystrzeliwuje strzałę.
/// Obsługuje klawiaturę ORAZ kontroler (Gamepad: RT lub X/Kwadrat do strzału, prawa/lewa gałka do celowania 360°, LB/RB zmiana strzał).
///
/// JAK DZIAŁA:
/// 1. Naciśnięcie klawisza 'shootKey' (Space / RightShift) lub na padzie RT / X (Kwadrat) rozpoczyna celowanie (BeginAim).
/// 2. Podczas celowania ruch gracza jest opcjonalnie blokowany ('lockMovementWhileAiming'), kierunek strzału
///    ustawiany jest z PlayerController.GetAimInputVector(), a moc rośnie zgodnie z 'chargeCurve' (zużywając opcjonalnie staminę).
/// 3. Puszczenie przycisku (lub wyczerpanie staminy przy 'autoFireWhenOutOfStamina') wywołuje FireArrow(),
///    pilnuje limitu aktywnych strzał gracza ('maxActiveArrows') i przekazuje parametry do ArrowProjectile.Launch().
///
/// JAK EDYTOWAĆ:
/// - Klawisz strzału: zmień 'Shoot Key' w Inspektorze (Space dla P1, RightShift dla P2).
/// - Siła i czas naciągu: edytuj 'Min Shoot Speed', 'Max Shoot Speed', 'Max Charge Time' oraz krzywą 'Charge Curve'.
/// - Limit strzał na gracza: zmień 'Max Active Arrows' (0 = bez limitu).
/// - Stamina przy łuku: wyłącz 'Consume Stamina On Bow Draw' albo zmniejsz 'Bow Draw Stamina Per Second'.
/// - Wygląd strzał: przypisz własny prefab 'Arrow Prefab' lub sprite 'Arrow Sprite' oraz kolory w sekcji 'Arrow Colors'.
/// </summary>
[RequireComponent(typeof(PlayerController))]
public class PlayerArrowShooter : MonoBehaviour
{
    [Header("Sterowanie (Klawiatura i Kontroler)")]
    [Tooltip("Klawisz przytrzymywany do celowania/ładowania mocy i puszczany do wystrzału (na padzie: RT lub X/Kwadrat).")]
    [SerializeField] private Key shootKey = Key.Space;

    [Tooltip("Jeśli true, gracz zatrzymuje się podczas celowania, aby kierunki (WASD/Strzałki/Gałka) sterowały kątem strzału.")]
    [SerializeField] private bool lockMovementWhileAiming = true;

    [Header("Typ strzały i odblokowania (Metroidvania)")]
    [SerializeField] private ArrowType currentArrowType = ArrowType.Standard;
    [SerializeField] private bool heavyArrowUnlocked = true;
    [SerializeField] private bool grappleArrowUnlocked = true;
    [SerializeField] private bool armorPiercingArrowUnlocked = true;
    [SerializeField] private bool fireArrowUnlocked = true;

    [Header("Stamina naciągania łuku")]
    [Tooltip("Włącza/wyłącza zużycie staminy podczas przytrzymywania naciągu łuku.")]
    [SerializeField] private bool consumeStaminaOnBowDraw = true;

    [Min(0f)]
    [SerializeField] private float bowDrawStaminaPerSecond = 18f;

    [Min(0f)]
    [SerializeField] private float minStaminaToStartAim = 5f;

    [Tooltip("Automatycznie wystrzeliwuje strzałę z aktualną mocą, gdy skończy się stamina podczas celowania.")]
    [SerializeField] private bool autoFireWhenOutOfStamina = true;

    [Header("Moc i ładowanie strzału")]
    [Min(0.1f)]
    [SerializeField] private float minShootSpeed = 8f;

    [Min(0.1f)]
    [SerializeField] private float maxShootSpeed = 24f;

    [Min(0.05f)]
    [SerializeField] private float maxChargeTime = 1.2f;

    [SerializeField] private AnimationCurve chargeCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);

    [Min(0f)]
    [SerializeField] private float fireCooldown = 0.15f;

    [Header("Celowanie")]
    [Min(0f)]
    [SerializeField] private float aimSmoothSpeed = 0f;

    [Range(-89f, 89f)]
    [SerializeField] private float defaultAimElevationDegrees = 0f;

    [Min(0f)]
    [SerializeField] private float spawnDistance = 0.75f;

    [Header("Limit aktywnych strzał")]
    [Tooltip("Maksymalna liczba strzał jednego gracza istniejących jednocześnie na scenie (0 = bez limitu).")]
    [Min(0)]
    [SerializeField] private int maxActiveArrows = 3;

    [SerializeField] private bool replaceOldestArrowWhenFull = true;

    [Header("Parametry pocisku (Arrow Projectile)")]
    [SerializeField] private ArrowProjectile arrowPrefab;
    [SerializeField] private Sprite arrowSprite;

    [Min(0f)]
    [SerializeField] private float arrowGravityScale = 1.2f;

    [Min(0.1f)]
    [SerializeField] private float arrowLifetime = 8f;

    [SerializeField] private bool arrowsStayIndefinitely = true;

    [Min(0f)]
    [SerializeField] private float arrowStuckLifetime = 4f;

    [SerializeField] private bool useOneWayArrowPlatforms = true;

    [Min(0f)]
    [SerializeField] private float arrowKnockbackForce = 7f;

    [Min(0f)]
    [SerializeField] private float baseArrowDamage = 25f;

    [SerializeField] private Vector2 arrowScale = new Vector2(0.85f, 0.85f);
    [SerializeField] private LayerMask arrowHitLayers;

    [Header("Statystyki strzał specjalnych")]
    [Min(0.5f)]
    [SerializeField] private float heavyGravityMultiplier = 1.85f;
    [Min(0.1f)]
    [SerializeField] private float heavyWeight = 1.5f;
    [Min(0f)]
    [SerializeField] private float heavyKnockbackMultiplier = 1.75f;
    [Min(2f)]
    [SerializeField] private float grapplePullSpeed = 16f;
    [Min(0.2f)]
    [SerializeField] private float grappleStopDistance = 1.0f;
    [Min(0.5f)]
    [SerializeField] private float armorPiercingSpeedMultiplier = 1.35f;
    [Min(1)]
    [SerializeField] private int armorPiercingMaxPierces = 2;

    [Header("Kolory typów strzał")]
    [SerializeField] private Color standardArrowColor = Color.white;
    [SerializeField] private Color heavyArrowColor = new Color(0.55f, 0.6f, 0.72f, 1f);
    [SerializeField] private Color grappleArrowColor = new Color(0.35f, 0.95f, 0.75f, 1f);
    [SerializeField] private Color armorPiercingArrowColor = new Color(0.75f, 0.55f, 1f, 1f);
    [SerializeField] private Color fireArrowColor = new Color(1f, 0.45f, 0.12f, 1f);

    [Header("Odbicia strzał")]
    [Min(0)]
    [SerializeField] private int maxArrowReflections = 5;

    [Min(0.05f)]
    [SerializeField] private float defaultReflectBounciness = 1f;

    [SerializeField] private LayerMask reflectiveLayers;

    [Header("Wizualizacja - Kropki trajektorii")]
    [SerializeField] private bool showTrajectoryDots = true;
    [SerializeField] private Sprite dotSprite;

    [Range(2, 40)]
    [SerializeField] private int dotCount = 12;

    [Min(0.01f)]
    [SerializeField] private float dotTimeStep = 0.06f;

    [Min(0.01f)]
    [SerializeField] private float dotStartScale = 0.18f;

    [Min(0.01f)]
    [SerializeField] private float dotEndScale = 0.08f;

    [SerializeField] private bool stopDotsAtObstacles = true;

    [Min(0)]
    [SerializeField] private int maxTrajectoryDotReflections = 2;

    [SerializeField] private LayerMask dotObstacleLayers;

    [Header("Wizualizacja - Wskaźnik kierunku")]
    [SerializeField] private bool showAimArrowVisual = true;

    [Min(0f)]
    [SerializeField] private float aimArrowDistance = 0.9f;

    [SerializeField] private Vector2 aimArrowMinScale = new Vector2(0.7f, 0.7f);
    [SerializeField] private Vector2 aimArrowMaxScale = new Vector2(1.25f, 0.95f);
    [SerializeField] private Color lowPowerColor = new Color(1f, 0.95f, 0.45f, 1f);
    [SerializeField] private Color highPowerColor = new Color(1f, 0.3f, 0.15f, 1f);
    [SerializeField] private int visualSortingOrder = 10;

    [Header("Podgląd w trakcie gry (tylko do odczytu)")]
    [SerializeField] private bool isAiming;
    [SerializeField] private Vector2 aimDirection = Vector2.right;
    [SerializeField] private float currentChargeNormalized;
    [SerializeField] private float currentShootPower;
    [SerializeField] private int activeArrowCount;

    public event Action<ArrowType> OnArrowTypeChanged;

    private PlayerController _player;
    private PlayerVitals _vitals;
    private Collider2D _playerCollider;

    private Transform _visualRoot;
    private SpriteRenderer _aimArrowRenderer;
    private readonly List<SpriteRenderer> _dotRenderers = new List<SpriteRenderer>();
    private readonly List<ArrowProjectile> _activeArrows = new List<ArrowProjectile>();
    private readonly RaycastHit2D[] _raycastHits = new RaycastHit2D[8];

    private float _chargeTimer;
    private float _cooldownTimer;
    private bool _wasShootHeld;

    public bool IsAiming => isAiming;
    public Vector2 AimDirection => aimDirection;
    public float CurrentChargeNormalized => currentChargeNormalized;
    public float CurrentShootPower => currentShootPower;
    public ArrowType CurrentArrowType => currentArrowType;
    public int ActiveArrowCount
    {
        get
        {
            PruneActiveArrows();
            return _activeArrows.Count;
        }
    }

    public Key ShootKey { get => shootKey; set => shootKey = value; }
    public bool ConsumeStaminaOnBowDraw { get => consumeStaminaOnBowDraw; set => consumeStaminaOnBowDraw = value; }
    public float BowDrawStaminaPerSecond { get => bowDrawStaminaPerSecond; set => bowDrawStaminaPerSecond = Mathf.Max(0f, value); }
    public float MinShootSpeed { get => minShootSpeed; set => minShootSpeed = Mathf.Max(0.1f, value); }
    public float MaxShootSpeed { get => maxShootSpeed; set => maxShootSpeed = Mathf.Max(minShootSpeed, value); }
    public float MaxChargeTime { get => maxChargeTime; set => maxChargeTime = Mathf.Max(0.05f, value); }
    public float BaseArrowDamage { get => baseArrowDamage; set => baseArrowDamage = Mathf.Max(1f, value); }
    public int MaxActiveArrows { get => maxActiveArrows; set => maxActiveArrows = Mathf.Max(0, value); }
    public bool ReplaceOldestArrowWhenFull { get => replaceOldestArrowWhenFull; set => replaceOldestArrowWhenFull = value; }
    public bool ArrowsStayIndefinitely { get => arrowsStayIndefinitely; set => arrowsStayIndefinitely = value; }

    public bool HeavyArrowUnlocked => heavyArrowUnlocked;
    public bool GrappleArrowUnlocked => grappleArrowUnlocked;
    public bool ArmorPiercingArrowUnlocked => armorPiercingArrowUnlocked;
    public bool FireArrowUnlocked => fireArrowUnlocked;

    private void Reset()
    {
        AutoConfigureDefaults();
    }

    private void Awake()
    {
        _player = GetComponent<PlayerController>();
        _vitals = GetComponent<PlayerVitals>();
        _playerCollider = GetComponent<Collider2D>();

        EnsureLayerMasks();
        CreateVisualObjects();
        SetVisualsActive(false);

        if (!IsArrowTypeUnlocked(currentArrowType))
        {
            currentArrowType = ArrowType.Standard;
        }
    }

    private void OnValidate()
    {
        minShootSpeed = Mathf.Max(0.1f, minShootSpeed);
        maxShootSpeed = Mathf.Max(minShootSpeed, maxShootSpeed);
        maxChargeTime = Mathf.Max(0.05f, maxChargeTime);
        fireCooldown = Mathf.Max(0f, fireCooldown);
        bowDrawStaminaPerSecond = Mathf.Max(0f, bowDrawStaminaPerSecond);
        minStaminaToStartAim = Mathf.Max(0f, minStaminaToStartAim);
        aimSmoothSpeed = Mathf.Max(0f, aimSmoothSpeed);
        spawnDistance = Mathf.Max(0f, spawnDistance);
        maxActiveArrows = Mathf.Max(0, maxActiveArrows);
        arrowGravityScale = Mathf.Max(0f, arrowGravityScale);
        arrowLifetime = Mathf.Max(0.1f, arrowLifetime);
        arrowStuckLifetime = Mathf.Max(0f, arrowStuckLifetime);
        arrowKnockbackForce = Mathf.Max(0f, arrowKnockbackForce);
        baseArrowDamage = Mathf.Max(0f, baseArrowDamage);
        maxArrowReflections = Mathf.Max(0, maxArrowReflections);
        defaultReflectBounciness = Mathf.Max(0.05f, defaultReflectBounciness);
        dotCount = Mathf.Clamp(dotCount, 2, 40);
        dotTimeStep = Mathf.Max(0.01f, dotTimeStep);
        dotStartScale = Mathf.Max(0.01f, dotStartScale);
        dotEndScale = Mathf.Max(0.01f, dotEndScale);
        maxTrajectoryDotReflections = Mathf.Max(0, maxTrajectoryDotReflections);
        aimArrowDistance = Mathf.Max(0f, aimArrowDistance);
    }

    private void OnDisable()
    {
        CancelAimIfActive();
    }

    /// <summary>
    /// Bezpiecznie przerywa celowanie (np. przy śmierci, odrodzeniu na checkpoincie lub wyłączeniu obiektu).
    /// </summary>
    public void CancelAimIfActive()
    {
        if (isAiming)
        {
            CancelAim();
        }
        _wasShootHeld = false;
    }

    private void Update()
    {
        if (Time.timeScale <= 0f)
        {
            return;
        }

        if (_player != null && _player.IsDowned)
        {
            CancelAimIfActive();
            return;
        }

        if (_cooldownTimer > 0f)
        {
            _cooldownTimer -= Time.deltaTime;
        }

        PruneActiveArrows();
        activeArrowCount = _activeArrows.Count;

        bool shootHeld = ReadShootHeld();
        bool shootPressedThisFrame = shootHeld && !_wasShootHeld;
        _wasShootHeld = shootHeld;

        if (!isAiming)
        {
            if (shootPressedThisFrame && _cooldownTimer <= 0f && CanStartOrFireArrow() && HasEnoughStaminaToAim())
            {
                BeginAim();
            }
        }
        else
        {
            if (shootHeld)
            {
                if (consumeStaminaOnBowDraw && _vitals != null)
                {
                    bool hasRemaining = _vitals.ConsumeStaminaContinuous(bowDrawStaminaPerSecond * Time.deltaTime);
                    if (!hasRemaining && autoFireWhenOutOfStamina)
                    {
                        FireArrow();
                        return;
                    }
                }

                UpdateAimAndCharge(Time.deltaTime);
                UpdateVisuals();
            }
            else
            {
                // Reagujemy na każde puszczenie przycisku (nawet jeśli przycisk puszczono w trakcie Pauzy!),
                // dzięki czemu gracz nigdy nie utknie w stanie celowania.
                FireArrow();
            }
        }
    }

    /// <summary>
    /// Odczytuje stan przycisku strzału jednocześnie z klawiatury (shootKey) i przypisanego kontrolera (RT lub X/Kwadrat).
    /// </summary>
    private bool ReadShootHeld()
    {
        if (_player != null && !CoopNet.IsLocalPlayer(_player.PlayerNumber))
        {
            return CoopNet.TryGetRemoteInputFrame(_player.PlayerNumber, out CoopPlayerInputFrame remote) && remote.shootHeld;
        }

        bool keyHeld = false;
        Keyboard keyboard = (_player == null || _player.EnableKeyboardInput) ? Keyboard.current : null;
        if (keyboard != null && shootKey != Key.None)
        {
            var keyControl = keyboard[shootKey];
            if (keyControl != null && keyControl.isPressed)
            {
                keyHeld = true;
            }
        }

        bool padHeld = false;
        Gamepad pad = _player != null ? _player.AssignedGamepad : null;
        if (pad != null)
        {
            float threshold = _player != null ? _player.TriggerThreshold : 0.35f;
            if (pad.rightTrigger.ReadValue() >= threshold || pad.buttonWest.isPressed)
            {
                padHeld = true;
            }
        }

        return keyHeld || padHeld;
    }

    public bool IsArrowTypeUnlocked(ArrowType type)
    {
        switch (type)
        {
            case ArrowType.Standard: return true;
            case ArrowType.Heavy: return heavyArrowUnlocked;
            case ArrowType.Grapple: return grappleArrowUnlocked;
            case ArrowType.ArmorPiercing: return armorPiercingArrowUnlocked;
            case ArrowType.Fire: return fireArrowUnlocked;
            default: return false;
        }
    }

    public void SetArrowTypeUnlocked(ArrowType type, bool unlocked)
    {
        switch (type)
        {
            case ArrowType.Heavy: heavyArrowUnlocked = unlocked; break;
            case ArrowType.Grapple: grappleArrowUnlocked = unlocked; break;
            case ArrowType.ArmorPiercing: armorPiercingArrowUnlocked = unlocked; break;
            case ArrowType.Fire: fireArrowUnlocked = unlocked; break;
        }

        if (!IsArrowTypeUnlocked(currentArrowType))
        {
            SetArrowType(ArrowType.Standard);
        }
        else
        {
            OnArrowTypeChanged?.Invoke(currentArrowType);
        }
    }

    public void SetArrowType(ArrowType type)
    {
        if (!IsArrowTypeUnlocked(type))
        {
            return;
        }

        if (currentArrowType != type)
        {
            currentArrowType = type;
            OnArrowTypeChanged?.Invoke(currentArrowType);
        }
    }

    /// <summary>
    /// Przełącza na kolejny (+1) lub poprzedni (-1) odblokowany typ strzały.
    /// </summary>
    public void CycleArrowType(int direction = 1)
    {
        ArrowType[] values = (ArrowType[])Enum.GetValues(typeof(ArrowType));
        int currentIndex = Array.IndexOf(values, currentArrowType);
        int step = direction >= 0 ? 1 : -1;

        for (int offset = 1; offset <= values.Length; offset++)
        {
            int idx = (currentIndex + offset * step) % values.Length;
            if (idx < 0) idx += values.Length;

            ArrowType candidate = values[idx];
            if (IsArrowTypeUnlocked(candidate))
            {
                if (candidate != currentArrowType)
                {
                    currentArrowType = candidate;
                    OnArrowTypeChanged?.Invoke(currentArrowType);
                }
                return;
            }
        }
    }

    public void ClearActiveArrows()
    {
        for (int i = _activeArrows.Count - 1; i >= 0; i--)
        {
            if (_activeArrows[i] != null)
            {
                Destroy(_activeArrows[i].gameObject);
            }
        }

        _activeArrows.Clear();
        activeArrowCount = 0;
    }

    private bool HasEnoughStaminaToAim()
    {
        if (!consumeStaminaOnBowDraw || _vitals == null)
        {
            return true;
        }

        return _vitals.HasStamina(minStaminaToStartAim);
    }

    private bool CanStartOrFireArrow()
    {
        if (maxActiveArrows <= 0 || replaceOldestArrowWhenFull)
        {
            return true;
        }

        PruneActiveArrows();
        return _activeArrows.Count < maxActiveArrows;
    }

    private void EnforceArrowLimitBeforeSpawn()
    {
        PruneActiveArrows();
        if (maxActiveArrows <= 0 || !replaceOldestArrowWhenFull)
        {
            return;
        }

        while (_activeArrows.Count >= maxActiveArrows && _activeArrows.Count > 0)
        {
            ArrowProjectile oldest = _activeArrows[0];
            _activeArrows.RemoveAt(0);
            if (oldest != null)
            {
                Destroy(oldest.gameObject);
            }
        }
    }

    private void PruneActiveArrows()
    {
        for (int i = _activeArrows.Count - 1; i >= 0; i--)
        {
            if (_activeArrows[i] == null)
            {
                _activeArrows.RemoveAt(i);
            }
        }
    }

    private void HandleArrowDestroyed(ArrowProjectile arrow)
    {
        _activeArrows.Remove(arrow);
        activeArrowCount = _activeArrows.Count;
    }

    private void AutoConfigureDefaults()
    {
        PlayerController pc = GetComponent<PlayerController>();
        if (pc != null)
        {
            shootKey = pc.Scheme == PlayerController.ControlScheme.Arrows ? Key.RightShift : Key.Space;
        }

        EnsureLayerMasks();
    }

    private void EnsureLayerMasks()
    {
        int groundLayer = LayerMask.NameToLayer("Ground");
        int defaultLayer = LayerMask.NameToLayer("Default");

        if (dotObstacleLayers.value == 0 && groundLayer >= 0)
        {
            dotObstacleLayers = 1 << groundLayer;
        }

        if (arrowHitLayers.value == 0)
        {
            int mask = 0;
            if (groundLayer >= 0) mask |= 1 << groundLayer;
            if (defaultLayer >= 0) mask |= 1 << defaultLayer;
            arrowHitLayers = mask != 0 ? mask : ~0;
        }
    }

    private void BeginAim()
    {
        isAiming = true;
        _chargeTimer = 0f;
        aimDirection = GetDefaultAimDirection();

        if (lockMovementWhileAiming && _player != null)
        {
            _player.IsMovementLocked = true;
        }

        UpdateChargeValues();
        EnsureDotPool();
        SetVisualsActive(true);
        UpdateVisuals();
    }

    private void CancelAim()
    {
        isAiming = false;
        _chargeTimer = 0f;
        currentChargeNormalized = 0f;
        currentShootPower = minShootSpeed;

        if (_player != null)
        {
            _player.IsMovementLocked = false;
        }

        SetVisualsActive(false);
    }

    private Vector2 GetDefaultAimDirection()
    {
        Vector2 facing = _player != null ? _player.FacingDirection : Vector2.right;
        if (facing.sqrMagnitude < 0.01f)
        {
            facing = Vector2.right;
        }

        float sign = Mathf.Sign(facing.x);
        float rad = defaultAimElevationDegrees * Mathf.Deg2Rad;
        return new Vector2(Mathf.Cos(rad) * sign, Mathf.Sin(rad)).normalized;
    }

    private void UpdateAimAndCharge(float deltaTime)
    {
        Vector2 inputDir = _player != null ? _player.GetAimInputVector() : Vector2.zero;
        if (inputDir.sqrMagnitude > 0.01f)
        {
            Vector2 targetDir = inputDir.normalized;
            if (aimSmoothSpeed <= 0f)
            {
                aimDirection = targetDir;
            }
            else
            {
                float currentAngle = Mathf.Atan2(aimDirection.y, aimDirection.x) * Mathf.Rad2Deg;
                float targetAngle = Mathf.Atan2(targetDir.y, targetDir.x) * Mathf.Rad2Deg;
                float nextAngle = Mathf.MoveTowardsAngle(currentAngle, targetAngle, aimSmoothSpeed * deltaTime);
                float rad = nextAngle * Mathf.Deg2Rad;
                aimDirection = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            }
        }

        _chargeTimer = Mathf.Min(maxChargeTime, _chargeTimer + deltaTime);
        UpdateChargeValues();
    }

    private void UpdateChargeValues()
    {
        float rawNormalized = maxChargeTime > 0f ? Mathf.Clamp01(_chargeTimer / maxChargeTime) : 1f;
        currentChargeNormalized = chargeCurve != null ? Mathf.Clamp01(chargeCurve.Evaluate(rawNormalized)) : rawNormalized;
        float speedMult = currentArrowType == ArrowType.ArmorPiercing ? armorPiercingSpeedMultiplier : 1f;
        currentShootPower = Mathf.Lerp(minShootSpeed, maxShootSpeed, currentChargeNormalized) * speedMult;
    }

    private float GetActiveArrowGravityScale()
    {
        return currentArrowType == ArrowType.Heavy ? arrowGravityScale * heavyGravityMultiplier : arrowGravityScale;
    }

    private float GetArrowDamage(ArrowType type)
    {
        switch (type)
        {
            case ArrowType.Heavy: return baseArrowDamage * 1.6f;
            case ArrowType.ArmorPiercing: return baseArrowDamage * 1.4f;
            case ArrowType.Fire: return baseArrowDamage * 1.2f;
            case ArrowType.Grapple: return baseArrowDamage * 0.6f;
            default: return baseArrowDamage;
        }
    }

    private Color GetArrowColor(ArrowType type)
    {
        switch (type)
        {
            case ArrowType.Heavy: return heavyArrowColor;
            case ArrowType.Grapple: return grappleArrowColor;
            case ArrowType.ArmorPiercing: return armorPiercingArrowColor;
            case ArrowType.Fire: return fireArrowColor;
            default: return standardArrowColor;
        }
    }

    private void FireArrow()
    {
        if (!CanStartOrFireArrow())
        {
            CancelAim();
            return;
        }

        EnforceArrowLimitBeforeSpawn();
        UpdateChargeValues();

        Vector2 dir = aimDirection.sqrMagnitude > 0.01f ? aimDirection.normalized : Vector2.right;
        Vector2 launchOrigin = (Vector2)transform.position;
        Vector2 spawnPos = launchOrigin + dir * spawnDistance;
        Vector2 launchVelocity = dir * currentShootPower;

        ArrowProjectile projectile = SpawnArrowInstance(spawnPos);
        projectile.SetLaunchAimInfo(currentChargeNormalized, _chargeTimer);
        _activeArrows.Add(projectile);
        activeArrowCount = _activeArrows.Count;

        float weight = currentArrowType == ArrowType.Heavy ? heavyWeight : 0f;
        float knockback = currentArrowType == ArrowType.Heavy
            ? arrowKnockbackForce * heavyKnockbackMultiplier
            : arrowKnockbackForce;

        projectile.Launch(
            currentArrowType,
            launchVelocity,
            GetActiveArrowGravityScale(),
            _player,
            _playerCollider,
            arrowHitLayers,
            reflectiveLayers,
            maxArrowReflections,
            defaultReflectBounciness,
            arrowLifetime,
            arrowsStayIndefinitely,
            arrowStuckLifetime,
            useOneWayArrowPlatforms,
            knockback,
            weight,
            armorPiercingMaxPierces,
            grapplePullSpeed,
            grappleStopDistance,
            arrowSprite,
            GetArrowColor(currentArrowType),
            HandleArrowDestroyed,
            GetArrowDamage(currentArrowType),
            launchOrigin);

        _cooldownTimer = fireCooldown;
        AudioManager.Play(SfxType.BowRelease);
        CancelAim();
    }

    private ArrowProjectile SpawnArrowInstance(Vector2 spawnPos)
    {
        if (arrowPrefab != null)
        {
            return Instantiate(arrowPrefab, spawnPos, Quaternion.identity);
        }

        GameObject arrowObj = new GameObject($"{gameObject.name}_{currentArrowType}Arrow");
        arrowObj.transform.position = spawnPos;
        arrowObj.transform.localScale = new Vector3(arrowScale.x, arrowScale.y, 1f);

        SpriteRenderer sr = arrowObj.AddComponent<SpriteRenderer>();
        sr.sprite = arrowSprite != null ? arrowSprite : ProceduralSpriteUtility.GetArrowSprite();
        sr.color = GetArrowColor(currentArrowType);
        sr.sortingOrder = visualSortingOrder;

        Rigidbody2D rb = arrowObj.AddComponent<Rigidbody2D>();
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;

        BoxCollider2D col = arrowObj.AddComponent<BoxCollider2D>();
        col.isTrigger = true;
        col.size = new Vector2(0.85f, 0.22f);

        return arrowObj.AddComponent<ArrowProjectile>();
    }

    private void CreateVisualObjects()
    {
        GameObject rootObj = new GameObject("AimVisuals");
        rootObj.transform.SetParent(transform, false);
        _visualRoot = rootObj.transform;

        GameObject arrowVisObj = new GameObject("AimArrowVisual");
        arrowVisObj.transform.SetParent(_visualRoot, false);
        _aimArrowRenderer = arrowVisObj.AddComponent<SpriteRenderer>();
        _aimArrowRenderer.sprite = arrowSprite != null ? arrowSprite : ProceduralSpriteUtility.GetArrowSprite();
        _aimArrowRenderer.sortingOrder = visualSortingOrder;

        EnsureDotPool();
    }

    private void EnsureDotPool()
    {
        if (_visualRoot == null)
        {
            return;
        }

        Sprite resolvedDotSprite = dotSprite != null ? dotSprite : ProceduralSpriteUtility.GetCircleSprite();

        while (_dotRenderers.Count < dotCount)
        {
            GameObject dotObj = new GameObject($"TrajectoryDot_{_dotRenderers.Count}");
            dotObj.transform.SetParent(_visualRoot, false);
            SpriteRenderer sr = dotObj.AddComponent<SpriteRenderer>();
            sr.sprite = resolvedDotSprite;
            sr.sortingOrder = visualSortingOrder;
            _dotRenderers.Add(sr);
        }

        for (int i = 0; i < _dotRenderers.Count; i++)
        {
            if (_dotRenderers[i] != null)
            {
                _dotRenderers[i].sprite = resolvedDotSprite;
            }
        }
    }

    private void SetVisualsActive(bool active)
    {
        if (_visualRoot != null)
        {
            _visualRoot.gameObject.SetActive(active);
        }
    }

    private void UpdateVisuals()
    {
        if (_visualRoot == null)
        {
            return;
        }

        EnsureDotPool();

        Color powerColor = Color.Lerp(lowPowerColor, highPowerColor, currentChargeNormalized);
        if (currentArrowType != ArrowType.Standard)
        {
            powerColor = Color.Lerp(powerColor, GetArrowColor(currentArrowType), 0.45f);
        }

        if (_aimArrowRenderer != null)
        {
            _aimArrowRenderer.enabled = showAimArrowVisual;
            if (showAimArrowVisual)
            {
                _aimArrowRenderer.sprite = arrowSprite != null ? arrowSprite : ProceduralSpriteUtility.GetArrowSprite();
                Vector2 dir = aimDirection.sqrMagnitude > 0.01f ? aimDirection.normalized : Vector2.right;
                float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;

                _aimArrowRenderer.transform.position = (Vector2)transform.position + dir * aimArrowDistance;
                _aimArrowRenderer.transform.rotation = Quaternion.Euler(0f, 0f, angle);

                Vector2 scale = Vector2.Lerp(aimArrowMinScale, aimArrowMaxScale, currentChargeNormalized);
                _aimArrowRenderer.transform.localScale = new Vector3(scale.x, scale.y, 1f);
                _aimArrowRenderer.color = powerColor;
            }
        }

        UpdateTrajectoryDots(powerColor);
    }

    private void UpdateTrajectoryDots(Color baseColor)
    {
        if (!showTrajectoryDots)
        {
            for (int i = 0; i < _dotRenderers.Count; i++)
            {
                _dotRenderers[i].enabled = false;
            }
            return;
        }

        Vector2 dir = aimDirection.sqrMagnitude > 0.01f ? aimDirection.normalized : Vector2.right;
        Vector2 origin = (Vector2)transform.position;
        Vector2 pos = origin + dir * spawnDistance;
        Vector2 vel = dir * currentShootPower;
        Vector2 gravity = Physics2D.gravity * GetActiveArrowGravityScale();

        bool hitObstacle = false;
        int reflections = 0;

        // Sprawdzamy odcinek [środek gracza -> punkt startowy strzały], aby podgląd trajektorii
        // nie zaczynał się za bliską ścianą (np. StickyWall), w którą gracz celuje z przyłożenia!
        if (stopDotsAtObstacles && TryGetSegmentObstacleHit(origin, pos, out RaycastHit2D closeHit))
        {
            ArrowReflectiveSurface surface = closeHit.collider.GetComponentInParent<ArrowReflectiveSurface>();
            bool isReflectLayer = (reflectiveLayers.value & (1 << closeHit.collider.gameObject.layer)) != 0;

            if ((surface != null || isReflectLayer) && reflections < maxTrajectoryDotReflections)
            {
                Vector2 normal = surface != null ? surface.GetWorldNormal(closeHit.normal) : closeHit.normal;
                float bounce = surface != null ? surface.BouncinessMultiplier : defaultReflectBounciness;
                pos = closeHit.point + normal * 0.03f;
                vel = Vector2.Reflect(vel, normal) * bounce;
                reflections++;
            }
            else
            {
                // Ściana blokuje tor tuż przed graczem — pokazujemy jedną kropkę w punkcie trafienia i ukrywamy resztę.
                for (int i = 0; i < _dotRenderers.Count; i++)
                {
                    SpriteRenderer dot = _dotRenderers[i];
                    if (i == 0 && dotCount > 0)
                    {
                        dot.enabled = true;
                        dot.transform.position = closeHit.point;
                        dot.transform.rotation = Quaternion.identity;
                        dot.transform.localScale = new Vector3(dotStartScale, dotStartScale, 1f);
                        Color dotColor = baseColor;
                        dotColor.a = 0.95f;
                        dot.color = dotColor;
                    }
                    else
                    {
                        dot.enabled = false;
                    }
                }
                return;
            }
        }

        for (int i = 0; i < _dotRenderers.Count; i++)
        {
            SpriteRenderer dot = _dotRenderers[i];
            if (i >= dotCount || hitObstacle)
            {
                dot.enabled = false;
                continue;
            }

            // Sub-stepping (3 podkroki na kropkę), aby kropki trajektorii precyzyjnie wyłapywały
            // nawet wąskie strumienie wiatru (WindZone2D) i dokładnie pokrywały się z lotem strzały!
            const int subSteps = 3;
            float subDt = dotTimeStep / subSteps;
            Vector2 nextPoint = pos;
            Vector2 nextVel = vel;
            for (int s = 0; s < subSteps; s++)
            {
                Vector2 subAccel = gravity + WindZone2D.GetTotalArrowWindAt(nextPoint, currentArrowType);
                nextPoint += nextVel * subDt + 0.5f * subAccel * (subDt * subDt);
                nextVel += subAccel * subDt;
            }

            if (stopDotsAtObstacles && TryGetSegmentObstacleHit(pos, nextPoint, out RaycastHit2D hit))
            {
                ArrowReflectiveSurface surface = hit.collider.GetComponentInParent<ArrowReflectiveSurface>();
                bool isReflectLayer = (reflectiveLayers.value & (1 << hit.collider.gameObject.layer)) != 0;

                if ((surface != null || isReflectLayer) && reflections < maxTrajectoryDotReflections)
                {
                    Vector2 normal = surface != null ? surface.GetWorldNormal(hit.normal) : hit.normal;
                    float bounce = surface != null ? surface.BouncinessMultiplier : defaultReflectBounciness;
                    nextPoint = hit.point + normal * 0.03f;
                    nextVel = Vector2.Reflect(nextVel, normal) * bounce;
                    reflections++;
                }
                else
                {
                    nextPoint = hit.point;
                    hitObstacle = true;
                }
            }

            float progress = dotCount > 1 ? (float)i / (dotCount - 1) : 0f;
            float scale = Mathf.Lerp(dotStartScale, dotEndScale, progress);

            Color dotColor = baseColor;
            dotColor.a = Mathf.Lerp(0.95f, 0.25f, progress);

            dot.enabled = true;
            dot.transform.position = nextPoint;
            dot.transform.rotation = Quaternion.identity;
            dot.transform.localScale = new Vector3(scale, scale, 1f);
            dot.color = dotColor;

            pos = nextPoint;
            vel = nextVel;
        }
    }

    private bool TryGetSegmentObstacleHit(Vector2 from, Vector2 to, out RaycastHit2D hit)
    {
        Vector2 delta = to - from;
        float dist = delta.magnitude;
        if (dist < 0.0001f)
        {
            hit = default;
            return false;
        }

        int mask = dotObstacleLayers.value | reflectiveLayers.value;
        ContactFilter2D filter = new ContactFilter2D
        {
            useLayerMask = false,
            useTriggers = false
        };

        int count = Physics2D.Raycast(from, delta / dist, filter, _raycastHits, dist);
        for (int i = 0; i < count; i++)
        {
            Collider2D col = _raycastHits[i].collider;
            if (col == null || col == _playerCollider || col.transform.IsChildOf(transform))
            {
                continue;
            }

            bool matchesMask = (mask & (1 << col.gameObject.layer)) != 0;
            bool isReflective = col.GetComponentInParent<ArrowReflectiveSurface>() != null;

            // Pomijamy bariery fazowe (PlayerPhaseBlock), które przepuszczają strzały.
            PlayerPhaseBlock phaseBlock = col.GetComponentInParent<PlayerPhaseBlock>();
            if (phaseBlock != null && !phaseBlock.ShouldBlockArrow(null))
            {
                continue;
            }

            if (matchesMask || isReflective)
            {
                hit = _raycastHits[i];
                return true;
            }
        }

        hit = default;
        return false;
    }
}
