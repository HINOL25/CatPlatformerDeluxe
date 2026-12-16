using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Latający przeciwnik z aktywnym AI bojowym (Flying Enemy z GDD 4.2):
/// obsługuje DWA tryby ataku wybieralne w Inspektorze ('Attack Mode'):
/// 1) DiveSwoop (domyślny): Patrol A <-> B -> Alert ('!') -> Ustawienie nad graczem -> Telegraf -> Szybki pikujący atak (Swoop) -> Powrót na wysokość!
/// 2) RangedProjectile: Patrol A <-> B -> Alert ('!') -> Utrzymywanie dystansu w powietrzu -> Telegraf -> Strzał świecącą kulą energii!
///
/// JAK DZIAŁA:
/// - W spoczynku patroluje w 2D między punktami A <-> B z lekkim falowaniem (hover bobbing), ignorując platformy.
/// - Gdy gracz wejdzie w zasięg 'detectionRange' (lub trafi wroga strzałą), wyświetla '!', podlatuje na pozycję ataku,
///   sygnalizuje atak telegrafem (zatrzymanie + pulsujący błysk przez 'telegraphDuration'), zapamiętuje ostatnią pozycję gracza
///   (uczciwe okno na unik!) i wykonuje pikowanie lub strzał pociskiem.
/// - Odradza się automatycznie w pozycji startowej przy resecie graczy na Checkpoincie (styl Hollow Knight).
///
/// JAK EDYTOWAĆ:
/// - Zmień 'Attack Mode' między 'DiveSwoop' (pikowanie) a 'RangedProjectile' (strzelanie z powietrza).
/// - Punkty patrolu A/B: przypisz 'Patrol Point A/B' LUB wpisz 'Point A/B Local Offset'.
/// - Parametry walki: 'Detection Range', 'Chase Speed', 'Telegraph Duration', 'Dive Speed', 'Orb Speed' i 'Attack Cooldown'.
/// </summary>
[RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
public class FlyingEnemy : MonoBehaviour, IDamageable
{
    public enum AttackMode
    {
        DiveSwoop,
        RangedProjectile
    }

    public enum AIState
    {
        Patrol,
        Alert,
        Reposition,
        Telegraph,
        DiveSwoop,
        Recover,
        ReturnToPatrol,
        Dead
    }

    [Header("Zdrowie")]
    [Min(1f)]
    [SerializeField] private float maxHealth = 40f;
    [SerializeField] private float currentHealth = 40f;
    [SerializeField] private bool disableOnDeath = true;
    [Tooltip("Styl Hollow Knight: jeśli true, zabity wróg odradza się po resecie graczy przy Checkpoincie.")]
    [SerializeField] private bool respawnOnCheckpoint = true;
    [Min(0f)]
    [SerializeField] private float deathFadeDuration = 0.28f;

    [Header("Trasa lotu (A <-> B w 2D, ignoruje platformy)")]
    [Tooltip("Opcjonalny Transform punktu A (jeśli pusty, używa 'Point A Local Offset').")]
    [SerializeField] private Transform patrolPointA;
    [Tooltip("Opcjonalny Transform punktu B (jeśli pusty, używa 'Point B Local Offset').")]
    [SerializeField] private Transform patrolPointB;
    [SerializeField] private Vector2 pointALocalOffset = new Vector2(-3.2f, 0f);
    [SerializeField] private Vector2 pointBLocalOffset = new Vector2(3.2f, 0.8f);
    [SerializeField] private bool detachChildPatrolPointsOnAwake = true;

    [Min(0.2f)]
    [SerializeField] private float moveSpeed = 3.2f;
    [Min(0f)]
    [SerializeField] private float waitAtEnds = 0.35f;

    [Header("Unoszenie (Hover Bobbing)")]
    [Min(0f)]
    [SerializeField] private float hoverAmplitude = 0.18f;
    [Min(0f)]
    [SerializeField] private float hoverSpeed = 3.5f;

    [Header("AI Bojowe: Wykrywanie i Tryb Ataku")]
    [Tooltip("DiveSwoop = pikujący atak w ostatnią pozycję gracza; RangedProjectile = strzał kulą energii z powietrza.")]
    [SerializeField] private AttackMode attackMode = AttackMode.DiveSwoop;

    [Min(1f)]
    [SerializeField] private float detectionRange = 9.0f;

    [Min(2f)]
    [SerializeField] private float loseAggroRange = 14.0f;

    [Min(0.5f)]
    [SerializeField] private float chaseSpeed = 4.8f;

    [Tooltip("Wysokość nad graczem, na jakiej wróg ustawia się przed atakiem.")]
    [Min(0.8f)]
    [SerializeField] private float attackHoverHeight = 2.8f;

    [Min(0.05f)]
    [SerializeField] private float alertDuration = 0.25f;

    [Tooltip("Czas ostrzeżenia przed pikowaniem lub strzałem (zatrzymanie + błysk + '!').")]
    [Min(0.15f)]
    [SerializeField] private float telegraphDuration = 0.45f;

    [Min(0.2f)]
    [SerializeField] private float recoverDuration = 0.55f;

    [Min(0.4f)]
    [SerializeField] private float attackCooldown = 1.6f;

    [Header("Tryb 1: Pikujący Atak (DiveSwoop)")]
    [Min(2f)]
    [SerializeField] private float diveSpeed = 11.5f;

    [Min(0f)]
    [SerializeField] private float diveOvershootDistance = 1.1f;

    [Min(0.15f)]
    [SerializeField] private float maxDiveDuration = 0.75f;

    [SerializeField] private LayerMask groundLayer;

    [Header("Tryb 2: Strzał z powietrza (RangedProjectile)")]
    [Min(2f)]
    [SerializeField] private float preferredShootDistance = 5.5f;

    [Min(1f)]
    [SerializeField] private float projectileSpeed = 6.8f;

    [Min(5f)]
    [SerializeField] private float projectileDamage = 18f;

    [SerializeField] private Color projectileColor = new Color(1.0f, 0.45f, 0.78f, 1f);

    [Header("Obrażenia kontaktowe")]
    [Min(0f)]
    [SerializeField] private float contactDamage = 20f;
    [Min(0f)]
    [SerializeField] private float diveContactDamage = 25f;
    [Min(0f)]
    [SerializeField] private float contactKnockback = 7.5f;
    [Min(0.1f)]
    [SerializeField] private float contactDamageCooldown = 0.55f;

    [Header("Wygląd i Pasek HP")]
    [SerializeField] private bool spriteFacesRight = true;
    [SerializeField] private Color damageFlashColor = new Color(1f, 0.32f, 0.32f, 1f);
    [SerializeField] private Color telegraphColor = new Color(1f, 0.78f, 0.22f, 1f);
    [Min(0.02f)]
    [SerializeField] private float flashDuration = 0.14f;
    [SerializeField] private bool showHealthBar = true;
    [SerializeField] private bool hideHealthBarWhenFull = true;
    [SerializeField] private float healthBarHeightOffset = 0.58f;
    [SerializeField] private Vector2 healthBarSize = new Vector2(0.8f, 0.1f);

    [Header("Stan AI (tylko do odczytu)")]
    [SerializeField] private AIState currentState = AIState.Patrol;

    [Header("Zdarzenia (Events)")]
    public UnityEvent<float, float> onDamaged;
    public UnityEvent onDied;

    private Rigidbody2D _rb;
    private Collider2D _collider;
    private SpriteRenderer _spriteRenderer;

    private Vector2 _pointA;
    private Vector2 _pointB;
    private Vector3 _spawnPosition;
    private Vector2 _logicalPosition;
    private bool _headingToB = true;
    private float _waitTimer;
    private float _facingSign = 1f;

    private PlayerController _targetPlayer;
    private float _stateTimer;
    private float _repositionTimer;
    private float _attackCooldownTimer;
    private Vector2 _lockedAttackTarget;
    private Vector2 _diveEndpoint;
    private Vector2 _recoverTarget;

    private bool _isDead;
    private float _deathTimer;
    private float _damageFlashTimer;
    private float _lastContactTime = -99f;
    private Color _baseColor = Color.white;

    private Transform _detachedA;
    private Transform _detachedB;
    private Transform _healthBarRoot;
    private SpriteRenderer _healthBarFill;
    private GameObject _alertIconObj;
    private LineRenderer _telegraphLine;

    public bool IsDead => _isDead;
    public float CurrentHealth => currentHealth;
    public float MaxHealth => maxHealth;
    public AttackMode Mode => attackMode;
    public AIState CurrentState => currentState;

    private void Reset()
    {
        Collider2D col = GetComponent<Collider2D>();
        if (col != null) col.isTrigger = true;
        AutoWireLayers();
    }

    private void Awake()
    {
        _rb = GetComponent<Rigidbody2D>();
        _collider = GetComponent<Collider2D>();
        _spriteRenderer = GetComponent<SpriteRenderer>();

        AutoWireLayers();

        _rb.bodyType = RigidbodyType2D.Kinematic;
        _rb.gravityScale = 0f;
        _rb.freezeRotation = true;
        _rb.interpolation = RigidbodyInterpolation2D.Interpolate;

        if (_collider != null) _collider.isTrigger = true;
        if (_spriteRenderer != null) _baseColor = _spriteRenderer.color;

        currentHealth = maxHealth;
        _spawnPosition = transform.position;
        if (respawnOnCheckpoint) disableOnDeath = true;
        Checkpoint.OnAllPlayersRespawnedAtCheckpoint += HandleCheckpointRespawn;

        if (detachChildPatrolPointsOnAwake)
        {
            if (patrolPointA != null && patrolPointA.IsChildOf(transform))
            {
                patrolPointA.SetParent(transform.parent, true);
                _detachedA = patrolPointA;
            }
            if (patrolPointB != null && patrolPointB.IsChildOf(transform))
            {
                patrolPointB.SetParent(transform.parent, true);
                _detachedB = patrolPointB;
            }
        }

        ComputePatrolPoints(out _pointA, out _pointB);
        _logicalPosition = _rb.position;

        SetupHealthBar();
        SetupAlertIndicator();
        SetupTelegraphLine();
        UpdateHealthBar();
    }

    private void OnDestroy()
    {
        Checkpoint.OnAllPlayersRespawnedAtCheckpoint -= HandleCheckpointRespawn;
        if (_detachedA != null) Destroy(_detachedA.gameObject);
        if (_detachedB != null) Destroy(_detachedB.gameObject);
    }

    private void HandleCheckpointRespawn()
    {
        if (respawnOnCheckpoint) ResetEnemy();
    }

    /// <summary>
    /// Odradza latającego przeciwnika w pozycji startowej z pełnym HP i czystym stanem Patrol (styl Hollow Knight).
    /// </summary>
    public void ResetEnemy()
    {
        _isDead = false;
        _deathTimer = 0f;
        _damageFlashTimer = 0f;
        _waitTimer = 0f;
        _stateTimer = 0f;
        _repositionTimer = 0f;
        _attackCooldownTimer = 0f;
        _targetPlayer = null;
        _headingToB = true;
        currentState = AIState.Patrol;
        currentHealth = maxHealth;

        gameObject.SetActive(true);
        transform.position = _spawnPosition;
        _logicalPosition = _spawnPosition;
        if (_rb != null) _rb.position = _spawnPosition;
        if (_collider != null) _collider.enabled = true;
        if (_spriteRenderer != null) _spriteRenderer.color = _baseColor;
        SetAlertIconVisible(false);
        SetTelegraphLineVisible(false);
        UpdateHealthBar();
    }

    private void Update()
    {
        if (Time.timeScale <= 0f) return;

        if (_isDead)
        {
            _deathTimer += Time.deltaTime;
            float t = deathFadeDuration > 0f ? Mathf.Clamp01(_deathTimer / deathFadeDuration) : 1f;
            if (_spriteRenderer != null)
            {
                Color c = Color.Lerp(damageFlashColor, Color.black, t * 0.5f);
                c.a = 1f - t;
                _spriteRenderer.color = c;
            }
            if (_deathTimer >= deathFadeDuration) FinishDeath();
            return;
        }

        if (_attackCooldownTimer > 0f)
        {
            _attackCooldownTimer = Mathf.Max(0f, _attackCooldownTimer - Time.deltaTime);
        }

        if (_damageFlashTimer > 0f)
        {
            _damageFlashTimer = Mathf.Max(0f, _damageFlashTimer - Time.deltaTime);
            if (_spriteRenderer != null)
            {
                float t = flashDuration > 0f ? Mathf.Clamp01(_damageFlashTimer / flashDuration) : 0f;
                _spriteRenderer.color = Color.Lerp(_baseColor, damageFlashColor, t);
            }
        }
        else if (currentState == AIState.Telegraph && _spriteRenderer != null)
        {
            float pulse = 0.55f + 0.45f * Mathf.Sin(Time.time * 34f);
            _spriteRenderer.color = Color.Lerp(_baseColor, telegraphColor, pulse);
        }
        else if (_spriteRenderer != null)
        {
            _spriteRenderer.color = _baseColor;
        }
    }

    private void FixedUpdate()
    {
        if (_isDead) return;

        float dt = Time.fixedDeltaTime;
        bool applyHover = true;

        switch (currentState)
        {
            case AIState.Patrol:
                UpdatePatrol(dt);
                TryDetectPlayer();
                break;

            case AIState.Alert:
                FaceTarget();
                _stateTimer -= dt;
                if (_stateTimer <= 0f) EnterState(AIState.Reposition);
                break;

            case AIState.Reposition:
                UpdateReposition(dt);
                break;

            case AIState.Telegraph:
                applyHover = false;
                // Drobne drganie przed pikowaniem / strzałem + jasna linia telegrafu widoczna w ciemności!
                Vector2 jitter = Random.insideUnitCircle * 0.05f;
                _rb.MovePosition(_logicalPosition + jitter);
                UpdateTelegraphLinePositions();
                _stateTimer -= dt;
                if (_stateTimer <= 0f)
                {
                    ExecuteAttack();
                }
                return;

            case AIState.DiveSwoop:
                applyHover = false;
                UpdateDiveSwoop(dt);
                break;

            case AIState.Recover:
                UpdateRecover(dt);
                break;

            case AIState.ReturnToPatrol:
                UpdateReturnToPatrol(dt);
                TryDetectPlayer();
                break;
        }

        float hoverY = (applyHover && hoverAmplitude > 0f) ? Mathf.Sin(Time.time * hoverSpeed) * hoverAmplitude : 0f;
        _rb.MovePosition(_logicalPosition + new Vector2(0f, hoverY));
    }

    private void EnterState(AIState next)
    {
        currentState = next;
        switch (next)
        {
            case AIState.Patrol:
                _targetPlayer = null;
                SetAlertIconVisible(false);
                break;

            case AIState.Alert:
                _stateTimer = alertDuration;
                FaceTarget();
                SetAlertIconVisible(true);
                AudioManager.Play(SfxType.TriggerActivate);
                break;

            case AIState.Reposition:
                _repositionTimer = 0f;
                SetAlertIconVisible(false);
                break;

            case AIState.Telegraph:
                _stateTimer = telegraphDuration;
                _lockedAttackTarget = _targetPlayer != null ? (Vector2)_targetPlayer.transform.position : _logicalPosition + Vector2.down * 3f;
                FacePoint(_lockedAttackTarget);
                SetAlertIconVisible(true);
                SetTelegraphLineVisible(true);
                UpdateTelegraphLinePositions();
                break;

            case AIState.DiveSwoop:
                SetTelegraphLineVisible(false);
                _stateTimer = maxDiveDuration;
                Vector2 toLocked = _lockedAttackTarget - _logicalPosition;
                Vector2 dir = toLocked.sqrMagnitude > 0.01f ? toLocked.normalized : Vector2.down;
                _diveEndpoint = _lockedAttackTarget + dir * diveOvershootDistance;
                FacePoint(_diveEndpoint);
                SetAlertIconVisible(false);
                GameParticlesUtility.SpawnJumpBurst(_logicalPosition, telegraphColor, 7);
                AudioManager.Play(SfxType.Dash);
                break;

            case AIState.Recover:
                SetTelegraphLineVisible(false);
                _stateTimer = recoverDuration;
                _attackCooldownTimer = attackCooldown;
                _recoverTarget = _logicalPosition + new Vector2(-_facingSign * 1.2f, 2.2f);
                SetAlertIconVisible(false);
                break;

            case AIState.ReturnToPatrol:
                _targetPlayer = null;
                SetAlertIconVisible(false);
                break;
        }
    }

    private void UpdatePatrol(float dt)
    {
        if (_waitTimer > 0f)
        {
            _waitTimer -= dt;
            return;
        }

        Vector2 target = _headingToB ? _pointB : _pointA;
        Vector2 delta = target - _logicalPosition;
        float dist = delta.magnitude;

        if (dist <= 0.08f)
        {
            _logicalPosition = target;
            _headingToB = !_headingToB;
            _waitTimer = waitAtEnds;
        }
        else
        {
            _logicalPosition = Vector2.MoveTowards(_logicalPosition, target, moveSpeed * dt);
            FacePoint(target);
        }
    }

    private void UpdateReposition(float dt)
    {
        if (!IsTargetValidAndClose(loseAggroRange))
        {
            EnterState(AIState.ReturnToPatrol);
            return;
        }

        _repositionTimer += dt;
        Vector2 pPos = _targetPlayer.transform.position;
        float sideSign = _logicalPosition.x >= pPos.x ? 1f : -1f;

        Vector2 desiredPos;
        float triggerDist;
        if (attackMode == AttackMode.DiveSwoop)
        {
            desiredPos = pPos + new Vector2(sideSign * 2.2f, attackHoverHeight);
            triggerDist = 6.8f;
        }
        else
        {
            desiredPos = pPos + new Vector2(sideSign * preferredShootDistance, attackHoverHeight * 0.85f);
            triggerDist = preferredShootDistance + 2.5f;
        }

        _logicalPosition = Vector2.MoveTowards(_logicalPosition, desiredPos, chaseSpeed * dt);
        FacePoint(pPos);

        float distToPerch = Vector2.Distance(_logicalPosition, desiredPos);
        float distToPlayer = Vector2.Distance(_logicalPosition, pPos);

        if (_attackCooldownTimer <= 0f && distToPlayer <= triggerDist && (distToPerch <= 1.25f || _repositionTimer >= 0.85f))
        {
            EnterState(AIState.Telegraph);
        }
    }

    private void ExecuteAttack()
    {
        if (attackMode == AttackMode.DiveSwoop)
        {
            EnterState(AIState.DiveSwoop);
        }
        else
        {
            Vector2 dir = _lockedAttackTarget - _logicalPosition;
            if (dir.sqrMagnitude < 0.01f) dir = new Vector2(_facingSign, -0.35f);
            BossProjectile.Spawn(_logicalPosition, dir.normalized, projectileSpeed, projectileDamage, projectileColor, 0.36f);
            GameParticlesUtility.SpawnDamageSparks(_logicalPosition, projectileColor, 8);
            AudioManager.Play(SfxType.BowRelease);
            EnterState(AIState.Recover);
        }
    }

    private void UpdateDiveSwoop(float dt)
    {
        _stateTimer -= dt;
        Vector2 nextPos = Vector2.MoveTowards(_logicalPosition, _diveEndpoint, diveSpeed * dt);

        // Zatrzymujemy pikowanie, jeśli dotkniemy solidnego podłoża (żeby nie wbijał się głęboko w podłogę).
        if (groundLayer.value != 0)
        {
            Vector2 step = nextPos - _logicalPosition;
            if (step.sqrMagnitude > 0.0001f)
            {
                RaycastHit2D hit = Physics2D.CircleCast(_logicalPosition, 0.25f, step.normalized, step.magnitude, groundLayer);
                if (hit.collider != null && !hit.collider.usedByEffector)
                {
                    _logicalPosition = hit.centroid;
                    GameParticlesUtility.SpawnLandingDust(_logicalPosition, 0.7f);
                    EnterState(AIState.Recover);
                    return;
                }
            }
        }

        _logicalPosition = nextPos;
        if (_stateTimer <= 0f || Vector2.Distance(_logicalPosition, _diveEndpoint) <= 0.15f)
        {
            EnterState(AIState.Recover);
        }
    }

    private void UpdateRecover(float dt)
    {
        _stateTimer -= dt;
        _logicalPosition = Vector2.MoveTowards(_logicalPosition, _recoverTarget, chaseSpeed * 0.85f * dt);
        if (_targetPlayer != null) FaceTarget();

        if (_stateTimer <= 0f)
        {
            if (IsTargetValidAndClose(loseAggroRange))
                EnterState(AIState.Reposition);
            else
                EnterState(AIState.ReturnToPatrol);
        }
    }

    private void UpdateReturnToPatrol(float dt)
    {
        Vector2 home = Vector2.Distance(_logicalPosition, _pointA) <= Vector2.Distance(_logicalPosition, _pointB) ? _pointA : _pointB;
        _logicalPosition = Vector2.MoveTowards(_logicalPosition, home, moveSpeed * 1.1f * dt);
        FacePoint(home);

        if (Vector2.Distance(_logicalPosition, home) <= 0.15f)
        {
            _headingToB = (home == _pointA);
            EnterState(AIState.Patrol);
        }
    }

    private void TryDetectPlayer()
    {
        PlayerController found = FindClosestVisiblePlayer(detectionRange);
        if (found != null)
        {
            _targetPlayer = found;
            EnterState(AIState.Alert);
        }
    }

    private PlayerController FindClosestVisiblePlayer(float range)
    {
        PlayerController[] players = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        PlayerController best = null;
        float bestDistSq = range * range;

        for (int i = 0; i < players.Length; i++)
        {
            PlayerController p = players[i];
            if (p == null || !p.gameObject.activeInHierarchy || p.IsDowned) continue;

            Vector2 pPos = p.transform.position;
            float dSq = (pPos - _logicalPosition).sqrMagnitude;
            if (dSq > bestDistSq) continue;

            // Sprawdzamy, czy wróg nie wykrywa gracza przez grubą ścianę z innego pokoju.
            if (groundLayer.value != 0)
            {
                RaycastHit2D wallHit = Physics2D.Linecast(_logicalPosition, pPos, groundLayer);
                if (wallHit.collider != null && !wallHit.collider.usedByEffector) continue;
            }

            bestDistSq = dSq;
            best = p;
        }

        return best;
    }

    private bool IsTargetValidAndClose(float maxRange)
    {
        if (_targetPlayer == null || !_targetPlayer.gameObject.activeInHierarchy || _targetPlayer.IsDowned) return false;
        return ((Vector2)_targetPlayer.transform.position - _logicalPosition).sqrMagnitude <= maxRange * maxRange;
    }

    private void FaceTarget()
    {
        if (_targetPlayer != null) FacePoint(_targetPlayer.transform.position);
    }

    private void FacePoint(Vector2 pt)
    {
        float dx = pt.x - _logicalPosition.x;
        if (Mathf.Abs(dx) > 0.05f)
        {
            _facingSign = Mathf.Sign(dx);
            SyncFacing();
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        TryDamagePlayer(other);
    }

    private void OnTriggerStay2D(Collider2D other)
    {
        TryDamagePlayer(other);
    }

    public HitResult TakeHit(float damage, Vector2 hitPoint, Vector2 attackDirection, GameObject attacker = null)
    {
        if (_isDead || damage <= 0f) return HitResult.Ignored;

        currentHealth = Mathf.Max(0f, currentHealth - damage);
        _damageFlashTimer = flashDuration;
        HitstopManager.TriggerEnemyHit();
        GameParticlesUtility.SpawnDamageSparks(hitPoint, damageFlashColor, 12);
        UpdateHealthBar();
        onDamaged?.Invoke(currentHealth, maxHealth);

        if (currentHealth <= 0f)
        {
            AudioManager.Play(SfxType.EnemyDie);
            Die();
            return HitResult.Killed;
        }

        // Trafienie strzałą prowokuje latającego wroga do ataku na strzelca!
        if (currentState == AIState.Patrol || currentState == AIState.ReturnToPatrol)
        {
            ArrowProjectile arrow = attacker != null ? attacker.GetComponent<ArrowProjectile>() : null;
            if (arrow != null && arrow.OwnerPlayer != null && !arrow.OwnerPlayer.IsDowned)
            {
                _targetPlayer = arrow.OwnerPlayer;
                EnterState(AIState.Alert);
            }
        }

        AudioManager.Play(SfxType.EnemyHit);
        return HitResult.Damaged;
    }

    private void Die()
    {
        _isDead = true;
        currentState = AIState.Dead;
        _deathTimer = 0f;
        if (_collider != null) _collider.enabled = false;
        if (_healthBarRoot != null) _healthBarRoot.gameObject.SetActive(false);
        SetAlertIconVisible(false);
        SetTelegraphLineVisible(false);

        CoinPickup.SpawnDroppedCoins(transform.position, 1);

        onDied?.Invoke();
        if (deathFadeDuration <= 0.001f) FinishDeath();
    }

    private void FinishDeath()
    {
        if (disableOnDeath) gameObject.SetActive(false);
        else Destroy(gameObject);
    }

    private void TryDamagePlayer(Collider2D other)
    {
        if (_isDead || other == null) return;
        float dmg = currentState == AIState.DiveSwoop ? diveContactDamage : contactDamage;
        if (dmg <= 0f) return;
        if (Time.time - _lastContactTime < contactDamageCooldown) return;

        PlayerVitals vitals = other.GetComponentInParent<PlayerVitals>();
        if (vitals == null || vitals.IsDowned) return;

        _lastContactTime = Time.time;
        vitals.TakeDamage(dmg);

        if (vitals.JustRespawnedThisFrame || vitals.IsDowned) return;

        if (contactKnockback > 0f)
        {
            Rigidbody2D pRb = vitals.GetComponent<Rigidbody2D>();
            if (pRb != null)
            {
                Vector2 dir = ((Vector2)vitals.transform.position - (Vector2)transform.position).normalized;
                if (dir.sqrMagnitude < 0.01f) dir = Vector2.up;
                dir.y = Mathf.Max(dir.y, 0.35f);
                pRb.linearVelocity = Vector2.zero;
                pRb.AddForce(dir.normalized * contactKnockback, ForceMode2D.Impulse);
            }
        }
    }

    private void AutoWireLayers()
    {
        if (groundLayer.value == 0)
        {
            int groundIndex = LayerMask.NameToLayer("Ground");
            if (groundIndex >= 0) groundLayer = 1 << groundIndex;
        }
    }

    private void ComputePatrolPoints(out Vector2 a, out Vector2 b)
    {
        Vector2 origin = transform.position;
        a = patrolPointA != null ? (Vector2)patrolPointA.position : origin + pointALocalOffset;
        b = patrolPointB != null ? (Vector2)patrolPointB.position : origin + pointBLocalOffset;
    }

    private void SyncFacing()
    {
        if (_spriteRenderer != null)
        {
            bool right = _facingSign >= 0f;
            _spriteRenderer.flipX = spriteFacesRight ? !right : right;
        }
    }

    private void SetupAlertIndicator()
    {
        _alertIconObj = new GameObject("AlertIndicator");
        _alertIconObj.transform.SetParent(transform, false);
        Vector3 s = transform.localScale;
        Vector3 inv = new Vector3(Mathf.Abs(s.x) > 0.001f ? 1f / Mathf.Abs(s.x) : 1f, Mathf.Abs(s.y) > 0.001f ? 1f / Mathf.Abs(s.y) : 1f, 1f);
        _alertIconObj.transform.localPosition = new Vector3(0f, (healthBarHeightOffset + 0.35f) * inv.y, 0f);
        _alertIconObj.transform.localScale = inv;

        TextMesh tm = _alertIconObj.AddComponent<TextMesh>();
        tm.text = "!";
        tm.fontSize = 64;
        tm.characterSize = 0.07f;
        tm.anchor = TextAnchor.MiddleCenter;
        tm.alignment = TextAlignment.Center;
        tm.color = new Color(1f, 0.85f, 0.2f, 1f);
        MeshRenderer mr = _alertIconObj.GetComponent<MeshRenderer>();
        if (mr != null) mr.sortingOrder = 20;
        GameFontUtility.ApplyToTextMesh(tm, useBold: true);

        _alertIconObj.SetActive(false);
    }

    private void SetAlertIconVisible(bool visible)
    {
        if (_alertIconObj != null) _alertIconObj.SetActive(visible);
    }

    private void SetupTelegraphLine()
    {
        GameObject lineGo = new GameObject("TelegraphLine");
        lineGo.transform.SetParent(transform, false);
        _telegraphLine = lineGo.AddComponent<LineRenderer>();
        _telegraphLine.positionCount = 2;
        _telegraphLine.startWidth = 0.09f;
        _telegraphLine.endWidth = 0.03f;
        _telegraphLine.useWorldSpace = true;
        _telegraphLine.sortingOrder = 40;
        _telegraphLine.sharedMaterial = GameParticlesUtility.GetSharedParticleMaterial();
        Color hdrCol = telegraphColor * 1.6f;
        hdrCol.a = 0.78f;
        _telegraphLine.startColor = hdrCol;
        _telegraphLine.endColor = new Color(hdrCol.r, hdrCol.g, hdrCol.b, 0.15f);
        _telegraphLine.enabled = false;
    }

    private void SetTelegraphLineVisible(bool visible)
    {
        if (_telegraphLine != null) _telegraphLine.enabled = visible;
    }

    private void UpdateTelegraphLinePositions()
    {
        if (_telegraphLine == null || !_telegraphLine.enabled) return;
        _telegraphLine.SetPosition(0, new Vector3(_logicalPosition.x, _logicalPosition.y, 0f));
        _telegraphLine.SetPosition(1, new Vector3(_lockedAttackTarget.x, _lockedAttackTarget.y, 0f));
    }

    private void SetupHealthBar()
    {
        if (!showHealthBar) return;

        GameObject root = new GameObject("HealthBar");
        root.transform.SetParent(transform, false);
        _healthBarRoot = root.transform;

        Vector3 s = transform.localScale;
        Vector3 inv = new Vector3(Mathf.Abs(s.x) > 0.001f ? 1f / Mathf.Abs(s.x) : 1f, Mathf.Abs(s.y) > 0.001f ? 1f / Mathf.Abs(s.y) : 1f, 1f);
        _healthBarRoot.localPosition = new Vector3(0f, healthBarHeightOffset * inv.y, 0f);
        _healthBarRoot.localScale = inv;

        Sprite sq = ProceduralSpriteUtility.GetSquareSprite();
        int order = _spriteRenderer != null ? _spriteRenderer.sortingOrder + 2 : 5;

        GameObject bg = new GameObject("BG");
        bg.transform.SetParent(_healthBarRoot, false);
        SpriteRenderer bgSr = bg.AddComponent<SpriteRenderer>();
        bgSr.sprite = sq;
        bgSr.color = new Color(0.1f, 0.1f, 0.14f, 0.85f);
        bgSr.sortingOrder = order;
        bg.transform.localScale = new Vector3(healthBarSize.x + 0.06f, healthBarSize.y + 0.05f, 1f);

        GameObject fill = new GameObject("Fill");
        fill.transform.SetParent(_healthBarRoot, false);
        _healthBarFill = fill.AddComponent<SpriteRenderer>();
        _healthBarFill.sprite = sq;
        _healthBarFill.color = new Color(0.95f, 0.28f, 0.30f, 1f);
        _healthBarFill.sortingOrder = order + 1;
    }

    private void UpdateHealthBar()
    {
        if (_healthBarRoot == null || _healthBarFill == null) return;
        float pct = maxHealth > 0f ? Mathf.Clamp01(currentHealth / maxHealth) : 0f;
        bool visible = showHealthBar && !_isDead && (!hideHealthBarWhenFull || pct < 0.999f);
        _healthBarRoot.gameObject.SetActive(visible);

        if (visible)
        {
            float w = healthBarSize.x * pct;
            _healthBarFill.transform.localScale = new Vector3(w, healthBarSize.y, 1f);
            _healthBarFill.transform.localPosition = new Vector3(-(healthBarSize.x - w) * 0.5f, 0f, 0f);
        }
    }

    private void OnDrawGizmosSelected()
    {
        Vector2 a, b;
        if (Application.isPlaying) { a = _pointA; b = _pointB; }
        else ComputePatrolPoints(out a, out b);

        Gizmos.color = new Color(0.35f, 0.85f, 1f, 0.9f);
        Gizmos.DrawLine(a, b);
        Gizmos.DrawWireSphere(a, 0.16f);
        Gizmos.DrawWireSphere(b, 0.16f);

        Gizmos.color = new Color(1f, 0.78f, 0.2f, 0.45f);
        Gizmos.DrawWireSphere(transform.position, detectionRange);
    }
}
