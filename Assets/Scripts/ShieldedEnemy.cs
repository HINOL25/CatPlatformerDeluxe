using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Przeciwnik z tarczą (ShieldedEnemy) realizujący maszynę stanów:
/// Patrol (A <-> B) -> Prepare (obrót do gracza + ostrzeżenie '!') -> Charge (szarża z wybiciem gracza w górę) -> ReturnToPatrol.
/// Posiada kierunkową tarczę z przodu: ataki od FRONTU zadają 0 obrażeń, a ataki od TYŁU zadają pełne obrażenia.
///
/// JAK DZIAŁA:
/// - Patrol: chodzi po osi X między punktem A i B. Gdy gracz wejdzie w zasięg 'detectionRange' (i w tolerancję pionową),
///   przechodzi w stan Prepare.
/// - Prepare: zatrzymuje się, obraca twarzą do pierwszego wykrytego gracza, wyświetla '!' i odlicza 'prepareDuration'.
/// - Charge: szarżuje z prędkością 'chargeSpeed' na maksymalny dystans 'maxChargeDistance' (lub do ściany),
///   zadając 'chargeDamage' i podrzucając trafionego gracza w górę ('chargePushUpForce').
/// - ReturnToPatrol: wraca do odcinka [A, B]; jeśli po drodze zablokuje go ściana, nie zawiesza się — nadal może reagować na gracza.
/// - TakeHit(): sprawdza kierunek ataku względem aktualnego zwrotu przeciwnika (_facingSign).
///   Trafienie od przodu blokuje tarczą (0 dmg), trafienie od tyłu zmniejsza HP i nie przerywa obecnego stanu AI.
///
/// JAK EDYTOWAĆ PUNKTY PATROLU A / B:
/// Masz DWA sposoby (Transformy mają pierwszeństwo przed offsetami liczbowymi):
/// 1) OBIEKTY TRANSFORM (zalecane, używane obecnie na scenie — dzieci 'A' i 'B' pod ShieldedEnemy):
///    - W Hierarchy rozwiń obiekt ShieldedEnemy, kliknij dziecko 'A' lub 'B' i przesuń je narzędziem Move (W) w osi X w Scene View.
///    - Zaznaczając ShieldedEnemy zobaczysz zieloną linię Gizmo pokazującą dokładny odcinek patrolu.
///    - W trakcie gry (Awake) skrypt zapamiętuje światowe współrzędne X ('cachePatrolPositionsOnAwake = true')
///      i opcjonalnie odpina dzieci A/B od rodzica ('detachChildPatrolPointsOnAwake = true'), aby markery stały w miejscu.
/// 2) OFFSETY LICZBOWE (wygodne dla Prefabów bez dzieci A/B):
///    - Wyczyść pola 'Patrol Point A' i 'Patrol Point B' (ustaw na None) w Inspektorze.
///    - Wpisz wartości w 'Patrol Point A Offset X' (np. -3) i 'Patrol Point B Offset X' (np. +3) względem pozycji startowej wroga.
/// </summary>
[RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
public class ShieldedEnemy : MonoBehaviour, IDamageable
{
    public enum AIState
    {
        Patrol,
        Prepare,
        Charge,
        ReturnToPatrol,
        Dead
    }

    private static PhysicsMaterial2D _sharedZeroFrictionMaterial;

    [Header("Zdrowie i Tarcza")]
    [Min(1f)]
    [SerializeField] private float maxHealth = 100f;

    [SerializeField] private float currentHealth = 100f;

    [Tooltip("Jeśli false (domyślnie), ataki od przodu zadają 0 obrażeń niezależnie od typu strzały.")]
    [SerializeField] private bool armorPiercingBypassesShield = false;

    [Tooltip("Jeśli true, wyłącza GameObject po śmierci zamiast go niszczyć.")]
    [SerializeField] private bool disableOnDeath = true;

    [Tooltip("Styl Hollow Knight: jeśli true, zabity wróg odradza się po resecie graczy przy Checkpoincie.")]
    [SerializeField] private bool respawnOnCheckpoint = true;

    [Min(0f)]
    [SerializeField] private float deathFadeDuration = 0.35f;

    [Header("Patrol (Ruch A <-> B po osi X)")]
    [Tooltip("Opcjonalny obiekt Transform dla punktu A. Jeśli pusty, używa 'Patrol Point A Offset X'.")]
    [SerializeField] private Transform patrolPointA;

    [Tooltip("Opcjonalny obiekt Transform dla punktu B. Jeśli pusty, używa 'Patrol Point B Offset X'.")]
    [SerializeField] private Transform patrolPointB;

    [Tooltip("Zapasowe przesunięcie X od pozycji startowej dla punktu A (używane, gdy Patrol Point A == None).")]
    [SerializeField] private float patrolPointAOffsetX = -3f;

    [Tooltip("Zapasowe przesunięcie X od pozycji startowej dla punktu B (używane, gdy Patrol Point B == None).")]
    [SerializeField] private float patrolPointBOffsetX = 3f;

    [Tooltip("Zapamiętuje pozycje X punktów A/B w Awake(), żeby obiekty-dzieci nie uciekały razem z wrogiem.")]
    [SerializeField] private bool cachePatrolPositionsOnAwake = true;

    [Tooltip("Jeśli A lub B są dziećmi tego obiektu, odpina je na starcie gry, by ich ikony zostały w miejscu na mapie.")]
    [SerializeField] private bool detachChildPatrolPointsOnAwake = true;

    [Min(0.1f)]
    [SerializeField] private float patrolSpeed = 2.5f;

    [Min(0.1f)]
    [SerializeField] private float returnSpeed = 3.5f;

    [Min(0.01f)]
    [SerializeField] private float patrolEndpointTolerance = 0.08f;

    [Header("Wykrywanie gracza i Przygotowanie (Prepare)")]
    [Tooltip("Promień, w którym gracz wywołuje sekwencję Prepare -> Charge.")]
    [Min(0.5f)]
    [SerializeField] private float detectionRange = 5.5f;

    [Tooltip("Maksymalna różnica wysokości Y do wykrycia gracza (0 = ignoruj różnicę Y).")]
    [Min(0f)]
    [SerializeField] private float detectionVerticalTolerance = 2.5f;

    [Tooltip("Warstwy przeszukiwane pod kątem graczy.")]
    [SerializeField] private LayerMask playerLayers = ~0;

    [Tooltip("Opóźnienie w sekundach (po obróceniu się do gracza) przed rozpoczęciem szarży.")]
    [Min(0f)]
    [SerializeField] private float prepareDuration = 1.0f;

    [Header("Atak Szarżą (Charge)")]
    [Tooltip("Prędkość pozioma podczas szarży.")]
    [Min(0.5f)]
    [SerializeField] private float chargeSpeed = 11f;

    [Tooltip("Maksymalny dystans 'n' szarży przed powrotem do strefy patrolu.")]
    [Min(0.5f)]
    [SerializeField] private float maxChargeDistance = 6f;

    [Tooltip("Obrażenia zadawane graczowi trafionemu szarżą.")]
    [Min(0f)]
    [SerializeField] private float chargeDamage = 25f;

    [Tooltip("Prędkość pionowa (wyrzut w górę) nadawana graczowi trafionemu szarżą.")]
    [Min(0f)]
    [SerializeField] private float chargePushUpForce = 13f;

    [Tooltip("Lekkie odepchnięcie poziome podczas podrzutu.")]
    [Min(0f)]
    [SerializeField] private float chargePushHorizontalForce = 3.5f;

    [Tooltip("Dodatkowy zasięg hitboxa szarży z przodu przed koliderem.")]
    [Min(0f)]
    [SerializeField] private float chargeHitboxForwardPadding = 0.2f;

    [Header("Wykrywanie ścian")]
    [Tooltip("Warstwy traktowane jako solidne ściany zatrzymujące szarżę lub zawracające patrol.")]
    [SerializeField] private LayerMask wallLayer;

    [Min(0.05f)]
    [SerializeField] private float wallCheckDistance = 0.18f;

    [Tooltip("Przypisuje materiał bez tarcia, aby wróg nie blokował się na ścianach.")]
    [SerializeField] private bool useZeroFrictionColliderMaterial = true;

    [Header("Wygląd i Feedback")]
    [Tooltip("True, jeśli grafika bazowa patrzy w prawo (+X) przy flipX == false.")]
    [SerializeField] private bool spriteFacesRight = true;

    [Tooltip("Automatycznie tworzy wizualizację tarczy z przodu przeciwnika.")]
    [SerializeField] private bool showShieldVisual = true;

    [SerializeField] private SpriteRenderer shieldRenderer;
    [SerializeField] private Vector2 shieldWorldOffset = new Vector2(0.32f, 0.02f);
    [SerializeField] private Vector2 shieldWorldScale = new Vector2(0.55f, 0.55f);

    [Tooltip("Automatycznie wyświetla wykrzyknik '!' nad głową podczas stanu Prepare.")]
    [SerializeField] private bool showPrepareIndicator = true;

    [SerializeField] private float prepareIndicatorHeightOffset = 0.55f;
    [SerializeField] private Color prepareTint = new Color(1f, 0.72f, 0.35f, 1f);
    [SerializeField] private Color damageFlashColor = new Color(1f, 0.25f, 0.25f, 1f);
    [SerializeField] private Color shieldBlockFlashColor = new Color(0.55f, 0.95f, 1f, 1f);
    [Min(0.02f)]
    [SerializeField] private float flashDuration = 0.16f;

    [Header("Pasek zdrowia nad przeciwnikiem")]
    [SerializeField] private bool showHealthBar = true;
    [SerializeField] private bool hideHealthBarWhenFull = true;
    [SerializeField] private float healthBarHeightOffset = 0.42f;
    [SerializeField] private Vector2 healthBarSize = new Vector2(0.85f, 0.1f);

    [Header("Opcjonalna animacja klatkowa (Sprite Sheet)")]
    [SerializeField] private Sprite[] patrolFrames;
    [SerializeField] private Sprite[] chargeFrames;
    [Min(1f)]
    [SerializeField] private float patrolFrameRate = 7f;
    [Min(1f)]
    [SerializeField] private float chargeFrameRate = 14f;

    [Header("Zdarzenia (Events)")]
    public UnityEvent onPrepareStarted;
    public UnityEvent onChargeStarted;
    public UnityEvent onAttackBlocked;
    public UnityEvent<float, float> onDamaged;
    public UnityEvent onDied;

    [Header("Podgląd w trakcie gry (tylko do odczytu)")]
    [SerializeField] private AIState currentState = AIState.Patrol;
    [SerializeField] private int facingDirection = 1;
    [SerializeField] private float chargedDistanceDebug;
    [SerializeField] private float prepareRemainingDebug;

    private Rigidbody2D _rb;
    private Collider2D _collider;
    private SpriteRenderer _spriteRenderer;

    private float _patrolMinX;
    private float _patrolMaxX;
    private float _patrolTargetX;
    private Vector3 _spawnPosition;
    private float _facingSign = 1f;

    private Transform _detachedPointA;
    private Transform _detachedPointB;

    private PlayerController _targetPlayer;
    private float _prepareTimer;
    private float _chargeStartX;
    private float _deathTimer;

    private float _damageFlashTimer;
    private float _shieldBlockFlashTimer;
    private float _animTimer;
    private Color _baseSpriteColor = Color.white;
    private Color _baseShieldColor = Color.white;

    private SpriteRenderer _prepareIndicatorRenderer;
    private Transform _healthBarRoot;
    private SpriteRenderer _healthBarFillRenderer;

    private readonly Collider2D[] _playerHits = new Collider2D[16];
    private readonly Collider2D[] _wallHits = new Collider2D[8];
    private readonly Collider2D[] _chargeHits = new Collider2D[16];
    private readonly HashSet<int> _hitPlayersThisCharge = new HashSet<int>();

    public AIState CurrentState => currentState;
    public float CurrentHealth => currentHealth;
    public float MaxHealth => maxHealth;
    public float FacingSign => _facingSign;
    public Vector2 FacingVector => new Vector2(_facingSign, 0f);
    public bool IsDead => currentState == AIState.Dead;

    public float PatrolPointAOffsetX { get => patrolPointAOffsetX; set => patrolPointAOffsetX = value; }
    public float PatrolPointBOffsetX { get => patrolPointBOffsetX; set => patrolPointBOffsetX = value; }
    public float DetectionRange { get => detectionRange; set => detectionRange = Mathf.Max(0.5f, value); }
    public float PrepareDuration { get => prepareDuration; set => prepareDuration = Mathf.Max(0f, value); }
    public float MaxChargeDistance { get => maxChargeDistance; set => maxChargeDistance = Mathf.Max(0.5f, value); }
    public float ChargeDamage { get => chargeDamage; set => chargeDamage = Mathf.Max(0f, value); }
    public float ChargePushUpForce { get => chargePushUpForce; set => chargePushUpForce = Mathf.Max(0f, value); }

    private void Reset()
    {
        AutoWireWallLayer();
    }

    private void Awake()
    {
        _rb = GetComponent<Rigidbody2D>();
        _collider = GetComponent<Collider2D>();
        _spriteRenderer = GetComponent<SpriteRenderer>();

        AutoWireWallLayer();

        _rb.bodyType = RigidbodyType2D.Dynamic;
        _rb.freezeRotation = true;
        _rb.interpolation = RigidbodyInterpolation2D.Interpolate;

        if (useZeroFrictionColliderMaterial && _collider != null && _collider.sharedMaterial == null)
        {
            if (_sharedZeroFrictionMaterial == null)
            {
                _sharedZeroFrictionMaterial = new PhysicsMaterial2D("EnemyZeroFriction")
                {
                    friction = 0f,
                    bounciness = 0f
                };
            }
            _collider.sharedMaterial = _sharedZeroFrictionMaterial;
        }

        if (_spriteRenderer != null)
        {
            _baseSpriteColor = _spriteRenderer.color;
            bool flipped = _spriteRenderer.flipX;
            _facingSign = (spriteFacesRight ? !flipped : flipped) ? 1f : -1f;
            facingDirection = _facingSign >= 0f ? 1 : -1;
        }

        currentHealth = maxHealth;
        _spawnPosition = transform.position;
        if (respawnOnCheckpoint) disableOnDeath = true;
        Checkpoint.OnAllPlayersRespawnedAtCheckpoint += HandleCheckpointRespawn;

        // Jeśli punkty A/B są dziećmi tego obiektu, możemy je odpiąć na czas gry,
        // aby ich pozycja światowa (i ewentualne ikony) nie przesuwały się razem z poruszającym się wrogiem.
        if (detachChildPatrolPointsOnAwake)
        {
            if (patrolPointA != null && patrolPointA.IsChildOf(transform))
            {
                patrolPointA.SetParent(transform.parent, true);
                _detachedPointA = patrolPointA;
            }
            if (patrolPointB != null && patrolPointB.IsChildOf(transform))
            {
                patrolPointB.SetParent(transform.parent, true);
                _detachedPointB = patrolPointB;
            }
        }

        ResolvePatrolBounds();
        _patrolTargetX = _facingSign >= 0f ? _patrolMaxX : _patrolMinX;

        SetupShieldVisual();
        SetupPrepareIndicator();
        SetupHealthBar();
        SyncFacingVisuals();
        UpdateHealthBarVisual();

        currentState = AIState.Patrol;
    }

    private void OnDestroy()
    {
        Checkpoint.OnAllPlayersRespawnedAtCheckpoint -= HandleCheckpointRespawn;
        // Sprzątamy odpięte na starcie punkty-dzieci, żeby nie zostawiać śmieci w hierarchii po śmierci wroga.
        if (_detachedPointA != null) Destroy(_detachedPointA.gameObject);
        if (_detachedPointB != null) Destroy(_detachedPointB.gameObject);
    }

    private void HandleCheckpointRespawn()
    {
        if (respawnOnCheckpoint) ResetEnemy();
    }

    /// <summary>
    /// Przywraca przeciwnika z tarczą do pozycji startowej z pełnym HP i stanem Patrol (styl Hollow Knight).
    /// </summary>
    public void ResetEnemy()
    {
        currentState = AIState.Patrol;
        currentHealth = maxHealth;
        _deathTimer = 0f;
        _damageFlashTimer = 0f;
        _shieldBlockFlashTimer = 0f;
        _targetPlayer = null;
        _hitPlayersThisCharge.Clear();

        gameObject.SetActive(true);
        transform.position = _spawnPosition;
        if (_rb != null)
        {
            _rb.bodyType = RigidbodyType2D.Dynamic;
            _rb.gravityScale = 2.5f;
            _rb.position = _spawnPosition;
            _rb.linearVelocity = Vector2.zero;
        }
        if (_collider != null) _collider.enabled = true;
        if (_spriteRenderer != null) _spriteRenderer.color = _baseSpriteColor;
        if (shieldRenderer != null) shieldRenderer.color = _baseShieldColor;
        if (_prepareIndicatorRenderer != null) _prepareIndicatorRenderer.enabled = false;

        _patrolTargetX = _facingSign >= 0f ? _patrolMaxX : _patrolMinX;
        SyncFacingVisuals();
        UpdateHealthBarVisual();
    }

    private void OnValidate()
    {
        maxHealth = Mathf.Max(1f, maxHealth);
        currentHealth = Mathf.Clamp(currentHealth, 0f, maxHealth);
        deathFadeDuration = Mathf.Max(0f, deathFadeDuration);
        patrolSpeed = Mathf.Max(0.1f, patrolSpeed);
        returnSpeed = Mathf.Max(0.1f, returnSpeed);
        patrolEndpointTolerance = Mathf.Max(0.01f, patrolEndpointTolerance);
        detectionRange = Mathf.Max(0.5f, detectionRange);
        detectionVerticalTolerance = Mathf.Max(0f, detectionVerticalTolerance);
        prepareDuration = Mathf.Max(0f, prepareDuration);
        chargeSpeed = Mathf.Max(0.5f, chargeSpeed);
        maxChargeDistance = Mathf.Max(0.5f, maxChargeDistance);
        chargeDamage = Mathf.Max(0f, chargeDamage);
        chargePushUpForce = Mathf.Max(0f, chargePushUpForce);
        chargePushHorizontalForce = Mathf.Max(0f, chargePushHorizontalForce);
        chargeHitboxForwardPadding = Mathf.Max(0f, chargeHitboxForwardPadding);
        wallCheckDistance = Mathf.Max(0.05f, wallCheckDistance);
        flashDuration = Mathf.Max(0.02f, flashDuration);
        patrolFrameRate = Mathf.Max(1f, patrolFrameRate);
        chargeFrameRate = Mathf.Max(1f, chargeFrameRate);
    }

    private void Update()
    {
        if (Time.timeScale <= 0f)
        {
            return;
        }

        if (currentState == AIState.Dead)
        {
            UpdateDeathVisuals(Time.deltaTime);
            return;
        }

        UpdateFeedbackVisuals(Time.deltaTime);
        UpdateSpriteAnimation(Time.deltaTime);
    }

    private void FixedUpdate()
    {
        if (currentState == AIState.Dead)
        {
            return;
        }

        if (!cachePatrolPositionsOnAwake && (patrolPointA != null || patrolPointB != null))
        {
            ResolvePatrolBounds();
        }

        switch (currentState)
        {
            case AIState.Patrol:
                TickPatrol();
                break;

            case AIState.Prepare:
                TickPrepare(Time.fixedDeltaTime);
                break;

            case AIState.Charge:
                TickCharge();
                break;

            case AIState.ReturnToPatrol:
                TickReturnToPatrol();
                break;
        }
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (currentState == AIState.Charge && collision != null && collision.collider != null)
        {
            TryHitPlayerDuringCharge(collision.collider);
        }
    }

    private void OnCollisionStay2D(Collision2D collision)
    {
        if (currentState == AIState.Charge && collision != null && collision.collider != null)
        {
            TryHitPlayerDuringCharge(collision.collider);
        }
    }

    // -------------------------------------------------------------------------
    // Maszyna Stanów AI (Patrol -> Prepare -> Charge -> ReturnToPatrol)
    // -------------------------------------------------------------------------

    private void TickPatrol()
    {
        PlayerController playerInRange = FindFirstPlayerInRange();
        if (playerInRange != null)
        {
            EnterPrepare(playerInRange);
            return;
        }

        float currentX = _rb.position.x;
        if (_patrolMaxX - _patrolMinX <= patrolEndpointTolerance)
        {
            SetHorizontalVelocity(0f);
            return;
        }

        float deltaToTarget = _patrolTargetX - currentX;
        float moveDir = Mathf.Abs(deltaToTarget) > 0.001f ? Mathf.Sign(deltaToTarget) : _facingSign;

        if (Mathf.Abs(deltaToTarget) <= patrolEndpointTolerance || CheckWallAhead(moveDir))
        {
            _patrolTargetX = Mathf.Abs(_patrolTargetX - _patrolMaxX) < 0.01f ? _patrolMinX : _patrolMaxX;
            deltaToTarget = _patrolTargetX - currentX;
            moveDir = Mathf.Abs(deltaToTarget) > 0.001f ? Mathf.Sign(deltaToTarget) : -moveDir;
        }

        SetFacing(moveDir);
        SetHorizontalVelocity(moveDir * patrolSpeed);
    }

    private void EnterPrepare(PlayerController target)
    {
        currentState = AIState.Prepare;
        _targetPlayer = target;
        _prepareTimer = prepareDuration;
        prepareRemainingDebug = _prepareTimer;
        chargedDistanceDebug = 0f;

        if (_targetPlayer != null)
        {
            float dx = _targetPlayer.transform.position.x - _rb.position.x;
            if (Mathf.Abs(dx) > 0.01f)
            {
                SetFacing(Mathf.Sign(dx));
            }
        }

        SetHorizontalVelocity(0f);

        if (_prepareIndicatorRenderer != null)
        {
            _prepareIndicatorRenderer.enabled = showPrepareIndicator;
        }

        onPrepareStarted?.Invoke();
    }

    private void TickPrepare(float fixedDeltaTime)
    {
        SetHorizontalVelocity(0f);
        _prepareTimer -= fixedDeltaTime;
        prepareRemainingDebug = Mathf.Max(0f, _prepareTimer);

        if (_prepareTimer <= 0f)
        {
            EnterCharge();
        }
    }

    private void EnterCharge()
    {
        currentState = AIState.Charge;
        _chargeStartX = _rb.position.x;
        chargedDistanceDebug = 0f;
        prepareRemainingDebug = 0f;
        _hitPlayersThisCharge.Clear();

        if (_prepareIndicatorRenderer != null)
        {
            _prepareIndicatorRenderer.enabled = false;
        }

        onChargeStarted?.Invoke();
    }

    private void TickCharge()
    {
        CheckChargePlayerHits();
        SetHorizontalVelocity(_facingSign * chargeSpeed);

        chargedDistanceDebug = Mathf.Abs(_rb.position.x - _chargeStartX);
        bool exceededRange = chargedDistanceDebug >= maxChargeDistance;
        bool hitWall = CheckWallAhead(_facingSign);

        if (exceededRange || hitWall)
        {
            EnterReturnToPatrol();
        }
    }

    private void EnterReturnToPatrol()
    {
        currentState = AIState.ReturnToPatrol;
        SetHorizontalVelocity(0f);
    }

    private void TickReturnToPatrol()
    {
        float currentX = _rb.position.x;

        if (IsInPatrolArea(currentX))
        {
            currentState = AIState.Patrol;
            float distToA = Mathf.Abs(currentX - _patrolMinX);
            float distToB = Mathf.Abs(_patrolMaxX - currentX);
            _patrolTargetX = distToB >= distToA ? _patrolMaxX : _patrolMinX;
            return;
        }

        float returnDir = currentX < _patrolMinX ? 1f : -1f;
        SetFacing(returnDir);

        if (CheckWallAhead(returnDir))
        {
            // Zabezpieczenie przed zawieszeniem: jeśli wróg spadł na niższy poziom i ściana blokuje powrót,
            // nadal może wykrywać i atakować gracza w zasięgu.
            SetHorizontalVelocity(0f);
            PlayerController playerInRange = FindFirstPlayerInRange();
            if (playerInRange != null)
            {
                EnterPrepare(playerInRange);
            }
            return;
        }

        SetHorizontalVelocity(returnDir * returnSpeed);
    }

    // -------------------------------------------------------------------------
    // Obrażenia i Kierunkowa Tarcza (Przód = 0 dmg, Tył = -DMG)
    // -------------------------------------------------------------------------

    public HitResult TakeHit(float damage, Vector2 hitPoint, Vector2 attackDirection, GameObject attacker = null)
    {
        if (currentState == AIState.Dead || damage <= 0f)
        {
            return HitResult.Ignored;
        }

        bool bypassShield = false;
        if (armorPiercingBypassesShield && attacker != null)
        {
            ArrowProjectile arrow = attacker.GetComponent<ArrowProjectile>();
            if (arrow != null && arrow.Type == ArrowType.ArmorPiercing)
            {
                bypassShield = true;
            }
        }

        if (!bypassShield && IsAttackFromFront(hitPoint, attackDirection))
        {
            _shieldBlockFlashTimer = flashDuration;
            HitstopManager.Trigger(0.03f);
            GameParticlesUtility.SpawnDamageSparks(hitPoint, shieldBlockFlashColor, 9);
            AudioManager.Play(SfxType.ShieldBlock);
            onAttackBlocked?.Invoke();
            return HitResult.Blocked;
        }

        currentHealth = Mathf.Max(0f, currentHealth - damage);
        _damageFlashTimer = flashDuration;
        HitstopManager.TriggerEnemyHit();
        GameParticlesUtility.SpawnDamageSparks(hitPoint, damageFlashColor, 14);
        UpdateHealthBarVisual();
        onDamaged?.Invoke(currentHealth, maxHealth);

        if (currentHealth <= 0f)
        {
            AudioManager.Play(SfxType.EnemyDie);
            Die();
            return HitResult.Killed;
        }

        AudioManager.Play(SfxType.EnemyHit);
        return HitResult.Damaged;
    }

    public bool IsAttackFromFront(Vector2 hitPoint, Vector2 attackDirection)
    {
        // Jeśli wróg patrzy w prawo (+1), a pocisk leci w lewo (-1) -> iloczyn < 0 -> atak OD FRONTU (zablokowany).
        if (Mathf.Abs(attackDirection.x) > 0.05f)
        {
            return (attackDirection.x * _facingSign) < 0f;
        }

        float relativeX = hitPoint.x - transform.position.x;
        return (relativeX * _facingSign) >= 0f;
    }

    private void Die()
    {
        if (currentState == AIState.Dead)
        {
            return;
        }

        currentState = AIState.Dead;
        _deathTimer = 0f;

        if (_rb != null)
        {
            _rb.linearVelocity = Vector2.zero;
            _rb.angularVelocity = 0f;
            _rb.gravityScale = 0f;
            _rb.bodyType = RigidbodyType2D.Kinematic;
        }

        if (_collider != null) _collider.enabled = false;
        if (_prepareIndicatorRenderer != null) _prepareIndicatorRenderer.enabled = false;
        if (_healthBarRoot != null) _healthBarRoot.gameObject.SetActive(false);

        CoinPickup.SpawnDroppedCoins(transform.position + Vector3.up * 0.35f, 2);

        onDied?.Invoke();

        if (deathFadeDuration <= 0.001f)
        {
            FinishDeath();
        }
    }

    private void UpdateDeathVisuals(float deltaTime)
    {
        _deathTimer += deltaTime;
        float t = deathFadeDuration > 0f ? Mathf.Clamp01(_deathTimer / deathFadeDuration) : 1f;
        float alpha = 1f - t;

        if (_spriteRenderer != null)
        {
            Color c = Color.Lerp(damageFlashColor, Color.black, t * 0.5f);
            c.a = alpha;
            _spriteRenderer.color = c;
        }

        if (shieldRenderer != null)
        {
            Color sc = _baseShieldColor;
            sc.a = alpha;
            shieldRenderer.color = sc;
        }

        if (_deathTimer >= deathFadeDuration)
        {
            FinishDeath();
        }
    }

    private void FinishDeath()
    {
        if (disableOnDeath)
        {
            gameObject.SetActive(false);
        }
        else
        {
            Destroy(gameObject);
        }
    }

    // -------------------------------------------------------------------------
    // Detekcja graczy, kolizje i granice patrolu
    // -------------------------------------------------------------------------

    private PlayerController FindFirstPlayerInRange()
    {
        ContactFilter2D filter = new ContactFilter2D
        {
            useLayerMask = true,
            layerMask = playerLayers,
            useTriggers = false
        };

        int count = Physics2D.OverlapCircle(_rb.position, detectionRange, filter, _playerHits);
        PlayerController bestPlayer = null;
        float bestDistSq = float.MaxValue;

        for (int i = 0; i < count; i++)
        {
            Collider2D col = _playerHits[i];
            if (col == null || col == _collider || col.transform.IsChildOf(transform))
            {
                continue;
            }

            PlayerController player = col.GetComponentInParent<PlayerController>();
            if (player == null || !player.gameObject.activeInHierarchy)
            {
                continue;
            }

            Vector2 offset = (Vector2)player.transform.position - _rb.position;
            if (detectionVerticalTolerance > 0f && Mathf.Abs(offset.y) > detectionVerticalTolerance)
            {
                continue;
            }

            float distSq = offset.sqrMagnitude;
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                bestPlayer = player;
            }
        }

        return bestPlayer;
    }

    private void CheckChargePlayerHits()
    {
        if (_collider == null) return;

        Bounds b = _collider.bounds;
        Vector2 boxCenter = new Vector2(
            b.center.x + _facingSign * (chargeHitboxForwardPadding * 0.5f),
            b.center.y);
        Vector2 boxSize = new Vector2(
            b.size.x + chargeHitboxForwardPadding,
            b.size.y * 0.95f);

        ContactFilter2D filter = new ContactFilter2D
        {
            useLayerMask = true,
            layerMask = playerLayers,
            useTriggers = false
        };

        int count = Physics2D.OverlapBox(boxCenter, boxSize, 0f, filter, _chargeHits);
        for (int i = 0; i < count; i++)
        {
            TryHitPlayerDuringCharge(_chargeHits[i]);
        }
    }

    private void TryHitPlayerDuringCharge(Collider2D other)
    {
        if (other == null || other == _collider || other.transform.IsChildOf(transform))
        {
            return;
        }

        PlayerController player = other.GetComponentInParent<PlayerController>();
        if (player == null)
        {
            return;
        }

        int playerId = player.GetInstanceID();
        if (!_hitPlayersThisCharge.Add(playerId))
        {
            return;
        }

        PlayerVitals vitals = player.GetComponent<PlayerVitals>();
        if (vitals != null && chargeDamage > 0f)
        {
            vitals.TakeDamage(chargeDamage);
            // Jeśli trafienie zabiło gracza i zresetowało graczy na checkpoint, nie odrzucamy go już w górę!
            if (vitals.JustRespawnedThisFrame)
            {
                return;
            }
        }

        Rigidbody2D playerRb = player.GetComponent<Rigidbody2D>();
        if (playerRb != null && playerRb.bodyType == RigidbodyType2D.Dynamic)
        {
            if (player.IsGrappling)
            {
                player.StopGrapple();
            }

            Vector2 pushVel = playerRb.linearVelocity;
            pushVel.x = _facingSign * chargePushHorizontalForce;
            pushVel.y = chargePushUpForce;
            playerRb.linearVelocity = pushVel;
        }
    }

    private bool CheckWallAhead(float dirSign)
    {
        if (_collider == null || wallLayer.value == 0)
        {
            return false;
        }

        Bounds b = _collider.bounds;
        float frontEdgeX = dirSign >= 0f ? b.max.x : b.min.x;
        Vector2 origin = new Vector2(frontEdgeX + dirSign * (wallCheckDistance * 0.5f), b.center.y);
        Vector2 boxSize = new Vector2(wallCheckDistance, Mathf.Max(0.1f, b.size.y * 0.72f));

        ContactFilter2D filter = new ContactFilter2D
        {
            useLayerMask = true,
            layerMask = wallLayer,
            useTriggers = false
        };

        int count = Physics2D.OverlapBox(origin, boxSize, 0f, filter, _wallHits);
        for (int i = 0; i < count; i++)
        {
            Collider2D hit = _wallHits[i];
            if (hit != null && hit != _collider && !hit.transform.IsChildOf(transform) && !hit.usedByEffector)
            {
                return true;
            }
        }

        return false;
    }

    private bool IsInPatrolArea(float x)
    {
        return x >= _patrolMinX && x <= _patrolMaxX;
    }

    private void ComputePatrolRange(out float minX, out float maxX)
    {
        float ax = patrolPointA != null ? patrolPointA.position.x : transform.position.x + patrolPointAOffsetX;
        float bx = patrolPointB != null ? patrolPointB.position.x : transform.position.x + patrolPointBOffsetX;
        minX = Mathf.Min(ax, bx);
        maxX = Mathf.Max(ax, bx);
    }

    private void ResolvePatrolBounds()
    {
        ComputePatrolRange(out _patrolMinX, out _patrolMaxX);
    }

    private void AutoWireWallLayer()
    {
        if (wallLayer.value == 0)
        {
            int groundIndex = LayerMask.NameToLayer("Ground");
            if (groundIndex >= 0)
            {
                wallLayer = 1 << groundIndex;
            }
        }
    }

    private void SetHorizontalVelocity(float vx)
    {
        if (_rb != null)
        {
            _rb.linearVelocity = new Vector2(vx, _rb.linearVelocity.y);
        }
    }

    private void SetFacing(float dirSign)
    {
        float sign = dirSign >= 0f ? 1f : -1f;
        if (Mathf.Approximately(_facingSign, sign))
        {
            return;
        }

        _facingSign = sign;
        facingDirection = sign >= 0f ? 1 : -1;
        SyncFacingVisuals();
    }

    // -------------------------------------------------------------------------
    // Wizualizacje (Tarcza, Wykrzyknik Prepare, Pasek HP, Animacja)
    // -------------------------------------------------------------------------

    private void SetupShieldVisual()
    {
        if (!showShieldVisual) return;

        if (shieldRenderer == null)
        {
            Transform existing = transform.Find("ShieldVisual");
            if (existing != null) shieldRenderer = existing.GetComponent<SpriteRenderer>();
        }

        if (shieldRenderer == null)
        {
            GameObject shieldObj = new GameObject("ShieldVisual");
            shieldObj.transform.SetParent(transform, false);
            shieldRenderer = shieldObj.AddComponent<SpriteRenderer>();
            shieldRenderer.sprite = ProceduralSpriteUtility.GetShieldSprite();
            shieldRenderer.sortingOrder = _spriteRenderer != null ? _spriteRenderer.sortingOrder + 1 : 2;
            if (_spriteRenderer != null) shieldRenderer.sortingLayerID = _spriteRenderer.sortingLayerID;
        }
        else if (shieldRenderer.sprite == null)
        {
            shieldRenderer.sprite = ProceduralSpriteUtility.GetShieldSprite();
        }

        _baseShieldColor = shieldRenderer.color;
        ApplyShieldTransform();
    }

    private void SetupPrepareIndicator()
    {
        if (!showPrepareIndicator) return;

        Transform existing = transform.Find("PrepareIndicator");
        if (existing != null) _prepareIndicatorRenderer = existing.GetComponent<SpriteRenderer>();

        if (_prepareIndicatorRenderer == null)
        {
            GameObject obj = new GameObject("PrepareIndicator");
            obj.transform.SetParent(transform, false);
            _prepareIndicatorRenderer = obj.AddComponent<SpriteRenderer>();
            _prepareIndicatorRenderer.sprite = ProceduralSpriteUtility.GetWarningSprite();
            _prepareIndicatorRenderer.sortingOrder = _spriteRenderer != null ? _spriteRenderer.sortingOrder + 3 : 5;
            if (_spriteRenderer != null) _prepareIndicatorRenderer.sortingLayerID = _spriteRenderer.sortingLayerID;
        }

        Vector3 invScale = GetInverseAbsScale();
        _prepareIndicatorRenderer.transform.localPosition = new Vector3(0f, prepareIndicatorHeightOffset * invScale.y, 0f);
        _prepareIndicatorRenderer.transform.localScale = new Vector3(0.45f * invScale.x, 0.45f * invScale.y, 1f);
        _prepareIndicatorRenderer.enabled = false;
    }

    private void SetupHealthBar()
    {
        if (!showHealthBar) return;

        Transform existing = transform.Find("HealthBar");
        if (existing != null)
        {
            _healthBarRoot = existing;
            Transform fill = existing.Find("Fill");
            if (fill != null) _healthBarFillRenderer = fill.GetComponent<SpriteRenderer>();
            return;
        }

        GameObject root = new GameObject("HealthBar");
        root.transform.SetParent(transform, false);
        _healthBarRoot = root.transform;

        Vector3 invScale = GetInverseAbsScale();
        _healthBarRoot.localPosition = new Vector3(0f, healthBarHeightOffset * invScale.y, 0f);
        _healthBarRoot.localScale = invScale;

        Sprite square = ProceduralSpriteUtility.GetSquareSprite();
        int baseOrder = _spriteRenderer != null ? _spriteRenderer.sortingOrder + 2 : 4;
        int sortingLayerId = _spriteRenderer != null ? _spriteRenderer.sortingLayerID : 0;

        GameObject bg = new GameObject("Background");
        bg.transform.SetParent(_healthBarRoot, false);
        SpriteRenderer bgSr = bg.AddComponent<SpriteRenderer>();
        bgSr.sprite = square;
        bgSr.color = new Color(0.1f, 0.1f, 0.14f, 0.85f);
        bgSr.sortingOrder = baseOrder;
        bgSr.sortingLayerID = sortingLayerId;
        bg.transform.localScale = new Vector3(healthBarSize.x + 0.06f, healthBarSize.y + 0.05f, 1f);

        GameObject fillObj = new GameObject("Fill");
        fillObj.transform.SetParent(_healthBarRoot, false);
        _healthBarFillRenderer = fillObj.AddComponent<SpriteRenderer>();
        _healthBarFillRenderer.sprite = square;
        _healthBarFillRenderer.color = new Color(0.92f, 0.24f, 0.28f, 1f);
        _healthBarFillRenderer.sortingOrder = baseOrder + 1;
        _healthBarFillRenderer.sortingLayerID = sortingLayerId;
    }

    private void UpdateHealthBarVisual()
    {
        if (_healthBarRoot == null || _healthBarFillRenderer == null) return;

        float pct = maxHealth > 0f ? Mathf.Clamp01(currentHealth / maxHealth) : 0f;
        bool visible = showHealthBar && currentState != AIState.Dead && (!hideHealthBarWhenFull || pct < 0.999f);
        _healthBarRoot.gameObject.SetActive(visible);

        if (visible)
        {
            float fillWidth = healthBarSize.x * pct;
            _healthBarFillRenderer.transform.localScale = new Vector3(fillWidth, healthBarSize.y, 1f);
            _healthBarFillRenderer.transform.localPosition = new Vector3(-(healthBarSize.x - fillWidth) * 0.5f, 0f, 0f);
        }
    }

    private void SyncFacingVisuals()
    {
        if (_spriteRenderer != null)
        {
            bool facingRight = _facingSign >= 0f;
            _spriteRenderer.flipX = spriteFacesRight ? !facingRight : facingRight;
        }

        ApplyShieldTransform();
    }

    private void ApplyShieldTransform()
    {
        if (shieldRenderer == null) return;

        Vector3 invScale = GetInverseAbsScale();
        float recoilX = _shieldBlockFlashTimer > 0f ? -0.05f * _facingSign : 0f;
        float prepareThrust = currentState == AIState.Prepare ? 0.04f * _facingSign : 0f;
        float chargeThrust = currentState == AIState.Charge ? 0.08f * _facingSign : 0f;

        float worldX = (Mathf.Abs(shieldWorldOffset.x) * _facingSign) + recoilX + prepareThrust + chargeThrust;
        shieldRenderer.transform.localPosition = new Vector3(worldX * invScale.x, shieldWorldOffset.y * invScale.y, 0f);
        shieldRenderer.transform.localScale = new Vector3(shieldWorldScale.x * invScale.x, shieldWorldScale.y * invScale.y, 1f);
        shieldRenderer.flipX = _facingSign < 0f;
    }

    private void UpdateFeedbackVisuals(float deltaTime)
    {
        if (_damageFlashTimer > 0f) _damageFlashTimer = Mathf.Max(0f, _damageFlashTimer - deltaTime);
        if (_shieldBlockFlashTimer > 0f) _shieldBlockFlashTimer = Mathf.Max(0f, _shieldBlockFlashTimer - deltaTime);

        if (_spriteRenderer != null)
        {
            Color targetColor = _baseSpriteColor;
            if (currentState == AIState.Prepare)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 18f);
                targetColor = Color.Lerp(_baseSpriteColor, prepareTint, 0.45f + pulse * 0.45f);
            }
            else if (currentState == AIState.Charge)
            {
                targetColor = Color.Lerp(_baseSpriteColor, prepareTint, 0.35f);
            }

            if (_damageFlashTimer > 0f)
            {
                float t = flashDuration > 0f ? Mathf.Clamp01(_damageFlashTimer / flashDuration) : 0f;
                targetColor = Color.Lerp(targetColor, damageFlashColor, t);
            }

            _spriteRenderer.color = targetColor;
        }

        if (shieldRenderer != null)
        {
            Color shieldColor = _baseShieldColor;
            if (currentState == AIState.Prepare || currentState == AIState.Charge)
            {
                shieldColor = Color.Lerp(_baseShieldColor, prepareTint, 0.35f);
            }

            if (_shieldBlockFlashTimer > 0f)
            {
                float t = flashDuration > 0f ? Mathf.Clamp01(_shieldBlockFlashTimer / flashDuration) : 0f;
                shieldColor = Color.Lerp(shieldColor, shieldBlockFlashColor, t);
            }

            shieldRenderer.color = shieldColor;
            ApplyShieldTransform();
        }

        if (_prepareIndicatorRenderer != null && _prepareIndicatorRenderer.enabled)
        {
            Vector3 invScale = GetInverseAbsScale();
            float bob = Mathf.Sin(Time.time * 16f) * 0.06f;
            _prepareIndicatorRenderer.transform.localPosition = new Vector3(
                0f,
                (prepareIndicatorHeightOffset + bob) * invScale.y,
                0f);
        }
    }

    private void UpdateSpriteAnimation(float deltaTime)
    {
        if (_spriteRenderer == null) return;

        if (currentState == AIState.Charge && chargeFrames != null && chargeFrames.Length > 0)
        {
            _animTimer += deltaTime * chargeFrameRate;
            int idx = Mathf.FloorToInt(_animTimer) % chargeFrames.Length;
            if (chargeFrames[idx] != null) _spriteRenderer.sprite = chargeFrames[idx];
        }
        else if ((currentState == AIState.Patrol || currentState == AIState.ReturnToPatrol) && patrolFrames != null && patrolFrames.Length > 0)
        {
            _animTimer += deltaTime * patrolFrameRate;
            int idx = Mathf.FloorToInt(_animTimer) % patrolFrames.Length;
            if (patrolFrames[idx] != null) _spriteRenderer.sprite = patrolFrames[idx];
        }
        else if (currentState == AIState.Prepare && patrolFrames != null && patrolFrames.Length > 0 && patrolFrames[0] != null)
        {
            _spriteRenderer.sprite = patrolFrames[0];
        }
    }

    private Vector3 GetInverseAbsScale()
    {
        Vector3 s = transform.localScale;
        float ix = Mathf.Abs(s.x) > 0.0001f ? 1f / Mathf.Abs(s.x) : 1f;
        float iy = Mathf.Abs(s.y) > 0.0001f ? 1f / Mathf.Abs(s.y) : 1f;
        return new Vector3(ix, iy, 1f);
    }

    private void OnDrawGizmosSelected()
    {
        float minX;
        float maxX;

        if (Application.isPlaying)
        {
            minX = _patrolMinX;
            maxX = _patrolMaxX;
        }
        else
        {
            ComputePatrolRange(out minX, out maxX);
        }

        float y = transform.position.y;

        // Zielona linia patrolu A <-> B
        Gizmos.color = Color.green;
        Vector3 aPos = new Vector3(minX, y, 0f);
        Vector3 bPos = new Vector3(maxX, y, 0f);
        Gizmos.DrawLine(aPos, bPos);
        Gizmos.DrawWireSphere(aPos, 0.16f);
        Gizmos.DrawWireSphere(bPos, 0.16f);

        // Żółty okrąg wykrywania graczy
        Gizmos.color = new Color(1f, 0.85f, 0.15f, 0.7f);
        Gizmos.DrawWireSphere(transform.position, detectionRange);

        // Czerwona linia maksymalnego dystansu szarży 'n'
        float sign = Application.isPlaying ? _facingSign : 1f;
        Gizmos.color = new Color(1f, 0.3f, 0.2f, 0.85f);
        Gizmos.DrawLine(transform.position, transform.position + new Vector3(sign * maxChargeDistance, 0f, 0f));

        // Błękitna linia tarczy z przodu
        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(
            transform.position + new Vector3(sign * 0.35f, -0.3f, 0f),
            transform.position + new Vector3(sign * 0.35f, 0.3f, 0f));
    }
}
