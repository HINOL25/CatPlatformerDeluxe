using System;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Zarządza zdrowiem (HP), staminą, nietykalnością po obrażeniach, systemem Revive (podnoszenia powalonego partnera)
/// oraz odradzaniem (respawnem) graczy przy aktywnym checkpoincie.
///
/// JAK DZIAŁA:
/// - Przy otrzymaniu obrażeń (TakeDamage) uruchamia krótki Hitstop (HitstopManager.TriggerPlayerDamage())
///   i mikro wstrząs kamery (CoopSplitScreenCamera.TriggerShake()) oraz daje klatki nietykalności.
/// - SYSTEM REVIVE (gdy enableReviveSystem == true):
///   1) Gdy HP gracza spadnie do 0 (nie z przepaści/instantKill) i żyje drugi gracz, gracz NIE ginie od razu —
///      wchodzi w stan Powalony (IsDowned = true) z limitem czasu 'reviveTimeout' (domyślnie 10s).
///   2) Powalony gracz nie może chodzić ani strzelać, a nad jego głową pojawia się pasek odliczający czas.
///   3) Ponieważ PlayerVitals implementuje IInteractable, partner może podejść i nacisnąć Interakcję (E / Enter / Y),
///      aby podnieść go z 50% HP ('reviveHealthPercent') i krótką nietykalnością!
///   4) Jeśli czas minie (<= 0s) ALBO obaj gracze znajdą się w stanie Powalony naraz, oboje wracają do checkpointu.
/// - Obrażenia z flagą ignoreInvulnerability (np. przepaść Instant Kill) omijają Revive i od razu resetują obu graczy.
///
/// JAK EDYTOWAĆ:
/// - Zmień 'Revive Timeout' (domyślnie 10s) oraz 'Revive Health Percent' (0.5 = 50% HP) w Inspektorze.
/// - Odznacz 'Enable Revive System', jeśli chcesz natychmiastowego resetu po utracie HP bez stanu Powalony.
/// </summary>
public class PlayerVitals : MonoBehaviour, IInteractable
{
    [Header("Zdrowie (Health)")]
    [Min(1f)]
    [SerializeField] private float maxHealth = 100f;

    [SerializeField] private float currentHealth = 100f;

    [Tooltip("Czas nietykalności (w sekundach) po otrzymaniu obrażeń, podniesieniu (Revive) lub odrodzeniu.")]
    [Min(0f)]
    [SerializeField] private float invulnerabilityDuration = 0.75f;

    [Header("Stamina")]
    [Min(1f)]
    [SerializeField] private float maxStamina = 100f;

    [SerializeField] private float currentStamina = 100f;

    [Tooltip("Ile staminy odnawia się na sekundę po minięciu opóźnienia regeneracji.")]
    [Min(0f)]
    [SerializeField] private float staminaRegenRate = 35f;

    [Tooltip("Ile sekund po zużyciu staminy zaczyna się jej regeneracja.")]
    [Min(0f)]
    [SerializeField] private float staminaRegenDelay = 0.45f;

    [Header("System Revive (Podnoszenie partnera)")]
    [Tooltip("Jeśli true, gracz po utracie HP wpada w stan Powalony zamiast od razu resetować poziom (o ile żyje partner).")]
    [SerializeField] private bool enableReviveSystem = true;

    [Tooltip("Czas (w sekundach), w jakim partner musi podnieść powalonego gracza przed resetem do checkpointu.")]
    [Min(1f)]
    [SerializeField] private float reviveTimeout = 10f;

    [Tooltip("Procent maksymalnego HP przywracany po podniesieniu przez partnera (0.5 = 50% HP).")]
    [Range(0.1f, 1f)]
    [SerializeField] private float reviveHealthPercent = 0.5f;

    [Tooltip("Maksymalna liczba wskrzeszeń gracza między wizytami przy Checkpoincie (domyślnie 1). Checkpoint odnawia wskrzeszenia.")]
    [Min(0)]
    [SerializeField] private int maxRevivesPerCheckpoint = 1;

    [Tooltip("Promień poziomy (w jednostkach świata), w którym system szuka najbliższego bezpiecznego pola po powaleniu w pułapce/kolcach.")]
    [Min(2f)]
    [SerializeField] private float safeRelocateSearchRadius = 9f;

    [Tooltip("Wysokość paska odliczania Revive nad głową powalonego gracza.")]
    [SerializeField] private float reviveBarHeightOffset = 0.95f;

    [Header("Hitstop i Shake po obrażeniach")]
    [SerializeField] private bool triggerHitstopOnDamage = true;
    [Min(0f)]
    [SerializeField] private float damageCameraShakeIntensity = 0.22f;
    [Min(0f)]
    [SerializeField] private float damageCameraShakeDuration = 0.16f;

    [Header("Respawn i Checkpoint")]
    [Tooltip("Aktualna pozycja odrodzenia tego gracza (domyślnie pozycja startowa; aktualizowana przez Checkpoint).")]
    [SerializeField] private Vector3 respawnPosition;

    [Tooltip("Jeśli true, ostateczna śmierć gracza automatycznie cofa WSZYSTKICH graczy do aktywnego checkpointu.")]
    [SerializeField] private bool respawnAllPlayersOnDeath = true;

    [Tooltip("Czy po odrodzeniu na checkpoincie przywrócić pełne HP i Staminę.")]
    [SerializeField] private bool restoreFullVitalsOnRespawn = true;

    [Header("Stan w trakcie gry (tylko do odczytu)")]
    [SerializeField] private bool isDowned;
    [SerializeField] private float reviveTimeRemaining;
    [SerializeField] private int remainingRevives = 1;

    [Header("Zdarzenia (Events)")]
    public UnityEvent<float, float> onHealthChanged;
    public UnityEvent<float, float> onStaminaChanged;
    public UnityEvent onDowned;
    public UnityEvent onRevived;
    public UnityEvent onDied;
    public UnityEvent onRespawned;

    /// <summary>
    /// Wewnętrzne zdarzenia C# dla komponentów wizualnych (np. PlayerJuiceVisuals).
    /// </summary>
    public event Action OnDamagedFeedback;
    public event Action OnRevivedFeedback;

    private float _invulnerableTimer;
    private float _regenDelayTimer;
    private int _lastRespawnFrame = -1;

    private Rigidbody2D _rb;
    private Collider2D _collider;
    private PlayerController _controller;
    private PlayerArrowShooter _shooter;

    private Vector3 _lastSafeGroundedPosition;
    private bool _hasSafeGroundedPosition;
    private float _safeTrackTimer;
    private readonly Collider2D[] _safeOverlapHits = new Collider2D[16];
    private readonly RaycastHit2D[] _safeRayHits = new RaycastHit2D[12];

    private Transform _reviveBarRoot;
    private SpriteRenderer _reviveBarFill;

    public float MaxHealth
    {
        get => maxHealth;
        set
        {
            maxHealth = Mathf.Max(1f, value);
            currentHealth = Mathf.Min(currentHealth, maxHealth);
            NotifyHealth();
        }
    }

    public float CurrentHealth => currentHealth;

    public float MaxStamina
    {
        get => maxStamina;
        set
        {
            maxStamina = Mathf.Max(1f, value);
            currentStamina = Mathf.Min(currentStamina, maxStamina);
            NotifyStamina();
        }
    }

    public float CurrentStamina => currentStamina;
    public float StaminaRegenRate { get => staminaRegenRate; set => staminaRegenRate = Mathf.Max(0f, value); }
    public float StaminaRegenDelay { get => staminaRegenDelay; set => staminaRegenDelay = Mathf.Max(0f, value); }
    public Vector3 RespawnPosition { get => respawnPosition; set => respawnPosition = value; }
    public bool RespawnAllPlayersOnDeath { get => respawnAllPlayersOnDeath; set => respawnAllPlayersOnDeath = value; }
    public bool IsDowned => isDowned;
    public float ReviveTimeRemaining => reviveTimeRemaining;
    public float ReviveTimeout => reviveTimeout;
    public int MaxRevivesPerCheckpoint { get => maxRevivesPerCheckpoint; set => maxRevivesPerCheckpoint = Mathf.Max(0, value); }
    public int RemainingRevives => remainingRevives;
    public bool HasRevivesRemaining => remainingRevives > 0;
    public bool GodMode { get; set; }

    /// <summary>
    /// Prawda, jeśli gracz odrodził się w bieżącej klatce (chroni przed nakładaniem odrzutu knockback po teleportacji).
    /// </summary>
    public bool JustRespawnedThisFrame => _lastRespawnFrame == Time.frameCount;

    // --- Implementacja IInteractable dla systemu Revive ---
    public string InteractionPrompt => isDowned
        ? L.Format("prompt.revive", reviveTimeRemaining)
        : string.Empty;

    public bool CanInteract(PlayerController interactor)
    {
        if (!isDowned || interactor == null || interactor == _controller)
        {
            return false;
        }

        // Powalony gracz nie może podnieść drugiego powalonego gracza.
        return !interactor.IsDowned;
    }

    public void Interact(PlayerController interactor)
    {
        if (!CanInteract(interactor)) return;
        Revive();
    }

    private void Awake()
    {
        _rb = GetComponent<Rigidbody2D>();
        _collider = GetComponent<Collider2D>();
        _controller = GetComponent<PlayerController>();
        _shooter = GetComponent<PlayerArrowShooter>();

        currentHealth = maxHealth;
        currentStamina = maxStamina;
        remainingRevives = maxRevivesPerCheckpoint;
        respawnPosition = transform.position;
        _lastSafeGroundedPosition = transform.position;
        _hasSafeGroundedPosition = true;
        isDowned = false;
        reviveTimeRemaining = 0f;

        CreateReviveBarVisual();
        UpdateReviveBarVisual();
    }

    private void Start()
    {
        NotifyHealth();
        NotifyStamina();
    }

    private void OnValidate()
    {
        maxHealth = Mathf.Max(1f, maxHealth);
        currentHealth = Mathf.Clamp(currentHealth, 0f, maxHealth);
        maxStamina = Mathf.Max(1f, maxStamina);
        currentStamina = Mathf.Clamp(currentStamina, 0f, maxStamina);
        invulnerabilityDuration = Mathf.Max(0f, invulnerabilityDuration);
        staminaRegenRate = Mathf.Max(0f, staminaRegenRate);
        staminaRegenDelay = Mathf.Max(0f, staminaRegenDelay);
        reviveTimeout = Mathf.Max(1f, reviveTimeout);
        reviveHealthPercent = Mathf.Clamp(reviveHealthPercent, 0.1f, 1f);
    }

    private void Update()
    {
        if (Time.timeScale <= 0f)
        {
            return;
        }

        // Odliczanie czasu na podniesienie (Revive) w stanie Powalony.
        if (isDowned)
        {
            reviveTimeRemaining -= Time.deltaTime;
            UpdateReviveBarVisual();

            if (reviveTimeRemaining <= 0f)
            {
                TriggerFinalDeath();
            }
            return;
        }

        if (_invulnerableTimer > 0f)
        {
            _invulnerableTimer -= Time.deltaTime;
        }

        if (_regenDelayTimer > 0f)
        {
            _regenDelayTimer -= Time.deltaTime;
        }
        else if (currentStamina < maxStamina)
        {
            currentStamina = Mathf.Min(maxStamina, currentStamina + staminaRegenRate * Time.deltaTime);
            NotifyStamina();
        }

        // Zapamiętujemy co 0.15s ostatnią bezpieczną pozycję na ziemi (poza kolcami/pułapkami) jako zapas dla relokacji przy powaleniu.
        _safeTrackTimer -= Time.deltaTime;
        if (_safeTrackTimer <= 0f)
        {
            _safeTrackTimer = 0.15f;
            if (_controller != null && _controller.IsGrounded && IsCenterSafeFromHazards(transform.position, hazardPadding: 0.35f))
            {
                _lastSafeGroundedPosition = transform.position;
                _hasSafeGroundedPosition = true;
            }
        }
    }

    public bool HasStamina(float required)
    {
        return !isDowned && currentStamina >= required;
    }

    public bool TryConsumeStamina(float amount)
    {
        if (isDowned) return false;
        if (amount <= 0f) return true;
        if (currentStamina < amount) return false;

        currentStamina = Mathf.Max(0f, currentStamina - amount);
        _regenDelayTimer = staminaRegenDelay;
        NotifyStamina();
        return true;
    }

    /// <summary>
    /// Zużywa staminę w sposób ciągły (np. podczas naciągania łuku). Zwraca true, dopóki pozostała stamina > 0.
    /// </summary>
    public bool ConsumeStaminaContinuous(float amount)
    {
        if (isDowned) return false;
        if (amount <= 0f) return currentStamina > 0f;

        _regenDelayTimer = staminaRegenDelay;
        if (currentStamina <= 0f) return false;

        currentStamina = Mathf.Max(0f, currentStamina - amount);
        NotifyStamina();
        return currentStamina > 0f;
    }

    /// <summary>
    /// Zadaje obrażenia graczowi, uruchamia Hitstop + Shake, a przy 0 HP wchodzi w stan Powalony (Revive)
    /// lub resetuje graczy do checkpointu (gdy to Instant Kill albo obaj gracze są powaleni).
    /// </summary>
    public void TakeDamage(float amount, bool ignoreInvulnerability = false)
    {
        if (amount <= 0f) return;
        if (GodMode && !ignoreInvulnerability) return;

        // Przepaść (ignoreInvulnerability) natychmiast zabija nawet powalonego gracza.
        if (isDowned && !ignoreInvulnerability)
        {
            return;
        }

        if (!ignoreInvulnerability && _invulnerableTimer > 0f)
        {
            return;
        }

        currentHealth = Mathf.Max(0f, currentHealth - amount);
        _invulnerableTimer = invulnerabilityDuration;
        NotifyHealth();
        OnDamagedFeedback?.Invoke();
        AudioManager.Play(SfxType.PlayerDamage);

        if (triggerHitstopOnDamage && !ignoreInvulnerability)
        {
            HitstopManager.TriggerPlayerDamage();
        }

        if (damageCameraShakeIntensity > 0f && damageCameraShakeDuration > 0f)
        {
            CoopSplitScreenCamera.TriggerShake(damageCameraShakeIntensity, damageCameraShakeDuration);
        }

        if (currentHealth <= 0f)
        {
            // Gracz może wejść w stan Powalony TYLKO jeśli ma pozostały ładunek wskrzeszenia (domyślnie 1 między checkpointami)
            // oraz partner jest żywy!
            bool canEnterDowned = enableReviveSystem && !ignoreInvulnerability && remainingRevives > 0 && HasOtherLivingPlayer();
            if (canEnterDowned)
            {
                EnterDownedState();
            }
            else
            {
                TriggerFinalDeath();
            }
        }
    }

    /// <summary>
    /// Podnosi powalonego gracza z określoną częścią HP (domyślnie 50%) i zużywa 1 ładunek wskrzeszenia.
    /// </summary>
    public void Revive()
    {
        if (!CoopNet.IsAuthoritative || !isDowned) return;

        isDowned = false;
        reviveTimeRemaining = 0f;
        remainingRevives = Mathf.Max(0, remainingRevives - 1);
        currentHealth = Mathf.Clamp(maxHealth * reviveHealthPercent, 1f, maxHealth);
        currentStamina = Mathf.Max(currentStamina, maxStamina * 0.5f);
        _invulnerableTimer = Mathf.Max(invulnerabilityDuration, 1.25f);

        UpdateReviveBarVisual();
        NotifyHealth();
        NotifyStamina();

        OnRevivedFeedback?.Invoke();
        AudioManager.Play(SfxType.PlayerRevive);
        CoopNet.BroadcastEvent(CoopNetEvent.Create(CoopNetEventKind.PlayerRevived, gameObject.name, remainingRevives));
        onRevived?.Invoke();
    }

    /// <summary>
    /// Odnawia ładunki wskrzeszeń do maksimum (wywoływane przez Checkpoint oraz przy resecie na Checkpoincie).
    /// </summary>
    public void RestoreRevives()
    {
        remainingRevives = maxRevivesPerCheckpoint;
    }

    public void Heal(float amount)
    {
        if (amount <= 0f) return;
        if (isDowned)
        {
            Revive();
            return;
        }

        currentHealth = Mathf.Min(maxHealth, currentHealth + amount);
        NotifyHealth();
    }

    public void SetCheckpoint(Vector3 position)
    {
        respawnPosition = position;
    }

    public void Respawn()
    {
        RespawnAt(respawnPosition);
    }

    public void RespawnAt(Vector3 targetPosition)
    {
        _lastRespawnFrame = Time.frameCount;

        isDowned = false;
        reviveTimeRemaining = 0f;
        UpdateReviveBarVisual();

        if (_shooter != null)
        {
            _shooter.CancelAimIfActive();
        }

        if (_controller != null)
        {
            _controller.ResetMovementStateOnRespawn();
        }

        transform.position = targetPosition;
        if (_rb != null)
        {
            _rb.position = targetPosition;
            _rb.linearVelocity = Vector2.zero;
            _rb.angularVelocity = 0f;
        }

        if (restoreFullVitalsOnRespawn)
        {
            currentHealth = maxHealth;
            currentStamina = maxStamina;
            remainingRevives = maxRevivesPerCheckpoint;
            _regenDelayTimer = 0f;
            NotifyHealth();
            NotifyStamina();
        }

        _lastSafeGroundedPosition = targetPosition;
        _hasSafeGroundedPosition = true;
        _invulnerableTimer = invulnerabilityDuration;
        onRespawned?.Invoke();
    }

    private void EnterDownedState()
    {
        isDowned = true;
        reviveTimeRemaining = reviveTimeout;

        if (_shooter != null) _shooter.CancelAimIfActive();
        if (_controller != null) _controller.ResetMovementStateOnRespawn();

        // Bezpieczna relokacja: jeśli gracz padł na kolcach, w pułapce lub w powietrzu nad zagrożeniem,
        // przenosimy go od razu na najbliższe bezpieczne podłoże, aby partner mógł go bezpiecznie wskrzesić!
        Vector2 originPos = transform.position;
        Vector2 safePos = FindNearestSafeRevivePosition(originPos);
        if ((safePos - originPos).sqrMagnitude > 0.04f)
        {
            GameParticlesUtility.SpawnJumpBurst(originPos, new Color(0.45f, 0.88f, 1f, 0.95f), 10);
            transform.position = new Vector3(safePos.x, safePos.y, transform.position.z);
            if (_rb != null)
            {
                _rb.position = safePos;
                _rb.linearVelocity = Vector2.zero;
                _rb.angularVelocity = 0f;
            }
            GameParticlesUtility.SpawnJumpBurst(safePos, new Color(0.35f, 1f, 0.65f, 0.95f), 14);
        }
        else if (_rb != null)
        {
            _rb.linearVelocity = new Vector2(0f, Mathf.Min(_rb.linearVelocity.y, 0f));
        }

        UpdateReviveBarVisual();
        AudioManager.Play(SfxType.PlayerDowned);
        onDowned?.Invoke();
    }

    /// <summary>
    /// Wyszukuje najbliższy bezpieczny punkt na solidnym podłożu (z dala od kolców, pułapek i ścian),
    /// na który można bezpiecznie przenieść powalonego gracza do wskrzeszenia.
    /// </summary>
    private Vector2 FindNearestSafeRevivePosition(Vector2 origin)
    {
        float halfW = _collider != null ? Mathf.Clamp(_collider.bounds.extents.x, 0.22f, 0.45f) : 0.30f;
        float halfH = _collider != null ? Mathf.Clamp(_collider.bounds.extents.y, 0.32f, 0.65f) : 0.45f;

        int groundLayer = LayerMask.NameToLayer("Ground");
        int groundMask = groundLayer >= 0 ? (1 << groundLayer) : ~0;

        // 1. Jeśli obecne miejsce jest już bezpieczne i stoi na podłożu, zostajemy tutaj.
        if (IsCenterSafeFromHazards(origin, hazardPadding: 0.42f) && HasSafeGroundDirectlyBelow(origin, halfH, groundMask))
        {
            return origin;
        }

        // 2. Skanujemy promieniowo najbliższe krawędzie/platformy w zasięgu 'safeRelocateSearchRadius'.
        bool found = false;
        Vector2 bestCenter = origin;
        float bestDistSq = float.MaxValue;

        const float stepX = 0.55f;
        int steps = Mathf.CeilToInt(safeRelocateSearchRadius / stepX);
        float[] scanHeights = { 1.4f, 3.6f };

        for (int s = 0; s <= steps; s++)
        {
            int dirCount = s == 0 ? 1 : 2;
            for (int d = 0; d < dirCount; d++)
            {
                float dx = (d == 0 ? 1f : -1f) * s * stepX;
                float probeX = origin.x + dx;

                for (int hIdx = 0; hIdx < scanHeights.Length; hIdx++)
                {
                    Vector2 rayStart = new Vector2(probeX, origin.y + scanHeights[hIdx]);
                    ContactFilter2D filter = new ContactFilter2D
                    {
                        useLayerMask = true,
                        layerMask = groundMask,
                        useTriggers = false
                    };

                    int hitCount = Physics2D.Raycast(rayStart, Vector2.down, filter, _safeRayHits, scanHeights[hIdx] + 4.5f);
                    for (int k = 0; k < hitCount; k++)
                    {
                        RaycastHit2D hit = _safeRayHits[k];
                        if (hit.collider == null || hit.normal.y < 0.65f) continue;
                        if (hit.collider.GetComponentInParent<HazardZone>() != null) continue;
                        if (hit.collider.GetComponentInParent<GroundSpikeHazard>() != null) continue;

                        Vector2 candidateCenter = new Vector2(hit.point.x, hit.point.y + halfH + 0.06f);
                        float distSq = (candidateCenter - origin).sqrMagnitude;
                        if (distSq >= bestDistSq) continue;

                        if (IsSpaceFreeOfWalls(candidateCenter, halfW, halfH, groundMask) &&
                            IsCenterSafeFromHazards(candidateCenter, hazardPadding: 0.45f))
                        {
                            bestDistSq = distSq;
                            bestCenter = candidateCenter;
                            found = true;
                        }
                    }
                }
            }
        }

        if (found)
        {
            return bestCenter;
        }

        // 3. Zapas #1: ostatnia zapamiętana bezpieczna pozycja na ziemi przed wpadnięciem w pułapkę.
        if (_hasSafeGroundedPosition && IsCenterSafeFromHazards(_lastSafeGroundedPosition, hazardPadding: 0.30f))
        {
            return _lastSafeGroundedPosition;
        }

        // 4. Zapas #2: pozycja żywego partnera (lub aktywny Checkpoint).
        PlayerVitals[] all = FindObjectsByType<PlayerVitals>(FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i] != this && !all[i].isDowned && all[i].currentHealth > 0f &&
                IsCenterSafeFromHazards(all[i].transform.position, hazardPadding: 0.25f))
            {
                return all[i].transform.position;
            }
        }

        return respawnPosition;
    }

    private bool HasSafeGroundDirectlyBelow(Vector2 center, float halfH, int groundMask)
    {
        ContactFilter2D filter = new ContactFilter2D
        {
            useLayerMask = true,
            layerMask = groundMask,
            useTriggers = false
        };
        int count = Physics2D.Raycast(center, Vector2.down, filter, _safeRayHits, halfH + 0.65f);
        for (int i = 0; i < count; i++)
        {
            Collider2D c = _safeRayHits[i].collider;
            if (c == null || c == _collider || c.transform.IsChildOf(transform)) continue;
            if (c.GetComponentInParent<HazardZone>() != null || c.GetComponentInParent<GroundSpikeHazard>() != null) continue;
            if (_safeRayHits[i].normal.y >= 0.65f) return true;
        }
        return false;
    }

    private bool IsSpaceFreeOfWalls(Vector2 center, float halfW, float halfH, int groundMask)
    {
        ContactFilter2D filter = new ContactFilter2D
        {
            useLayerMask = true,
            layerMask = groundMask,
            useTriggers = false
        };
        Vector2 boxSize = new Vector2(halfW * 1.85f, halfH * 1.80f);
        int count = Physics2D.OverlapBox(center, boxSize, 0f, filter, _safeOverlapHits);
        for (int i = 0; i < count; i++)
        {
            Collider2D c = _safeOverlapHits[i];
            if (c == null || c == _collider || c.transform.IsChildOf(transform)) continue;
            if (c.GetComponentInParent<OneWayPlatform>() != null) continue;
            if (c.GetComponentInParent<PlayerPhaseBlock>() != null) continue;
            return false;
        }
        return true;
    }

    private bool IsCenterSafeFromHazards(Vector2 center, float hazardPadding)
    {
        float halfW = _collider != null ? Mathf.Clamp(_collider.bounds.extents.x, 0.22f, 0.45f) : 0.30f;
        float halfH = _collider != null ? Mathf.Clamp(_collider.bounds.extents.y, 0.32f, 0.65f) : 0.45f;
        Vector2 checkSize = new Vector2(halfW * 2f + hazardPadding * 2f, halfH * 2f + hazardPadding * 1.5f);

        ContactFilter2D filter = new ContactFilter2D
        {
            useLayerMask = false,
            useTriggers = true
        };
        int count = Physics2D.OverlapBox(center, checkSize, 0f, filter, _safeOverlapHits);
        for (int i = 0; i < count; i++)
        {
            Collider2D c = _safeOverlapHits[i];
            if (c == null || c == _collider || c.transform.IsChildOf(transform)) continue;
            if (c.GetComponentInParent<HazardZone>() != null) return false;
            if (c.GetComponentInParent<GroundSpikeHazard>() != null) return false;
            if (c.GetComponentInParent<BossProjectile>() != null) return false;
        }
        return true;
    }

    private void TriggerFinalDeath()
    {
        isDowned = false;
        reviveTimeRemaining = 0f;
        UpdateReviveBarVisual();

        onDied?.Invoke();

        if (respawnAllPlayersOnDeath)
        {
            Checkpoint.RespawnAllPlayersToActiveCheckpoint();
        }
        else
        {
            Respawn();
        }
    }

    private bool HasOtherLivingPlayer()
    {
        PlayerVitals[] all = FindObjectsByType<PlayerVitals>(FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i] != this && all[i].gameObject.activeInHierarchy && !all[i].isDowned && all[i].currentHealth > 0f)
            {
                return true;
            }
        }
        return false;
    }

    private void CreateReviveBarVisual()
    {
        GameObject root = new GameObject("ReviveTimerBar");
        root.transform.SetParent(transform, false);
        _reviveBarRoot = root.transform;
        _reviveBarRoot.localPosition = new Vector3(0f, reviveBarHeightOffset, 0f);

        Sprite sq = ProceduralSpriteUtility.GetSquareSprite();

        GameObject bg = new GameObject("BG");
        bg.transform.SetParent(_reviveBarRoot, false);
        SpriteRenderer bgSr = bg.AddComponent<SpriteRenderer>();
        bgSr.sprite = sq;
        bgSr.color = new Color(0.08f, 0.08f, 0.12f, 0.9f);
        bgSr.sortingOrder = 24;
        bg.transform.localScale = new Vector3(1.1f, 0.16f, 1f);

        GameObject fill = new GameObject("Fill");
        fill.transform.SetParent(_reviveBarRoot, false);
        _reviveBarFill = fill.AddComponent<SpriteRenderer>();
        _reviveBarFill.sprite = sq;
        _reviveBarFill.color = new Color(0.35f, 1f, 0.55f, 1f);
        _reviveBarFill.sortingOrder = 25;
    }

    private void UpdateReviveBarVisual()
    {
        if (_reviveBarRoot == null || _reviveBarFill == null) return;

        _reviveBarRoot.gameObject.SetActive(isDowned);
        if (!isDowned) return;

        float pct = reviveTimeout > 0f ? Mathf.Clamp01(reviveTimeRemaining / reviveTimeout) : 0f;
        const float fullWidth = 1.02f;
        float w = fullWidth * pct;

        _reviveBarFill.transform.localScale = new Vector3(w, 0.10f, 1f);
        _reviveBarFill.transform.localPosition = new Vector3(-(fullWidth - w) * 0.5f, 0f, 0f);
        _reviveBarFill.color = Color.Lerp(new Color(1f, 0.25f, 0.2f, 1f), new Color(0.35f, 1f, 0.55f, 1f), pct);
    }

    private void NotifyHealth()
    {
        onHealthChanged?.Invoke(currentHealth, maxHealth);
    }

    private void NotifyStamina()
    {
        onStaminaChanged?.Invoke(currentStamina, maxStamina);
    }
}
