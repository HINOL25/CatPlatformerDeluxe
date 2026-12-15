using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Latający przeciwnik (Flying Patrolling Enemy z GDD 4.2):
/// patroluje w powietrzu między dwoma punktami A <-> B (w dowolnym kierunku 2D — poziomo, pionowo lub po skosie),
/// ignorując platformy i grawitację. Świetny cel do strzelania z łuku i zagadek powietrznych!
///
/// JAK DZIAŁA:
/// - Porusza się kinematycznie (Rigidbody2D.Kinematic, Collider2D isTrigger = true), więc przelatuje płynnie
///   nad/przez platformy i ściany bez zacinania się.
/// - Posiada delikatne falowanie pionowe ('hoverAmplitude', 'hoverSpeed'), aby wyglądał jak żywy duch / ptak.
/// - Po kontakcie z graczem zadaje 'contactDamage' i lekko odrzuca.
/// - Implementuje IDamageable: trafienia strzałami zmniejszają HP, uruchamiają Hitstop, iskry i dźwięki AudioManager.
/// - Gotowy na przyszłe rozszerzenie wiatrem: jeśli podepniesz do niego WindGenerator jako dziecko,
///   możesz włączyć 'triggerWindGustOnPlayerNear', aby okresowo zdmuchiwał graczy!
///
/// JAK EDYTOWAĆ:
/// - Ustaw punkty A i B przez przypisanie obiektów Transform ('Patrol Point A/B') ALBO przez wektory
///   'Point A Local Offset' i 'Point B Local Offset' (np. (-3, 0) i (3, 1.5) — błękitna linia Gizmo pokaże trasę lotu).
/// - Zmień 'Move Speed', 'Wait At Ends', 'Hover Amplitude' oraz 'Max Health' w Inspektorze.
/// </summary>
[RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
public class FlyingEnemy : MonoBehaviour, IDamageable
{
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

    [Header("Obrażenia kontaktowe")]
    [Min(0f)]
    [SerializeField] private float contactDamage = 20f;
    [Min(0f)]
    [SerializeField] private float contactKnockback = 7.5f;
    [Min(0.1f)]
    [SerializeField] private float contactDamageCooldown = 0.55f;

    [Header("Wygląd i Pasek HP")]
    [SerializeField] private bool spriteFacesRight = true;
    [SerializeField] private Color damageFlashColor = new Color(1f, 0.32f, 0.32f, 1f);
    [Min(0.02f)]
    [SerializeField] private float flashDuration = 0.14f;
    [SerializeField] private bool showHealthBar = true;
    [SerializeField] private bool hideHealthBarWhenFull = true;
    [SerializeField] private float healthBarHeightOffset = 0.58f;
    [SerializeField] private Vector2 healthBarSize = new Vector2(0.8f, 0.1f);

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

    private bool _isDead;
    private float _deathTimer;
    private float _damageFlashTimer;
    private float _lastContactTime = -99f;
    private Color _baseColor = Color.white;

    private Transform _detachedA;
    private Transform _detachedB;
    private Transform _healthBarRoot;
    private SpriteRenderer _healthBarFill;

    public bool IsDead => _isDead;
    public float CurrentHealth => currentHealth;
    public float MaxHealth => maxHealth;

    private void Reset()
    {
        Collider2D col = GetComponent<Collider2D>();
        if (col != null) col.isTrigger = true;
    }

    private void Awake()
    {
        _rb = GetComponent<Rigidbody2D>();
        _collider = GetComponent<Collider2D>();
        _spriteRenderer = GetComponent<SpriteRenderer>();

        _rb.bodyType = RigidbodyType2D.Kinematic;
        _rb.gravityScale = 0f;
        _rb.freezeRotation = true;
        _rb.interpolation = RigidbodyInterpolation2D.Interpolate;

        // Latający wróg jest triggerem, więc całkowicie ignoruje platformy i ściany, a nadal trafiają go strzały i wykrywa graczy!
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
    /// Odradza latającego przeciwnika w pozycji startowej z pełnym HP (styl Hollow Knight).
    /// </summary>
    public void ResetEnemy()
    {
        _isDead = false;
        _deathTimer = 0f;
        _damageFlashTimer = 0f;
        _waitTimer = 0f;
        _headingToB = true;
        currentHealth = maxHealth;

        gameObject.SetActive(true);
        transform.position = _spawnPosition;
        _logicalPosition = _spawnPosition;
        if (_rb != null) _rb.position = _spawnPosition;
        if (_collider != null) _collider.enabled = true;
        if (_spriteRenderer != null) _spriteRenderer.color = _baseColor;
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

        if (_waitTimer > 0f)
        {
            _waitTimer -= Time.fixedDeltaTime;
        }
        else
        {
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
                Vector2 dir = delta / dist;
                _logicalPosition = Vector2.MoveTowards(_logicalPosition, target, moveSpeed * Time.fixedDeltaTime);
                if (Mathf.Abs(dir.x) > 0.05f)
                {
                    _facingSign = Mathf.Sign(dir.x);
                    SyncFacing();
                }
            }
        }

        float hoverY = hoverAmplitude > 0f ? Mathf.Sin(Time.time * hoverSpeed) * hoverAmplitude : 0f;
        _rb.MovePosition(_logicalPosition + new Vector2(0f, hoverY));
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

        AudioManager.Play(SfxType.EnemyHit);
        return HitResult.Damaged;
    }

    private void Die()
    {
        _isDead = true;
        _deathTimer = 0f;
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
        if (Time.time - _lastContactTime < contactDamageCooldown) return;

        PlayerVitals vitals = other.GetComponentInParent<PlayerVitals>();
        if (vitals == null || vitals.IsDowned) return;

        _lastContactTime = Time.time;
        vitals.TakeDamage(contactDamage);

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
    }
}
