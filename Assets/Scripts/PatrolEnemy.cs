using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Podstawowy przeciwnik naziemny (Standard Patrolling Enemy z GDD 4.2):
/// chodzi po ziemi między punktami A i B (albo zawraca przy ścianach i krawędziach przepaści),
/// zadaje obrażenia kontaktowe graczom i przyjmuje obrażenia ze wszystkich stron (bez tarczy).
///
/// JAK DZIAŁA:
/// - W FixedUpdate() porusza się poziomo między _patrolMinX a _patrolMaxX z prędkością 'patrolSpeed'.
/// - Automatycznie zawraca, gdy dotrze do punktu A/B, napotka ścianę ('CheckWallAhead') lub krawędź platformy
///   ('stopAtLedges = true', aby nie spadał w przepaść).
/// - Implementuje IDamageable: każda strzała zadaje mu obrażenia, uruchamia Hitstop, cząsteczki iskier i AudioManager.
/// - Posiada opcjonalny pasek zdrowia nad głową oraz płynne zanikanie po śmierci.
///
/// JAK EDYTOWAĆ:
/// - Punkty patrolu A/B działają dokładnie tak jak w ShieldedEnemy:
///   1) Przypisz obiekty Transform do 'Patrol Point A' i 'Patrol Point B' (mogą być dziećmi obiektu — zostaną odpięte na starcie), ALBO
///   2) Zostaw je puste i wpisz 'Patrol Point A Offset X' / 'Patrol Point B Offset X' (zielona linia Gizmo pokazuje zakres).
/// - Zmień 'Max Health', 'Patrol Speed', 'Contact Damage' i 'Contact Knockback' w Inspektorze.
/// </summary>
[RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
public class PatrolEnemy : MonoBehaviour, IDamageable
{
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

    [Header("Obrażenia kontaktowe")]
    [Min(0f)]
    [SerializeField] private float contactDamage = 20f;
    [Min(0f)]
    [SerializeField] private float contactKnockback = 8f;
    [Min(0.1f)]
    [SerializeField] private float contactDamageCooldown = 0.5f;

    [Header("Wygląd i Pasek HP")]
    [SerializeField] private bool spriteFacesRight = true;
    [SerializeField] private Color damageFlashColor = new Color(1f, 0.3f, 0.3f, 1f);
    [Min(0.02f)]
    [SerializeField] private float flashDuration = 0.14f;
    [SerializeField] private bool showHealthBar = true;
    [SerializeField] private bool hideHealthBarWhenFull = true;
    [SerializeField] private float healthBarHeightOffset = 0.55f;
    [SerializeField] private Vector2 healthBarSize = new Vector2(0.8f, 0.1f);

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

    private Transform _detachedA;
    private Transform _detachedB;
    private Transform _healthBarRoot;
    private SpriteRenderer _healthBarFill;
    private readonly Collider2D[] _wallHits = new Collider2D[6];

    public bool IsDead => _isDead;
    public float CurrentHealth => currentHealth;
    public float MaxHealth => maxHealth;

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
    /// Odradza przeciwnika w pozycji startowej z pełnym HP (styl Hollow Knight przy Checkpoincie).
    /// </summary>
    public void ResetEnemy()
    {
        _isDead = false;
        _deathTimer = 0f;
        _damageFlashTimer = 0f;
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

        if (_damageFlashTimer > 0f)
        {
            _damageFlashTimer = Mathf.Max(0f, _damageFlashTimer - Time.deltaTime);
            if (_spriteRenderer != null)
            {
                float t = flashDuration > 0f ? Mathf.Clamp01(_damageFlashTimer / flashDuration) : 0f;
                _spriteRenderer.color = Color.Lerp(_baseColor, damageFlashColor, t);
            }
        }
    }

    private void FixedUpdate()
    {
        if (_isDead) return;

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

        AudioManager.Play(SfxType.EnemyHit);
        return HitResult.Damaged;
    }

    private void Die()
    {
        _isDead = true;
        _deathTimer = 0f;
        _rb.linearVelocity = Vector2.zero;
        _rb.gravityScale = 0f;
        _rb.bodyType = RigidbodyType2D.Kinematic;
        if (_collider != null) _collider.enabled = false;
        if (_healthBarRoot != null) _healthBarRoot.gameObject.SetActive(false);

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
        if (_isDead || other == null || contactDamage <= 0f) return;
        if (Time.time - _lastContactDamageTime < contactDamageCooldown) return;

        PlayerVitals vitals = other.GetComponentInParent<PlayerVitals>();
        if (vitals == null || vitals.IsDowned) return;

        _lastContactDamageTime = Time.time;
        vitals.TakeDamage(contactDamage);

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
        Vector2 origin = new Vector2((dirSign >= 0f ? b.max.x : b.min.x) + dirSign * 0.14f, b.min.y + 0.05f);
        RaycastHit2D hit = Physics2D.Raycast(origin, Vector2.down, 0.45f, groundAndWallLayer);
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
    }
}
