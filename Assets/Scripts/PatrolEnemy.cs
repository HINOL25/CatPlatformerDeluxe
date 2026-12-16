using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Przeciwnik naziemny z aktywnym AI bojowym (Standard Patrolling Enemy z GDD 4.2):
/// Patrol (A <-> B) -> Alert ('!') -> Chase (pościg z blokadą spadania w przepaść)
/// -> Windup (telegraf ataku) -> Lunge (szybki doskok) -> Recover -> ReturnToPatrol.
///
/// JAK DZIAŁA:
/// - W stanie Patrol chodzi po ziemi między _patrolMinX a _patrolMaxX, zawracając przy ścianach i krawędziach.
/// - Gdy gracz wejdzie w zasięg wzroku 'detectionRange' (lub trafi wroga strzałą!), wróg wyświetla '!',
///   przechodzi w pościg ('chaseSpeed') i po zbliżeniu na 'lungeRange' wykonuje telegrafowany doskok ('lungeSpeed').
/// - Zawsze pilnuje krawędzi platformy ('stopAtLedges'), aby podczas pościgu lub doskoku nie spaść w przepaść.
/// - Implementuje IDamageable oraz odradza się w stylu Hollow Knight przy resecie graczy na Checkpoincie.
///
/// JAK EDYTOWAĆ:
/// - Punkty patrolu A/B: przypisz Transformy 'Patrol Point A/B' ALBO ustaw 'Patrol Point A/B Offset X'.
/// - Agresja i atak: dopasuj 'Detection Range', 'Lose Aggro Range', 'Chase Speed', 'Lunge Range', 'Windup Duration' i 'Lunge Speed'.
/// - Kolor telegrafu i wysokość wykrzyknika '!' edytujesz w sekcji 'Wygląd i Pasek HP'.
/// </summary>
[RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
public class PatrolEnemy : MonoBehaviour, IDamageable
{
    public enum AIState
    {
        Patrol,
        Alert,
        Chase,
        Windup,
        Lunge,
        Recover,
        ReturnToPatrol,
        Dead
    }

    private static PhysicsMaterial2D _sharedZeroFrictionMaterial;

    [Header("Zdrowie")]
    [Min(1f)]
    [SerializeField] private float maxHealth = 50f;
    [SerializeField] private float currentHealth = 50f;
    [SerializeField] private bool disableOnDeath = true;
    [Tooltip("Styl Hollow Knight: jeśli true, zabity wróg odradza się po resecie graczy przy Checkpoincie.")]
    [SerializeField] private bool respawnOnCheckpoint = true;
    [Min(0f)]
    [SerializeField] private float deathFadeDuration = 0.28f;

    [Header("Patrol (A <-> B po osi X)")]
    [Tooltip("Opcjonalny obiekt Transform punktu A (ma pierwszeństwo przed offsetem).")]
    [SerializeField] private Transform patrolPointA;
    [Tooltip("Opcjonalny obiekt Transform punktu B (ma pierwszeństwo przed offsetem).")]
    [SerializeField] private Transform patrolPointB;
    [SerializeField] private float patrolPointAOffsetX = -3f;
    [SerializeField] private float patrolPointBOffsetX = 3f;
    [SerializeField] private bool detachChildPatrolPointsOnAwake = true;

    [Min(0.1f)]
    [SerializeField] private float patrolSpeed = 2.6f;

    [Tooltip("Jeśli true, przeciwnik zawraca przed krawędzią platformy, aby nie spaść w przepaść.")]
    [SerializeField] private bool stopAtLedges = true;

    [SerializeField] private LayerMask groundAndWallLayer;

    [Header("AI Bojowe: Wykrywanie, Pościg i Doskok (Lunge)")]
    [Tooltip("Zasięg wykrywania gracza w linii wzroku.")]
    [Min(1f)]
    [SerializeField] private float detectionRange = 7.5f;

    [Tooltip("Tolerancja różnicy wysokości Y przy wykrywaniu gracza.")]
    [Min(0.5f)]
    [SerializeField] private float verticalDetectionTolerance = 2.8f;

    [Tooltip("Dystans, powyżej którego wróg porzuca pościg i wraca na trasę patrolu.")]
    [Min(2f)]
    [SerializeField] private float loseAggroRange = 11.5f;

    [Min(0.5f)]
    [SerializeField] private float chaseSpeed = 4.6f;

    [Tooltip("Odległość od gracza uruchamiająca telegrafowany doskok (Lunge).")]
    [Min(0.8f)]
    [SerializeField] private float lungeRange = 3.2f;

    [Min(0.05f)]
    [SerializeField] private float alertDuration = 0.22f;

    [Tooltip("Czas telegrafu (zatrzymanie + błysk + '!') przed szybkim doskokiem.")]
    [Min(0.1f)]
    [SerializeField] private float windupDuration = 0.38f;

    [Min(0.1f)]
    [SerializeField] private float lungeDuration = 0.30f;

    [Min(2f)]
    [SerializeField] private float lungeSpeed = 10.5f;

    [Min(0f)]
    [SerializeField] private float lungeHopSpeed = 3.2f;

    [Min(0.1f)]
    [SerializeField] private float recoverDuration = 0.45f;

    [Min(0.2f)]
    [SerializeField] private float attackCooldown = 1.25f;

    [Header("Obrażenia kontaktowe")]
    [Min(0f)]
    [SerializeField] private float contactDamage = 20f;
    [Min(0f)]
    [SerializeField] private float lungeDamage = 25f;
    [Min(0f)]
    [SerializeField] private float contactKnockback = 8f;
    [Min(0.1f)]
    [SerializeField] private float contactDamageCooldown = 0.5f;

    [Header("Wygląd i Pasek HP")]
    [SerializeField] private bool spriteFacesRight = true;
    [SerializeField] private Color damageFlashColor = new Color(1f, 0.3f, 0.3f, 1f);
    [SerializeField] private Color windupTelegraphColor = new Color(1f, 0.72f, 0.22f, 1f);
    [Min(0.02f)]
    [SerializeField] private float flashDuration = 0.14f;
    [SerializeField] private bool showHealthBar = true;
    [SerializeField] private bool hideHealthBarWhenFull = true;
    [SerializeField] private float healthBarHeightOffset = 0.55f;
    [SerializeField] private Vector2 healthBarSize = new Vector2(0.8f, 0.1f);

    [Header("Stan AI (tylko do odczytu)")]
    [SerializeField] private AIState currentState = AIState.Patrol;

    [Header("Zdarzenia (Events)")]
    public UnityEvent<float, float> onDamaged;
    public UnityEvent onDied;

    private Rigidbody2D _rb;
    private Collider2D _collider;
    private SpriteRenderer _spriteRenderer;

    private float _patrolMinX;
    private float _patrolMaxX;
    private Vector3 _spawnPosition;
    private float _facingSign = 1f;
    private bool _isDead;
    private float _deathTimer;
    private float _damageFlashTimer;
    private float _lastContactDamageTime = -99f;
    private Color _baseColor = Color.white;

    private PlayerController _targetPlayer;
    private float _stateTimer;
    private float _attackCooldownTimer;
    private float _outOfReachTimer;

    private Transform _detachedA;
    private Transform _detachedB;
    private Transform _healthBarRoot;
    private SpriteRenderer _healthBarFill;
    private GameObject _alertIconObj;
    private readonly Collider2D[] _wallHits = new Collider2D[6];

    public bool IsDead => _isDead;
    public float CurrentHealth => currentHealth;
    public float MaxHealth => maxHealth;
    public AIState CurrentState => currentState;

    private void Reset()
    {
        AutoWireLayers();
    }

    private void Awake()
    {
        _rb = GetComponent<Rigidbody2D>();
        _collider = GetComponent<Collider2D>();
        _spriteRenderer = GetComponent<SpriteRenderer>();

        AutoWireLayers();

        _rb.bodyType = RigidbodyType2D.Dynamic;
        _rb.freezeRotation = true;
        _rb.interpolation = RigidbodyInterpolation2D.Interpolate;

        if (_collider != null && _collider.sharedMaterial == null)
        {
            if (_sharedZeroFrictionMaterial == null)
            {
                _sharedZeroFrictionMaterial = new PhysicsMaterial2D("PatrolEnemyZeroFriction") { friction = 0f, bounciness = 0f };
            }
            _collider.sharedMaterial = _sharedZeroFrictionMaterial;
        }

        if (_spriteRenderer != null)
        {
            _baseColor = _spriteRenderer.color;
        }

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

        ComputePatrolRange(out _patrolMinX, out _patrolMaxX);
        SetupHealthBar();
        SetupAlertIndicator();
        UpdateHealthBar();
        SyncFacing();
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
    /// Odradza przeciwnika w pozycji startowej z pełnym HP i czystym stanem Patrol (styl Hollow Knight).
    /// </summary>
    public void ResetEnemy()
    {
        _isDead = false;
        _deathTimer = 0f;
        _damageFlashTimer = 0f;
        _stateTimer = 0f;
        _attackCooldownTimer = 0f;
        _outOfReachTimer = 0f;
        _targetPlayer = null;
        currentState = AIState.Patrol;
        currentHealth = maxHealth;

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
        if (_spriteRenderer != null) _spriteRenderer.color = _baseColor;
        SetAlertIconVisible(false);
        UpdateHealthBar();
        SyncFacing();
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
        else if (currentState == AIState.Windup && _spriteRenderer != null)
        {
            float pulse = 0.55f + 0.45f * Mathf.Sin(Time.time * 32f);
            _spriteRenderer.color = Color.Lerp(_baseColor, windupTelegraphColor, pulse);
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

        switch (currentState)
        {
            case AIState.Patrol:
                UpdatePatrol();
                TryDetectPlayer();
                break;

            case AIState.Alert:
                _rb.linearVelocity = new Vector2(0f, _rb.linearVelocity.y);
                _stateTimer -= dt;
                if (_stateTimer <= 0f)
                {
                    EnterState(AIState.Chase);
                }
                break;

            case AIState.Chase:
                UpdateChase(dt);
                break;

            case AIState.Windup:
                _rb.linearVelocity = new Vector2(0f, _rb.linearVelocity.y);
                FaceTarget();
                _stateTimer -= dt;
                if (_stateTimer <= 0f)
                {
                    StartLunge();
                }
                break;

            case AIState.Lunge:
                UpdateLunge(dt);
                break;

            case AIState.Recover:
                _rb.linearVelocity = new Vector2(Mathf.MoveTowards(_rb.linearVelocity.x, 0f, 30f * dt), _rb.linearVelocity.y);
                _stateTimer -= dt;
                if (_stateTimer <= 0f)
                {
                    if (IsTargetValidAndClose(loseAggroRange))
                        EnterState(AIState.Chase);
                    else
                        EnterState(AIState.ReturnToPatrol);
                }
                break;

            case AIState.ReturnToPatrol:
                UpdateReturnToPatrol();
                TryDetectPlayer();
                break;
        }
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

            case AIState.Chase:
                _outOfReachTimer = 0f;
                SetAlertIconVisible(false);
                break;

            case AIState.Windup:
                _stateTimer = windupDuration;
                FaceTarget();
                SetAlertIconVisible(true);
                break;

            case AIState.Lunge:
                _stateTimer = lungeDuration;
                SetAlertIconVisible(false);
                break;

            case AIState.Recover:
                _stateTimer = recoverDuration;
                _attackCooldownTimer = attackCooldown;
                SetAlertIconVisible(false);
                break;

            case AIState.ReturnToPatrol:
                _targetPlayer = null;
                SetAlertIconVisible(false);
                break;
        }
    }

    private void UpdatePatrol()
    {
        float x = _rb.position.x;
        bool reachedRight = _facingSign > 0f && x >= _patrolMaxX - 0.06f;
        bool reachedLeft = _facingSign < 0f && x <= _patrolMinX + 0.06f;
        bool hitWall = CheckWallAhead(_facingSign);
        bool atLedge = stopAtLedges && !HasGroundAhead(_facingSign);

        if (reachedRight || reachedLeft || hitWall || atLedge)
        {
            _facingSign = -_facingSign;
            SyncFacing();
        }

        _rb.linearVelocity = new Vector2(_facingSign * patrolSpeed, _rb.linearVelocity.y);
    }

    private void UpdateChase(float dt)
    {
        if (!IsTargetValidAndClose(loseAggroRange))
        {
            EnterState(AIState.ReturnToPatrol);
            return;
        }

        Vector2 toTarget = (Vector2)_targetPlayer.transform.position - _rb.position;
        float absX = Mathf.Abs(toTarget.x);
        float absY = Mathf.Abs(toTarget.y);

        if (absY > verticalDetectionTolerance * 1.6f)
        {
            _outOfReachTimer += dt;
            if (_outOfReachTimer > 1.4f)
            {
                EnterState(AIState.ReturnToPatrol);
                return;
            }
        }
        else
        {
            _outOfReachTimer = 0f;
        }

        if (absX > 0.15f)
        {
            _facingSign = Mathf.Sign(toTarget.x);
            SyncFacing();
        }

        bool blockedByWall = CheckWallAhead(_facingSign);
        bool blockedByLedge = stopAtLedges && !HasGroundAhead(_facingSign);

        // Jeśli gracz jest w zasięgu doskoku i przed nami jest bezpieczny grunt -> telegraf ataku!
        if (absX <= lungeRange && absY <= 1.8f && _attackCooldownTimer <= 0f && !blockedByWall && !blockedByLedge)
        {
            EnterState(AIState.Windup);
            return;
        }

        if (blockedByWall || blockedByLedge)
        {
            _rb.linearVelocity = new Vector2(0f, _rb.linearVelocity.y);
        }
        else
        {
            _rb.linearVelocity = new Vector2(_facingSign * chaseSpeed, _rb.linearVelocity.y);
        }
    }

    private void StartLunge()
    {
        EnterState(AIState.Lunge);
        _rb.linearVelocity = new Vector2(_facingSign * lungeSpeed, Mathf.Max(_rb.linearVelocity.y, lungeHopSpeed));
        GameParticlesUtility.SpawnJumpBurst(transform.position + Vector3.down * 0.2f, windupTelegraphColor, 6);
        AudioManager.Play(SfxType.Dash);
    }

    private void UpdateLunge(float dt)
    {
        _stateTimer -= dt;
        bool blockedByWall = CheckWallAhead(_facingSign);
        bool blockedByLedge = stopAtLedges && !HasGroundAhead(_facingSign);

        if (blockedByWall || blockedByLedge)
        {
            _rb.linearVelocity = new Vector2(0f, _rb.linearVelocity.y);
            EnterState(AIState.Recover);
            return;
        }

        _rb.linearVelocity = new Vector2(_facingSign * lungeSpeed, _rb.linearVelocity.y);

        if (_stateTimer <= 0f)
        {
            EnterState(AIState.Recover);
        }
    }

    private void UpdateReturnToPatrol()
    {
        float x = _rb.position.x;
        if (x >= _patrolMinX && x <= _patrolMaxX)
        {
            EnterState(AIState.Patrol);
            return;
        }

        float dir = x < _patrolMinX ? 1f : -1f;
        _facingSign = dir;
        SyncFacing();

        if (CheckWallAhead(dir) || (stopAtLedges && !HasGroundAhead(dir)))
        {
            // Nie może wrócić przez przeszkodę — zaczyna patrolować od obecnego miejsca.
            _patrolMinX = Mathf.Min(_patrolMinX, x);
            _patrolMaxX = Mathf.Max(_patrolMaxX, x);
            EnterState(AIState.Patrol);
            return;
        }

        _rb.linearVelocity = new Vector2(dir * patrolSpeed, _rb.linearVelocity.y);
    }

    private void TryDetectPlayer()
    {
        PlayerController found = FindClosestVisiblePlayer(detectionRange, verticalDetectionTolerance);
        if (found != null)
        {
            _targetPlayer = found;
            EnterState(AIState.Alert);
        }
    }

    private PlayerController FindClosestVisiblePlayer(float range, float maxVerticalDiff)
    {
        PlayerController[] players = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        PlayerController best = null;
        float bestDistSq = range * range;
        Vector2 myPos = _rb.position;

        for (int i = 0; i < players.Length; i++)
        {
            PlayerController p = players[i];
            if (p == null || !p.gameObject.activeInHierarchy || p.IsDowned) continue;

            Vector2 pPos = p.transform.position;
            if (Mathf.Abs(pPos.y - myPos.y) > maxVerticalDiff) continue;

            float dSq = (pPos - myPos).sqrMagnitude;
            if (dSq > bestDistSq) continue;

            // Sprawdzamy linię wzroku (czy między wrogiem a graczem nie ma ściany Ground).
            if (groundAndWallLayer.value != 0)
            {
                RaycastHit2D wallHit = Physics2D.Linecast(myPos + Vector2.up * 0.2f, pPos + Vector2.up * 0.2f, groundAndWallLayer);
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
        return ((Vector2)_targetPlayer.transform.position - _rb.position).sqrMagnitude <= maxRange * maxRange;
    }

    private void FaceTarget()
    {
        if (_targetPlayer == null) return;
        float dx = _targetPlayer.transform.position.x - _rb.position.x;
        if (Mathf.Abs(dx) > 0.05f)
        {
            _facingSign = Mathf.Sign(dx);
            SyncFacing();
        }
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        TryDamagePlayer(collision.collider);
    }

    private void OnCollisionStay2D(Collision2D collision)
    {
        TryDamagePlayer(collision.collider);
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

        // Trafienie strzałą od razu prowokuje przeciwnika w stronę strzelca!
        if (currentState == AIState.Patrol || currentState == AIState.ReturnToPatrol)
        {
            ArrowProjectile arrow = attacker != null ? attacker.GetComponent<ArrowProjectile>() : null;
            if (arrow != null && arrow.OwnerPlayer != null && !arrow.OwnerPlayer.IsDowned)
            {
                _targetPlayer = arrow.OwnerPlayer;
                EnterState(AIState.Alert);
            }
            else if (Mathf.Abs(attackDirection.x) > 0.05f)
            {
                _facingSign = -Mathf.Sign(attackDirection.x);
                SyncFacing();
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
        _rb.linearVelocity = Vector2.zero;
        _rb.gravityScale = 0f;
        _rb.bodyType = RigidbodyType2D.Kinematic;
        if (_collider != null) _collider.enabled = false;
        if (_healthBarRoot != null) _healthBarRoot.gameObject.SetActive(false);
        SetAlertIconVisible(false);

        CoinPickup.SpawnDroppedCoins(transform.position + Vector3.up * 0.25f, 1);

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
        float activeDamage = currentState == AIState.Lunge ? lungeDamage : contactDamage;
        if (activeDamage <= 0f) return;
        if (Time.time - _lastContactDamageTime < contactDamageCooldown) return;

        PlayerVitals vitals = other.GetComponentInParent<PlayerVitals>();
        if (vitals == null || vitals.IsDowned) return;

        _lastContactDamageTime = Time.time;
        vitals.TakeDamage(activeDamage);

        if (vitals.JustRespawnedThisFrame || vitals.IsDowned) return;

        if (contactKnockback > 0f)
        {
            Rigidbody2D pRb = vitals.GetComponent<Rigidbody2D>();
            if (pRb != null)
            {
                Vector2 dir = ((Vector2)vitals.transform.position - (Vector2)transform.position).normalized;
                if (dir.sqrMagnitude < 0.01f) dir = new Vector2(_facingSign, 0.5f);
                dir.y = Mathf.Max(dir.y, 0.45f);
                pRb.linearVelocity = Vector2.zero;
                pRb.AddForce(dir.normalized * contactKnockback, ForceMode2D.Impulse);
            }
        }
    }

    private bool CheckWallAhead(float dirSign)
    {
        if (_collider == null || groundAndWallLayer.value == 0) return false;

        Bounds b = _collider.bounds;
        float edgeX = dirSign >= 0f ? b.max.x : b.min.x;
        Vector2 origin = new Vector2(edgeX + dirSign * 0.10f, b.center.y);
        Vector2 size = new Vector2(0.16f, Mathf.Max(0.1f, b.size.y * 0.7f));

        ContactFilter2D filter = new ContactFilter2D { useLayerMask = true, layerMask = groundAndWallLayer, useTriggers = false };
        int count = Physics2D.OverlapBox(origin, size, 0f, filter, _wallHits);
        for (int i = 0; i < count; i++)
        {
            if (_wallHits[i] != null && _wallHits[i] != _collider && !_wallHits[i].usedByEffector) return true;
        }
        return false;
    }

    private bool HasGroundAhead(float dirSign)
    {
        if (_collider == null || groundAndWallLayer.value == 0) return true;

        Bounds b = _collider.bounds;
        Vector2 origin = new Vector2((dirSign >= 0f ? b.max.x : b.min.x) + dirSign * 0.16f, b.min.y + 0.05f);
        RaycastHit2D hit = Physics2D.Raycast(origin, Vector2.down, 0.55f, groundAndWallLayer);
        return hit.collider != null;
    }

    private void ComputePatrolRange(out float minX, out float maxX)
    {
        float ax = patrolPointA != null ? patrolPointA.position.x : transform.position.x + patrolPointAOffsetX;
        float bx = patrolPointB != null ? patrolPointB.position.x : transform.position.x + patrolPointBOffsetX;
        minX = Mathf.Min(ax, bx);
        maxX = Mathf.Max(ax, bx);
    }

    private void AutoWireLayers()
    {
        if (groundAndWallLayer.value == 0)
        {
            int groundIndex = LayerMask.NameToLayer("Ground");
            if (groundIndex >= 0) groundAndWallLayer = 1 << groundIndex;
        }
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
        float minX, maxX;
        if (Application.isPlaying) { minX = _patrolMinX; maxX = _patrolMaxX; }
        else ComputePatrolRange(out minX, out maxX);

        Gizmos.color = Color.green;
        Vector3 a = new Vector3(minX, transform.position.y, 0f);
        Vector3 b = new Vector3(maxX, transform.position.y, 0f);
        Gizmos.DrawLine(a, b);
        Gizmos.DrawWireSphere(a, 0.15f);
        Gizmos.DrawWireSphere(b, 0.15f);

        Gizmos.color = new Color(1f, 0.78f, 0.2f, 0.5f);
        Gizmos.DrawWireSphere(transform.position, detectionRange);
        Gizmos.color = new Color(1f, 0.3f, 0.2f, 0.65f);
        Gizmos.DrawWireSphere(transform.position, lungeRange);
    }
}
