using System.Collections;
using UnityEngine;

/// <summary>
/// Rozbudowany system proceduralnych animacji 2D i efektów "Juice" dla Kuro i Shiro (gotowy od razu na pojedynczych sprite'ach!):
/// - Oddychanie w bezruchu (Idle Breathing),
/// - Żywy bieg z rytmicznym podskakiwaniem, pochyleniem do przodu i kurzem spod łapek (Run Bob & Lean),
/// - Foot-anchored Squash & Stretch przy skoku, podwójnym skoku, lądowaniu i dashu (bez zniekształcania kolidera!),
/// - Salto 360° przy podwójnym skoku (Double Jump Flip),
/// - Pochylenie przy ślizgu po ścianie (Wall Slide Lean),
/// - Widoczny, proceduralny ŁUK z naciąganą cięciwą i świecącym grotem obracający się 360° w stronę celowania!
/// - Smugi / duchy po Dashu (Dash Afterimage Ghosts),
/// - Błysk przy obrażeniach oraz przechylenie i pulsowanie w stanie Powalony (Downed).
/// - Automatycznie ustępuje miejsca prawdziwym animacjom klatkowym, jeśli podepniesz RuntimeAnimatorController (z PlayerAnimatorBridge)!
///
/// JAK DZIAŁA:
/// - Tworzy dziecko 'VisualProxy' ze skopiowanym SpriteRendererem (wyłączając główny SpriteRenderer na rodzicu),
///   zakotwiczone przy stopach kota — dzięki temu kolider BoxCollider2D i GroundCheck pozostają w 100% stabilne.
/// - Gdy podłączony zostanie Animator z przypisanym RuntimeAnimatorControllerem, wyłącza proceduralne kołysanie/pochylanie biegu,
///   zachowując Squash & Stretch, cząsteczki, duchy Dasha i obracający się łuk celowania.
///
/// JAK EDYTOWAĆ:
/// - Wszystkie animacje możesz niezależnie włączać/wyłączać i dostrajać w Inspektorze (sekcje Squash & Stretch, Animacje Proceduralne, Łuk, Duchy Dasha).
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

    [Header("Animacje proceduralne (na pojedynczym sprite'cie)")]
    [SerializeField] private bool enableProceduralMotion = true;
    [SerializeField] private float idleBreathSpeed = 3.2f;
    [SerializeField] private float idleBreathAmount = 0.035f;
    [SerializeField] private float runBobSpeed = 16f;
    [SerializeField] private float runBobHeight = 0.075f;
    [SerializeField] private float runLeanMaxDegrees = 10f;
    [SerializeField] private float wallSlideLeanDegrees = 13f;
    [SerializeField] private bool enableDoubleJumpFlip = true;
    [SerializeField] private float doubleJumpFlipDuration = 0.28f;

    [Header("Widoczny Łuk podczas celowania (360°)")]
    [SerializeField] private bool showAimBowVisual = true;
    [SerializeField] private float bowOrbitRadius = 0.36f;
    [SerializeField] private Color bowWoodColor = new Color(0.85f, 0.66f, 0.38f, 1f);
    [SerializeField] private Color bowStringColor = new Color(0.95f, 0.96f, 1.0f, 0.92f);

    [Header("Duchy po Dashu (Afterimages)")]
    [SerializeField] private bool enableDashAfterimages = true;
    [Min(0.015f)]
    [SerializeField] private float afterimageInterval = 0.038f;
    [Min(0.08f)]
    [SerializeField] private float afterimageLifetime = 0.24f;

    [Header("Cząsteczki (Particles)")]
    [SerializeField] private bool enableParticles = true;
    [SerializeField] private Color dashParticleColor = new Color(0.65f, 0.92f, 1f, 0.95f);
    [SerializeField] private Color jumpDustColor = new Color(0.95f, 0.94f, 0.88f, 0.9f);
    [Min(0.03f)]
    [SerializeField] private float wallSlideDustInterval = 0.14f;
    [Min(0.08f)]
    [SerializeField] private float runFootstepDustInterval = 0.22f;

    [Header("Błysk po obrażeniach")]
    [SerializeField] private Color damageFlashColor = new Color(1.5f, 0.45f, 0.45f, 1f);
    [Min(0.05f)]
    [SerializeField] private float damageFlashDuration = 0.18f;

    private PlayerController _controller;
    private PlayerArrowShooter _shooter;
    private PlayerVitals _vitals;
    private Animator _animator;
    private SpriteRenderer _sourceRenderer;
    private SpriteRenderer _proxyRenderer;
    private Transform _proxyTransform;
    private Collider2D _collider;

    // Wizualizacja proceduralnego łuku
    private Transform _bowRoot;
    private LineRenderer _bowArcLine;
    private LineRenderer _bowStringLine;
    private SpriteRenderer _bowTipGlow;

    private Vector2 _currentScale = Vector2.one;
    private float _spriteHalfHeight = 0.5f;
    private float _damageFlashTimer;
    private float _wallDustTimer;
    private float _runDustTimer;
    private float _afterimageTimer;
    private float _runPhase;
    private float _currentTiltAngle;
    private float _flipTimer;
    private float _flipDirection = 1f;

    private bool _wasGrounded;
    private float _lastAirVy;

    private void Awake()
    {
        _controller = GetComponent<PlayerController>();
        _shooter = GetComponent<PlayerArrowShooter>();
        _vitals = GetComponent<PlayerVitals>();
        _animator = GetComponent<Animator>();
        _sourceRenderer = GetComponent<SpriteRenderer>();
        _collider = GetComponent<Collider2D>();

        CreateVisualProxy();
        if (showAimBowVisual) CreateBowVisual();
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

        if (_sourceRenderer != null) _sourceRenderer.enabled = true;
        if (_proxyRenderer != null) _proxyRenderer.enabled = false;
        if (_bowRoot != null) _bowRoot.gameObject.SetActive(false);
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

    private void CreateBowVisual()
    {
        GameObject bowObj = new GameObject("AimBowVisual");
        bowObj.transform.SetParent(transform, false);
        _bowRoot = bowObj.transform;

        Material unlitMat = GameParticlesUtility.GetSharedParticleMaterial();

        // Łęczysko łuku (wygięty łuk z 7 punktów)
        GameObject arcObj = new GameObject("BowArc");
        arcObj.transform.SetParent(_bowRoot, false);
        _bowArcLine = arcObj.AddComponent<LineRenderer>();
        _bowArcLine.useWorldSpace = false;
        _bowArcLine.positionCount = 7;
        _bowArcLine.startWidth = 0.055f;
        _bowArcLine.endWidth = 0.055f;
        _bowArcLine.sharedMaterial = unlitMat;
        _bowArcLine.sortingOrder = 39;
        _bowArcLine.startColor = bowWoodColor;
        _bowArcLine.endColor = bowWoodColor;

        // Cięciwa (3 punkty: góra łuku -> naciąg środka -> dół łuku)
        GameObject strObj = new GameObject("BowString");
        strObj.transform.SetParent(_bowRoot, false);
        _bowStringLine = strObj.AddComponent<LineRenderer>();
        _bowStringLine.useWorldSpace = false;
        _bowStringLine.positionCount = 3;
        _bowStringLine.startWidth = 0.025f;
        _bowStringLine.endWidth = 0.025f;
        _bowStringLine.sharedMaterial = unlitMat;
        _bowStringLine.sortingOrder = 38;
        _bowStringLine.startColor = bowStringColor;
        _bowStringLine.endColor = bowStringColor;

        // Świecący grot naciągniętej strzały (HDR — wyraźny w ciemnych jaskiniach!)
        GameObject tipObj = new GameObject("ArrowTipGlow");
        tipObj.transform.SetParent(_bowRoot, false);
        tipObj.transform.localScale = new Vector3(0.14f, 0.14f, 1f);
        _bowTipGlow = tipObj.AddComponent<SpriteRenderer>();
        _bowTipGlow.sprite = ProceduralSpriteUtility.GetCircleSprite();
        _bowTipGlow.sharedMaterial = unlitMat;
        _bowTipGlow.sortingOrder = 40;

        _bowRoot.gameObject.SetActive(false);
    }

    private void Update()
    {
        if (Time.timeScale <= 0f || _controller == null) return;

        float dt = Time.deltaTime;
        bool groundedNow = _controller.IsGrounded;
        Vector2 vel = _controller.CurrentVelocity;

        // Wykrywanie lądowania -> Squash + kurz pod stopami!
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

        _lastAirVy = groundedNow ? 0f : vel.y;
        _wasGrounded = groundedNow;

        // Faza biegu + drobny kurz spod łapek
        float speedX = Mathf.Abs(vel.x);
        if (groundedNow && speedX > 0.6f && !_controller.IsDashing)
        {
            _runPhase += dt * runBobSpeed * Mathf.Clamp(speedX / 7.5f, 0.6f, 1.35f);
            if (enableParticles)
            {
                _runDustTimer -= dt;
                if (_runDustTimer <= 0f)
                {
                    _runDustTimer = runFootstepDustInterval;
                    GameParticlesUtility.SpawnJumpBurst(GetFeetWorldPos(), jumpDustColor, 2);
                }
            }
        }
        else
        {
            _runPhase = 0f;
            _runDustTimer = 0.05f;
        }

        // Kurz przy ślizgu po ścianie
        if (enableParticles && _controller.IsWallSliding)
        {
            _wallDustTimer -= dt;
            if (_wallDustTimer <= 0f)
            {
                _wallDustTimer = wallSlideDustInterval;
                Vector3 wallPos = transform.position + Vector3.right * (_controller.WallDirection * 0.34f);
                GameParticlesUtility.SpawnWallSlideDust(wallPos, _controller.WallDirection);
            }
        }
        else
        {
            _wallDustTimer = 0f;
        }

        // Duchy po Dashu (Afterimages)
        if (enableDashAfterimages && _controller.IsDashing)
        {
            _afterimageTimer -= dt;
            if (_afterimageTimer <= 0f)
            {
                _afterimageTimer = afterimageInterval;
                SpawnAfterimageGhost();
            }
        }
        else
        {
            _afterimageTimer = 0f;
        }

        if (_flipTimer > 0f)
        {
            _flipTimer = Mathf.Max(0f, _flipTimer - dt);
        }

        _currentScale = Vector2.Lerp(_currentScale, Vector2.one, 1f - Mathf.Exp(-returnSpeed * dt));

        if (_damageFlashTimer > 0f)
        {
            _damageFlashTimer = Mathf.Max(0f, _damageFlashTimer - dt);
        }
    }

    private void LateUpdate()
    {
        if (_proxyRenderer == null || _sourceRenderer == null) return;

        if (_sourceRenderer.enabled) _sourceRenderer.enabled = false;
        _proxyRenderer.enabled = true;
        SyncProxyFromSource();

        // Gdy podpięty jest prawdziwy AnimatorController ze sprite-sheetami, ustępujemy proceduralnemu kołysaniu/obrotowi!
        bool hasRealSpriteAnimations = _animator != null && _animator.runtimeAnimatorController != null;
        bool useProceduralPose = enableProceduralMotion && !hasRealSpriteAnimations;

        bool isDowned = _vitals != null && _vitals.IsDowned;
        bool isAiming = _shooter != null && _shooter.IsAiming && !isDowned;
        Vector2 vel = _controller != null ? _controller.CurrentVelocity : Vector2.zero;
        bool grounded = _controller != null && _controller.IsGrounded;
        float speedX = Mathf.Abs(vel.x);

        // Kolor: stan Powalony / błysk obrażeń
        if (isDowned)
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

        // Obliczanie finalnej skali, przesunięcia i pochylenia
        Vector2 finalScale = enableSquashAndStretch ? _currentScale : Vector2.one;
        float extraY = 0f;
        float targetTilt = 0f;

        if (useProceduralPose)
        {
            if (isDowned)
            {
                targetTilt = (_controller != null && _controller.FacingDirection.x >= 0f) ? -68f : 68f;
                extraY = -0.10f;
            }
            else if (isAiming)
            {
                // Lekkie odchylenie ciała przy naciąganiu łuku
                float aimX = _shooter.AimDirection.x;
                float charge = _shooter.CurrentChargeNormalized;
                targetTilt = Mathf.Sign(aimX == 0f ? 1f : aimX) * (6f * charge);
                finalScale.x *= 1f + 0.04f * charge;
                finalScale.y *= 1f - 0.04f * charge;
            }
            else if (_controller != null && _controller.IsWallSliding)
            {
                targetTilt = _controller.WallDirection * wallSlideLeanDegrees;
            }
            else if (grounded && speedX > 0.6f && !_controller.IsDashing)
            {
                // Żywe podskoki i pochylenie biegu
                extraY = Mathf.Abs(Mathf.Sin(_runPhase)) * runBobHeight;
                targetTilt = Mathf.Clamp(-vel.x * 1.25f, -runLeanMaxDegrees, runLeanMaxDegrees);
            }
            else if (grounded)
            {
                // Delikatne oddychanie w spoczynku (Idle Breathing)
                float breath = Mathf.Sin(Time.time * idleBreathSpeed) * idleBreathAmount;
                finalScale.y *= (1f + breath);
                finalScale.x *= (1f - breath * 0.55f);
            }
            else
            {
                // Pochylenie w powietrzu podczas skoku i opadania
                targetTilt = Mathf.Clamp(-vel.x * 0.9f, -12f, 12f);
            }
        }

        _currentTiltAngle = Mathf.Lerp(_currentTiltAngle, targetTilt, 1f - Mathf.Exp(-14f * Time.deltaTime));

        float spinAngle = 0f;
        if (useProceduralPose && _flipTimer > 0f && doubleJumpFlipDuration > 0.01f)
        {
            float progress = 1f - (_flipTimer / doubleJumpFlipDuration);
            spinAngle = -_flipDirection * progress * 360f;
        }

        if (_proxyTransform != null)
        {
            _proxyTransform.localScale = new Vector3(finalScale.x, finalScale.y, 1f);
            float feetOffset = (finalScale.y - 1f) * _spriteHalfHeight;
            _proxyTransform.localPosition = new Vector3(0f, feetOffset + extraY, 0f);
            _proxyTransform.localRotation = Quaternion.Euler(0f, 0f, _currentTiltAngle + spinAngle);
        }

        UpdateBowVisual(isAiming);
    }

    private void UpdateBowVisual(bool isAiming)
    {
        if (_bowRoot == null) return;
        bool visible = showAimBowVisual && isAiming && _shooter != null;
        if (_bowRoot.gameObject.activeSelf != visible)
        {
            _bowRoot.gameObject.SetActive(visible);
        }
        if (!visible) return;

        Vector2 aimDir = _shooter.AimDirection.sqrMagnitude > 0.001f ? _shooter.AimDirection.normalized : Vector2.right;
        float angle = Mathf.Atan2(aimDir.y, aimDir.x) * Mathf.Rad2Deg;
        float charge = _shooter.CurrentChargeNormalized;

        _bowRoot.localPosition = (Vector3)(aimDir * bowOrbitRadius);
        _bowRoot.localRotation = Quaternion.Euler(0f, 0f, angle);

        // Wyginamy łęczysko mocniej w miarę naciągu łuku!
        float bowHalfH = 0.28f;
        float bendBack = 0.08f + charge * 0.09f;
        for (int i = 0; i < 7; i++)
        {
            float t = (i / 6f) * 2f - 1f; // -1 .. +1
            float x = -bendBack * (t * t) + 0.08f;
            float y = t * bowHalfH;
            _bowArcLine.SetPosition(i, new Vector3(x, y, 0f));
        }

        // Cięciwa odciąga się w tył proporcjonalnie do mocy strzału
        float pullX = -bendBack - charge * 0.24f;
        _bowStringLine.SetPosition(0, new Vector3(-bendBack + 0.08f, bowHalfH, 0f));
        _bowStringLine.SetPosition(1, new Vector3(pullX, 0f, 0f));
        _bowStringLine.SetPosition(2, new Vector3(-bendBack + 0.08f, -bowHalfH, 0f));

        if (_bowTipGlow != null)
        {
            _bowTipGlow.transform.localPosition = new Vector3(pullX + 0.34f, 0f, 0f);
            Color baseCol = (_controller != null && _controller.PlayerNumber == 1)
                ? new Color(0.55f, 0.85f, 1.0f, 1f)
                : new Color(1.0f, 0.90f, 0.45f, 1f);
            Color hdr = baseCol * (1.2f + charge * 0.8f);
            hdr.a = 0.95f;
            _bowTipGlow.color = hdr;
        }
    }

    private void SpawnAfterimageGhost()
    {
        if (_proxyRenderer == null || _proxyRenderer.sprite == null) return;

        GameObject ghost = new GameObject("DashAfterimage");
        ghost.transform.position = _proxyTransform.position;
        ghost.transform.rotation = _proxyTransform.rotation;
        ghost.transform.localScale = _proxyTransform.lossyScale;

        SpriteRenderer sr = ghost.AddComponent<SpriteRenderer>();
        sr.sprite = _proxyRenderer.sprite;
        sr.flipX = _proxyRenderer.flipX;
        sr.sharedMaterial = GameParticlesUtility.GetSharedParticleMaterial();
        sr.sortingOrder = _proxyRenderer.sortingOrder - 1;

        Color tint = (_controller != null && _controller.PlayerNumber == 1)
            ? new Color(0.42f, 0.78f, 1.25f, 0.62f)
            : new Color(1.25f, 0.96f, 0.48f, 0.62f);
        sr.color = tint;

        StartCoroutine(FadeAndDestroyGhost(ghost, sr, tint, afterimageLifetime));
    }

    private static IEnumerator FadeAndDestroyGhost(GameObject ghost, SpriteRenderer sr, Color startColor, float duration)
    {
        float t = 0f;
        while (t < duration && ghost != null && sr != null)
        {
            t += Time.deltaTime;
            Color c = startColor;
            c.a = startColor.a * (1f - Mathf.Clamp01(t / duration));
            sr.color = c;
            yield return null;
        }
        if (ghost != null) Destroy(ghost);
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

        if (kind == PlayerController.JumpKind.Double && enableDoubleJumpFlip)
        {
            _flipTimer = doubleJumpFlipDuration;
            _flipDirection = _controller != null && _controller.FacingDirection.x < 0f ? -1f : 1f;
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

        if (enableDashAfterimages)
        {
            SpawnAfterimageGhost();
        }
    }

    private void HandleDamaged()
    {
        _damageFlashTimer = damageFlashDuration;
        if (enableSquashAndStretch)
        {
            ApplyPulse(new Vector2(1.24f, 0.78f));
        }

        if (enableParticles)
        {
            GameParticlesUtility.SpawnDamageSparks(transform.position, damageFlashColor, 14);
        }
    }

    private void HandleRevived()
    {
        if (enableSquashAndStretch)
        {
            ApplyPulse(new Vector2(0.82f, 1.24f));
        }

        if (enableParticles)
        {
            GameParticlesUtility.SpawnReviveBurst(transform.position);
        }
    }

    private void SyncProxyFromSource()
    {
        if (_proxyRenderer == null || _sourceRenderer == null) return;
        _proxyRenderer.sprite = _sourceRenderer.sprite;
        _proxyRenderer.flipX = _sourceRenderer.flipX;
        _proxyRenderer.flipY = _sourceRenderer.flipY;
        _proxyRenderer.color = _sourceRenderer.color;
        _proxyRenderer.sortingLayerID = _sourceRenderer.sortingLayerID;
        _proxyRenderer.sortingOrder = _sourceRenderer.sortingOrder;
        _proxyRenderer.sharedMaterial = _sourceRenderer.sharedMaterial;
    }

    private Vector3 GetFeetWorldPos()
    {
        if (_collider != null)
        {
            return new Vector3(_collider.bounds.center.x, _collider.bounds.min.y, 0f);
        }
        return transform.position + Vector3.down * _spriteHalfHeight;
    }
}
