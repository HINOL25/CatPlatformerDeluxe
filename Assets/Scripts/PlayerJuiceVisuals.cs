using UnityEngine;

/// <summary>
/// Dodaje efekty "Juice" do gracza: proceduralny Squash & Stretch (rozciąganie przy skoku/dashu, spłaszczanie przy lądowaniu),
/// błysk po obrażeniach oraz emisję cząsteczek (kurz przy skoku, lądowaniu, ślizgu po ścianie i dashu).
///
/// JAK DZIAŁA:
/// - W Awake() tworzy niewidoczny w logice obiekt podrzędny 'VisualProxy' ze skopiowanym SpriteRendererem
///   (wyłączając oryginalny SpriteRenderer na rodzicu, ale kopiując z niego sprite/flipX/color co klatkę).
///   Dzięki temu Squash & Stretch NIE zniekształca BoxCollider2D, GroundCheck ani kropek celowania!
/// - Punkt odkształcenia zakotwiczony jest przy stopach postaci, więc przy spłaszczeniu kot dociska się do ziemi,
///   a nie unosi w powietrzu (jak w Celeste).
/// - Automatycznie nasłuchuje stanów z PlayerController i zdarzeń z PlayerVitals.
///
/// JAK EDYTOWAĆ:
/// - Dostosuj skale w Inspektorze: 'Jump Stretch Scale', 'Land Squash Scale', 'Dash Stretch Scale' i 'Return Speed'.
/// - Wyłącz 'Enable Squash And Stretch' lub 'Enable Particles', jeśli chcesz testować samą fizykę bez efektów.
/// </summary>
[RequireComponent(typeof(PlayerController), typeof(SpriteRenderer))]
public class PlayerJuiceVisuals : MonoBehaviour
{
    [Header("Squash & Stretch")]
    [SerializeField] private bool enableSquashAndStretch = true;
    [SerializeField] private Vector2 jumpStretchScale = new Vector2(0.76f, 1.28f);
    [SerializeField] private Vector2 doubleJumpStretchScale = new Vector2(0.72f, 1.32f);
    [SerializeField] private Vector2 landSquashScale = new Vector2(1.30f, 0.72f);
    [SerializeField] private Vector2 dashStretchScale = new Vector2(1.36f, 0.70f);
    [Min(1f)]
    [SerializeField] private float returnSpeed = 14f;

    [Header("Cząsteczki (Particles)")]
    [SerializeField] private bool enableParticles = true;
    [SerializeField] private Color dashParticleColor = new Color(0.65f, 0.92f, 1f, 0.95f);
    [SerializeField] private Color jumpDustColor = new Color(0.95f, 0.94f, 0.88f, 0.9f);
    [Min(0.03f)]
    [SerializeField] private float wallSlideDustInterval = 0.14f;

    [Header("Błysk po obrażeniach")]
    [SerializeField] private Color damageFlashColor = new Color(1f, 0.32f, 0.32f, 1f);
    [Min(0.05f)]
    [SerializeField] private float damageFlashDuration = 0.18f;

    private PlayerController _controller;
    private PlayerVitals _vitals;
    private SpriteRenderer _sourceRenderer;
    private SpriteRenderer _proxyRenderer;
    private Transform _proxyTransform;
    private Collider2D _collider;

    private Vector2 _currentScale = Vector2.one;
    private float _spriteHalfHeight = 0.5f;
    private float _damageFlashTimer;
    private float _wallDustTimer;

    private bool _wasGrounded;
    private bool _wasDashing;
    private float _lastAirVy;

    private void Awake()
    {
        _controller = GetComponent<PlayerController>();
        _vitals = GetComponent<PlayerVitals>();
        _sourceRenderer = GetComponent<SpriteRenderer>();
        _collider = GetComponent<Collider2D>();

        CreateVisualProxy();
    }

    private void OnEnable()
    {
        if (_controller != null)
        {
            _controller.OnJumped += HandleJumped;
            _controller.OnDashed += HandleDashed;
        }

        if (_vitals != null)
        {
            _vitals.OnDamagedFeedback += HandleDamaged;
            _vitals.OnRevivedFeedback += HandleRevived;
        }
    }

    private void OnDisable()
    {
        if (_controller != null)
        {
            _controller.OnJumped -= HandleJumped;
            _controller.OnDashed -= HandleDashed;
        }

        if (_vitals != null)
        {
            _vitals.OnDamagedFeedback -= HandleDamaged;
            _vitals.OnRevivedFeedback -= HandleRevived;
        }

        // Gdy skrypt zostanie wyłączony, przywracamy widoczność oryginalnego SpriteRenderera.
        if (_sourceRenderer != null) _sourceRenderer.enabled = true;
        if (_proxyRenderer != null) _proxyRenderer.enabled = false;
    }

    private void CreateVisualProxy()
    {
        if (_sourceRenderer == null) return;

        GameObject proxyObj = new GameObject("VisualProxy");
        proxyObj.transform.SetParent(transform, false);
        _proxyTransform = proxyObj.transform;

        _proxyRenderer = proxyObj.AddComponent<SpriteRenderer>();
        SyncProxyFromSource();

        if (_sourceRenderer.sprite != null)
        {
            _spriteHalfHeight = _sourceRenderer.sprite.bounds.extents.y;
        }

        _sourceRenderer.enabled = false;
    }

    private void Update()
    {
        if (Time.timeScale <= 0f || _controller == null)
        {
            return;
        }

        // Wykrywanie lądowania (przejście z powietrza na ziemię) -> Squash + kurz pod stopami!
        bool groundedNow = _controller.IsGrounded;
        if (groundedNow && !_wasGrounded && _lastAirVy < -1.5f)
        {
            float intensity = Mathf.Clamp01(Mathf.Abs(_lastAirVy) / 14f);
            if (enableSquashAndStretch)
            {
                Vector2 squash = Vector2.Lerp(new Vector2(1.12f, 0.88f), landSquashScale, intensity);
                ApplyPulse(squash);
            }

            if (enableParticles)
            {
                GameParticlesUtility.SpawnLandingDust(GetFeetWorldPos(), intensity);
            }
            AudioManager.Play(SfxType.Land, Mathf.Clamp(intensity * 0.7f, 0.25f, 0.7f));
        }

        if (!groundedNow)
        {
            _lastAirVy = _controller.CurrentVelocity.y;
        }
        else
        {
            _lastAirVy = 0f;
        }

        _wasGrounded = groundedNow;

        // Kurz przy ślizgu po ścianie (Wall Slide)
        if (enableParticles && _controller.IsWallSliding)
        {
            _wallDustTimer -= Time.deltaTime;
            if (_wallDustTimer <= 0f)
            {
                _wallDustTimer = wallSlideDustInterval;
                Vector3 wallPos = transform.position + Vector3.right * (_controller.WallDirection * 0.42f);
                GameParticlesUtility.SpawnWallSlideDust(wallPos, _controller.WallDirection);
            }
        }
        else
        {
            _wallDustTimer = 0f;
        }

        // Płynny powrót skali Squash & Stretch do (1, 1)
        _currentScale = Vector2.Lerp(_currentScale, Vector2.one, 1f - Mathf.Exp(-returnSpeed * Time.deltaTime));

        if (_damageFlashTimer > 0f)
        {
            _damageFlashTimer = Mathf.Max(0f, _damageFlashTimer - Time.deltaTime);
        }

        _wasDashing = _controller.IsDashing;
        _ = _wasDashing;
    }

    private void LateUpdate()
    {
        if (_proxyRenderer == null || _sourceRenderer == null) return;

        // Utrzymujemy oryginalny SpriteRenderer wyłączony, aby nie rysować podwójnego kota,
        // jednocześnie kopiując wszystkie jego zmiany (np. flipX, kolor, animacje).
        if (_sourceRenderer.enabled) _sourceRenderer.enabled = false;
        _proxyRenderer.enabled = true;

        SyncProxyFromSource();

        // Jeśli gracz jest w stanie Powalony (Revive), lekko przygaszamy i pulsujemy alfą.
        if (_vitals != null && _vitals.IsDowned)
        {
            Color c = _proxyRenderer.color;
            c.a = 0.45f + 0.25f * Mathf.Sin(Time.unscaledTime * 8f);
            _proxyRenderer.color = Color.Lerp(c, new Color(0.75f, 0.85f, 1f, c.a), 0.4f);
        }
        else if (_damageFlashTimer > 0f)
        {
            float t = damageFlashDuration > 0f ? Mathf.Clamp01(_damageFlashTimer / damageFlashDuration) : 0f;
            _proxyRenderer.color = Color.Lerp(_proxyRenderer.color, damageFlashColor, t);
        }

        if (enableSquashAndStretch && _proxyTransform != null)
        {
            _proxyTransform.localScale = new Vector3(_currentScale.x, _currentScale.y, 1f);
            // Przesuwamy środek sprite'a tak, aby dolna krawędź (stopy) zawsze dotykała podłoża!
            float feetOffset = (_currentScale.y - 1f) * _spriteHalfHeight;
            _proxyTransform.localPosition = new Vector3(0f, feetOffset, 0f);
        }
        else if (_proxyTransform != null)
        {
            _proxyTransform.localScale = Vector3.one;
            _proxyTransform.localPosition = Vector3.zero;
        }
    }

    /// <summary>
    /// Pozwala zewnętrznym obiektom (np. JumpPad) wywołać impuls Squash & Stretch.
    /// </summary>
    public void ApplyPulse(Vector2 targetScale)
    {
        if (!enableSquashAndStretch) return;
        _currentScale = targetScale;
    }

    private void HandleJumped(PlayerController.JumpKind kind)
    {
        if (enableSquashAndStretch)
        {
            ApplyPulse(kind == PlayerController.JumpKind.Double ? doubleJumpStretchScale : jumpStretchScale);
        }

        if (enableParticles)
        {
            int count = kind == PlayerController.JumpKind.Double ? 11 : 8;
            GameParticlesUtility.SpawnJumpBurst(GetFeetWorldPos(), jumpDustColor, count);
        }
    }

    private void HandleDashed(Vector2 dashDir)
    {
        if (enableSquashAndStretch)
        {
            bool mostlyVertical = Mathf.Abs(dashDir.y) > Mathf.Abs(dashDir.x);
            ApplyPulse(mostlyVertical
                ? new Vector2(dashStretchScale.y, dashStretchScale.x)
                : dashStretchScale);
        }

        if (enableParticles)
        {
            GameParticlesUtility.SpawnDashBurst(transform.position, dashDir, dashParticleColor);
        }
    }

    private void HandleDamaged()
    {
        _damageFlashTimer = damageFlashDuration;
        ApplyPulse(new Vector2(1.26f, 0.76f));

        if (enableParticles)
        {
            GameParticlesUtility.SpawnDamageSparks(transform.position, damageFlashColor);
        }
    }

    private void HandleRevived()
    {
        ApplyPulse(new Vector2(0.82f, 1.24f));
        if (enableParticles)
        {
            GameParticlesUtility.SpawnReviveBurst(transform.position);
        }
    }

    private void SyncProxyFromSource()
    {
        _proxyRenderer.sprite = _sourceRenderer.sprite;
        _proxyRenderer.color = _sourceRenderer.color;
        _proxyRenderer.flipX = _sourceRenderer.flipX;
        _proxyRenderer.flipY = _sourceRenderer.flipY;
        _proxyRenderer.sortingLayerID = _sourceRenderer.sortingLayerID;
        _proxyRenderer.sortingOrder = _sourceRenderer.sortingOrder;
        _proxyRenderer.sharedMaterial = _sourceRenderer.sharedMaterial;

        if (_sourceRenderer.sprite != null)
        {
            _spriteHalfHeight = _sourceRenderer.sprite.bounds.extents.y;
        }
    }

    private Vector3 GetFeetWorldPos()
    {
        if (_collider != null)
        {
            return new Vector3(_collider.bounds.center.x, _collider.bounds.min.y + 0.05f, transform.position.z);
        }
        return transform.position + Vector3.down * 0.45f;
    }
}
