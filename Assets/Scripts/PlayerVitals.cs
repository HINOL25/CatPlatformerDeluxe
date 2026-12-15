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
    private PlayerController _controller;
    private PlayerArrowShooter _shooter;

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
    public bool GodMode { get; set; }

    /// <summary>
    /// Prawda, jeśli gracz odrodził się w bieżącej klatce (chroni przed nakładaniem odrzutu knockback po teleportacji).
    /// </summary>
    public bool JustRespawnedThisFrame => _lastRespawnFrame == Time.frameCount;

    // --- Implementacja IInteractable dla systemu Revive ---
    public string InteractionPrompt => isDowned
        ? $"Revive ({reviveTimeRemaining:0.0}s)"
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
        _controller = GetComponent<PlayerController>();
        _shooter = GetComponent<PlayerArrowShooter>();

        currentHealth = maxHealth;
        currentStamina = maxStamina;
        respawnPosition = transform.position;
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
            bool canEnterDowned = enableReviveSystem && !ignoreInvulnerability && HasOtherLivingPlayer();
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
    /// Podnosi powalonego gracza z określoną częścią HP (domyślnie 50%).
    /// </summary>
    public void Revive()
    {
        if (!isDowned) return;

        isDowned = false;
        reviveTimeRemaining = 0f;
        currentHealth = Mathf.Clamp(maxHealth * reviveHealthPercent, 1f, maxHealth);
        currentStamina = Mathf.Max(currentStamina, maxStamina * 0.5f);
        _invulnerableTimer = Mathf.Max(invulnerabilityDuration, 1.0f);

        UpdateReviveBarVisual();
        NotifyHealth();
        NotifyStamina();

        OnRevivedFeedback?.Invoke();
        AudioManager.Play(SfxType.PlayerRevive);
        onRevived?.Invoke();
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
            _regenDelayTimer = 0f;
            NotifyHealth();
            NotifyStamina();
        }

        _invulnerableTimer = invulnerabilityDuration;
        onRespawned?.Invoke();
    }

    private void EnterDownedState()
    {
        isDowned = true;
        reviveTimeRemaining = reviveTimeout;

        if (_shooter != null) _shooter.CancelAimIfActive();
        if (_controller != null) _controller.ResetMovementStateOnRespawn();

        if (_rb != null)
        {
            _rb.linearVelocity = new Vector2(0f, Mathf.Min(_rb.linearVelocity.y, 0f));
        }

        UpdateReviveBarVisual();
        AudioManager.Play(SfxType.PlayerDowned);
        onDowned?.Invoke();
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
