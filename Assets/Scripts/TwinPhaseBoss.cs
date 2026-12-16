using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Boss Polarności: Chimera Zmierzchu (Twin-Phase Chimera — Opcja C).
/// Inspiracja Fireboy & Watergirl + Hollow Knight: boss naprzemiennie przełącza tarczę między kolorem
/// KURO (P1 — Ciemna/Błękitna) oraz SHIRO (P2 — Jasna/Złota).
///
/// JAK DZIAŁA:
/// - Całe ciało bossa (bez osobnego czułego punktu) przyjmuje strzały, ale TYLKO gracz pasujący do aktualnej
///   polarności tarczy zadaje obrażenia! Strzały drugiego gracza odbijają się od tarczy (0 dmg + iskry + dźwięk).
/// - W tym czasie gracz, który chwilowo NIE może atakować, jest głównym celem kolców wyrastających z ziemi
///   (GroundSpikeHazard z nieinwazyjną sygnalizacją: szczelina + cząsteczki kurzu/iskier + drżący czubek).
/// - Co 'polarityShiftInterval' sekund boss zmienia polarność (Kuro <-> Shiro) z błyskiem i falą cząsteczek,
///   płynnie wymuszając zamianę ról (atakujący <-> unikający) między kotami!
/// - Poniżej 50% HP wchodzi w Fazę 2 (Enrage): szybsze zmiany polarności, sekwencyjne fale kolców przez całą podłogę
///   oraz powolne kule energii (BossProjectile), aby nie dało się stać nieruchomo na górnych platformach fazowych.
/// - Walka startuje automatycznie po wejściu obu graczy w przypisaną 'arenaLockZone' (zamyka 'entranceGate',
///   pokazuje BossHealthBarUI i włącza muzykę bossa). Jeśli gracze zginą i wrócą na checkpoint, boss resetuje się czysto!
///
/// JAK EDYTOWAĆ:
/// - Dopasuj granice areny w sekcji 'Granice Areny' ('arenaFloorY', 'arenaMinX', 'arenaMaxX', 'hoverHeightAboveFloor') —
///   po zaznaczeniu bossa w Scene View zobaczysz fioletowy prostokąt Gizmo z poziomem podłogi dla kolców!
/// - Możesz zmieniać HP ('maxHealth'), czas zmiany tarczy ('phase1ShiftInterval' / 'phase2ShiftInterval'),
///   czas ostrzeżenia kolców ('spikeTelegraphDuration') oraz szybkość ataków bezpośrednio w Inspektorze.
/// - Podepnij nagrodę (np. aktywację AbilityShrine lub otwarcie drzwi wyjściowych) pod zdarzenie 'On Boss Defeated'.
/// </summary>
[RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
public class TwinPhaseBoss : MonoBehaviour, IDamageable
{
    public enum BossPolarity
    {
        Kuro_Player1 = 1,
        Shiro_Player2 = 2
    }

    [Header("Tożsamość i Zdrowie")]
    [SerializeField] private string bossDisplayName = "TWIN-PHASE CHIMERA";
    [Min(50f)]
    [SerializeField] private float maxHealth = 500f;
    [SerializeField] private float currentHealth = 500f;
    [Range(0.2f, 0.8f)]
    [SerializeField] private float phase2Threshold = 0.5f;

    [Header("Tarcza Polarności (Kuro = P1 / Shiro = P2)")]
    [SerializeField] private BossPolarity activePolarity = BossPolarity.Kuro_Player1;
    [Min(2f)]
    [SerializeField] private float phase1ShiftInterval = 8.5f;
    [Min(2f)]
    [SerializeField] private float phase2ShiftInterval = 6.0f;

    [SerializeField] private Color kuroShieldColor = new Color(0.24f, 0.52f, 1.0f, 1f);
    [SerializeField] private Color shiroShieldColor = new Color(1.0f, 0.86f, 0.36f, 1f);
    [SerializeField] private Color damageFlashColor = new Color(1f, 0.25f, 0.28f, 1f);

    [Header("Granice Areny i Start Walki")]
    [Tooltip("CameraLockZone obejmująca arenę — walka startuje, gdy obaj gracze wejdą do tej strefy.")]
    [SerializeField] private CameraLockZone arenaLockZone;

    [Tooltip("Opcjonalna brama wejściowa (VerticalDoor), która zamyka się na czas walki i otwiera po zwycięstwie/resecie.")]
    [SerializeField] private VerticalDoor entranceGate;

    [Tooltip("Współrzędna Y górnej powierzchni podłogi areny (tu wyrastają kolce GroundSpikeHazard).")]
    [SerializeField] private float arenaFloorY = -3.64f;
    [SerializeField] private float arenaMinX = -35.8f;
    [SerializeField] private float arenaMaxX = -19.2f;
    [SerializeField] private float hoverHeightAboveFloor = 3.2f;

    [Header("Ruch Bossa")]
    [Min(0.5f)]
    [SerializeField] private float moveSpeedPhase1 = 3.2f;
    [Min(0.5f)]
    [SerializeField] private float moveSpeedPhase2 = 4.8f;
    [SerializeField] private float hoverBobAmplitude = 0.35f;
    [SerializeField] private float hoverBobSpeed = 2.6f;

    [Header("Atak 1: Kolce z ziemi (Ground Spikes)")]
    [Min(0.4f)]
    [SerializeField] private float spikeTelegraphDuration = 0.95f;
    [Min(0.2f)]
    [SerializeField] private float spikeHoldDuration = 0.85f;
    [Min(0.8f)]
    [SerializeField] private float spikeHeight = 1.75f;
    [Min(5f)]
    [SerializeField] private float spikeDamage = 25f;
    [Min(1f)]
    [SerializeField] private float attackIntervalPhase1 = 2.6f;
    [Min(0.8f)]
    [SerializeField] private float attackIntervalPhase2 = 1.85f;

    [Header("Atak 2: Kule Energii (presja na górnych platformach)")]
    [Min(1f)]
    [SerializeField] private float orbSpeedPhase1 = 5.5f;
    [Min(1f)]
    [SerializeField] private float orbSpeedPhase2 = 7.2f;
    [Min(5f)]
    [SerializeField] private float orbDamage = 20f;

    [Header("Obrażenia kontaktowe")]
    [Min(0f)]
    [SerializeField] private float contactDamage = 20f;

    [Header("Stan w trakcie gry (tylko do odczytu)")]
    [SerializeField] private bool encounterActive;
    [SerializeField] private bool isPhase2;
    [SerializeField] private bool isDefeated;

    [Header("Zdarzenia (Events)")]
    public UnityEvent onEncounterStarted;
    public UnityEvent<BossPolarity> onPolarityChanged;
    public UnityEvent onPhase2Entered;
    public UnityEvent onBossDefeated;

    private Rigidbody2D _rb;
    private Collider2D _collider;
    private SpriteRenderer _spriteRenderer;
    private SpriteRenderer _auraRingRenderer;

    private Vector3 _spawnPosition;
    private Vector2 _moveTarget;
    private float _repositionTimer;
    private float _shiftTimer;
    private float _attackTimer;
    private int _attackCycleCounter;

    private float _damageFlashTimer;
    private float _blockFlashTimer;
    private float _shiftFlashTimer;
    private float _lastContactTime = -99f;
    private Color _baseBodyColor = Color.white;

    private Coroutine _waveCoroutine;
    private readonly List<GameObject> _spawnedHazards = new List<GameObject>();
    private PlayerController _player1;
    private PlayerController _player2;

    public bool IsEncounterActive => encounterActive;
    public bool IsDefeated => isDefeated;
    public BossPolarity ActivePolarity => activePolarity;
    public VerticalDoor EntranceGate => entranceGate;

    /// <summary>
    /// Przywraca stan pokonanego bossa przy wczytywaniu zapisu JSON (bez ponownego zrzucania monet i bez efektów śmierci).
    /// </summary>
    public void MarkDefeatedFromSave()
    {
        isDefeated = true;
        encounterActive = false;
        ClearSpawnedHazards();
        BossHealthBarUI.Hide();
        if (entranceGate != null) entranceGate.SetStateImmediate(true);
        onBossDefeated?.Invoke();
        if (_collider != null) _collider.enabled = false;
        gameObject.SetActive(false);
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

        if (_collider != null) _collider.isTrigger = true;
        if (_spriteRenderer != null) _baseBodyColor = _spriteRenderer.color;

        _spawnPosition = transform.position;
        currentHealth = maxHealth;

        CreatePolarityAuraVisual();
        ResolvePlayers();
        SyncPolarityVisuals();
    }

    private void Start()
    {
        // Przed rozpoczęciem walki brama wejściowa jest otwarta, żeby gracze mogli wejść na arenę.
        if (entranceGate != null)
        {
            entranceGate.Open();
        }
    }

    private void OnEnable()
    {
        // Subskrybujemy zbiorczy event Checkpointu — wywoływany PO przeniesieniu obu graczy na checkpoint!
        Checkpoint.OnAllPlayersRespawnedAtCheckpoint += HandleAllPlayersRespawned;
    }

    private void OnDisable()
    {
        Checkpoint.OnAllPlayersRespawnedAtCheckpoint -= HandleAllPlayersRespawned;
    }

    private void Update()
    {
        if (Time.timeScale <= 0f || isDefeated) return;

        if (_player1 == null || _player2 == null) ResolvePlayers();

        if (!encounterActive)
        {
            // Sprawdzamy, czy gracze weszli do strefy areny bossa.
            int totalPlayers = (_player1 != null ? 1 : 0) + (_player2 != null ? 1 : 0);
            if (arenaLockZone != null && arenaLockZone.ShouldLock(totalPlayers))
            {
                StartEncounter();
            }
            else
            {
                // Spokojne unoszenie przed rozpoczęciem walki.
                float idleBob = Mathf.Sin(Time.time * 2.0f) * 0.22f;
                transform.position = _spawnPosition + new Vector3(0f, idleBob, 0f);
                UpdateAuraVisual(Time.deltaTime);
            }
            return;
        }

        // --- Aktywna walka z Bossem ---
        // Zabezpieczenie: jeśli obaj gracze znaleźli się poza areną (np. teleport / reset), natychmiast resetujemy walkę.
        bool p1In = _player1 != null && IsInsideArenaBounds(_player1.transform.position);
        bool p2In = _player2 != null && IsInsideArenaBounds(_player2.transform.position);
        if (!p1In && !p2In)
        {
            ResetEncounter();
            return;
        }

        float dt = Time.deltaTime;
        UpdateMovement(dt);
        UpdateAuraVisual(dt);

        // Odliczanie zmiany polarności (Kuro <-> Shiro)
        _shiftTimer -= dt;
        if (_shiftTimer <= 0f)
        {
            TogglePolarity();
        }

        // Odliczanie kolejnego ataku (kolce / fala kolców / kule energii)
        _attackTimer -= dt;
        if (_attackTimer <= 0f)
        {
            ExecuteNextAttackPattern();
            _attackTimer = isPhase2 ? attackIntervalPhase2 : attackIntervalPhase1;
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        TryContactDamage(other);
    }

    private void OnTriggerStay2D(Collider2D other)
    {
        TryContactDamage(other);
    }

    // -------------------------------------------------------------------------
    // Cykl życia walki (Start / Reset / Śmierć)
    // -------------------------------------------------------------------------

    private string ResolveBossDisplayName()
    {
        if (!string.IsNullOrEmpty(bossDisplayName) && bossDisplayName != "TWIN-PHASE CHIMERA")
        {
            return bossDisplayName;
        }
        return L.Get("boss.chimera_name");
    }

    public void StartEncounter()
    {
        if (encounterActive || isDefeated) return;

        encounterActive = true;
        isPhase2 = false;
        currentHealth = maxHealth;
        _attackCycleCounter = 0;
        _shiftTimer = phase1ShiftInterval;
        _attackTimer = 1.4f;
        _repositionTimer = 0f;
        PickNewMoveTarget();

        if (entranceGate != null)
        {
            entranceGate.Close();
        }

        BossHealthBarUI.Show(ResolveBossDisplayName(), currentHealth, maxHealth);
        SyncPolarityVisuals();
        AudioManager.PlayBossMusic();
        CoopSplitScreenCamera.TriggerShake(0.28f, 0.25f);
        onEncounterStarted?.Invoke();
    }

    /// <summary>
    /// Resetuje walkę do stanu początkowego, gdy obaj gracze zginą i odrodzą się przy checkpoincie poza areną.
    /// </summary>
    public void ResetEncounter()
    {
        if (isDefeated) return;

        encounterActive = false;
        isPhase2 = false;
        currentHealth = maxHealth;
        activePolarity = BossPolarity.Kuro_Player1;
        transform.position = _spawnPosition;

        if (_waveCoroutine != null)
        {
            StopCoroutine(_waveCoroutine);
            _waveCoroutine = null;
        }

        ClearSpawnedHazards();
        BossHealthBarUI.Hide();
        SyncPolarityVisuals();

        if (entranceGate != null)
        {
            entranceGate.Open();
        }

        AudioManager.PlayExplorationMusic();
    }

    private void HandleAllPlayersRespawned()
    {
        if (isDefeated) return;
        if (encounterActive)
        {
            ResetEncounter();
        }
    }

    private bool IsInsideArenaBounds(Vector3 pos)
    {
        return pos.x >= arenaMinX - 1.5f && pos.x <= arenaMaxX + 1.5f && pos.y >= arenaFloorY - 1.5f && pos.y <= arenaFloorY + 9.5f;
    }

    // -------------------------------------------------------------------------
    // Obrażenia i Tarcza Polarności (Kuro vs Shiro)
    // -------------------------------------------------------------------------

    public HitResult TakeHit(float damage, Vector2 hitPoint, Vector2 attackDirection, GameObject attacker = null)
    {
        if (isDefeated || damage <= 0f) return HitResult.Ignored;

        // Boss NIE aktywuje się od strzałów zza drzwi — czeka, aż OBAJ gracze wejdą na arenę!
        if (!encounterActive)
        {
            return HitResult.Blocked;
        }

        // Sprawdzamy, który gracz wystrzelił strzałę!
        int attackerPlayerNumber = 0;
        if (attacker != null)
        {
            ArrowProjectile arrow = attacker.GetComponent<ArrowProjectile>();
            if (arrow != null && arrow.OwnerPlayer != null)
            {
                attackerPlayerNumber = arrow.OwnerPlayer.PlayerNumber;
            }
        }

        bool matchesPolarity = attackerPlayerNumber == (int)activePolarity;
        if (!matchesPolarity)
        {
            // Tarcza blokuje strzały niewłaściwego kota!
            _blockFlashTimer = 0.22f;
            HitstopManager.Trigger(0.03f);
            GameParticlesUtility.SpawnDamageSparks(hitPoint, GetActivePolarityColor(), 10);
            AudioManager.Play(SfxType.ShieldBlock);
            return HitResult.Blocked;
        }

        // Trafienie przez właściwego kota -> pełne obrażenia!
        currentHealth = Mathf.Max(0f, currentHealth - damage);
        _damageFlashTimer = 0.16f;
        HitstopManager.TriggerEnemyHit();
        GameParticlesUtility.SpawnDamageSparks(hitPoint, damageFlashColor, 16);
        BossHealthBarUI.UpdateHealth(currentHealth, maxHealth);

        if (!isPhase2 && currentHealth > 0f && (currentHealth / maxHealth) <= phase2Threshold)
        {
            EnterPhase2();
        }

        if (currentHealth <= 0f)
        {
            AudioManager.Play(SfxType.EnemyDie);
            DefeatBoss();
            return HitResult.Killed;
        }

        AudioManager.Play(SfxType.EnemyHit);
        return HitResult.Damaged;
    }

    private void EnterPhase2()
    {
        isPhase2 = true;
        _shiftTimer = Mathf.Min(_shiftTimer, 1.5f);
        CoopSplitScreenCamera.TriggerShake(0.35f, 0.35f);
        GameParticlesUtility.SpawnBurst(
            transform.position, new Color(1f, 0.45f, 0.85f, 1f),
            count: 28, minSpeed: 3f, maxSpeed: 8f, minSize: 0.14f, maxSize: 0.28f,
            lifetime: 0.6f, gravity: 0.2f, directionAngle: 0f, arcSpread: 360f, sortingOrder: 14);
        AudioManager.Play(SfxType.AbilityUnlock, 0.85f, 0f);
        onPhase2Entered?.Invoke();
    }

    private void DefeatBoss()
    {
        if (!CoopNet.IsAuthoritative) return;
        isDefeated = true;
        encounterActive = false;

        if (_waveCoroutine != null)
        {
            StopCoroutine(_waveCoroutine);
            _waveCoroutine = null;
        }

        ClearSpawnedHazards();
        BossHealthBarUI.Hide();
        CoopSplitScreenCamera.TriggerShake(0.45f, 0.45f);

        GameParticlesUtility.SpawnBurst(
            transform.position, GetActivePolarityColor(),
            count: 42, minSpeed: 3.5f, maxSpeed: 9.5f, minSize: 0.16f, maxSize: 0.32f,
            lifetime: 0.85f, gravity: 0.6f, directionAngle: 0f, arcSpread: 360f, sortingOrder: 15);

        if (entranceGate != null)
        {
            entranceGate.Open();
        }

        // Nagroda za pierwsze pokonanie bossa: fontanna 10 WispCoinów + baner + auto-zapis!
        CoinPickup.SpawnDroppedCoins(transform.position, 10);
        GameBannerUI.ShowBanner(L.Format("boss.defeated_title", ResolveBossDisplayName()), L.Get("boss.defeated_sub"), new Color(1f, 0.78f, 0.30f, 1f), 3.4f);

        AudioManager.PlayExplorationMusic();
        onBossDefeated?.Invoke();

        if (_collider != null) _collider.enabled = false;
        gameObject.SetActive(false);

        CoopNet.BroadcastEvent(CoopNetEvent.Create(CoopNetEventKind.BossDefeated, SaveGameManager.GetPersistentId(transform)));
        SaveGameManager.NotifyBossDefeated(this);
    }

    // -------------------------------------------------------------------------
    // Ruch, Zmiana Polarności i Wzorce Ataków
    // -------------------------------------------------------------------------

    private void UpdateMovement(float dt)
    {
        _repositionTimer -= dt;
        float speed = isPhase2 ? moveSpeedPhase2 : moveSpeedPhase1;
        Vector2 current = transform.position;
        Vector2 toTarget = _moveTarget - current;

        if (toTarget.magnitude <= 0.25f || _repositionTimer <= 0f)
        {
            PickNewMoveTarget();
        }

        Vector2 next = Vector2.MoveTowards(current, _moveTarget, speed * dt);
        float bob = Mathf.Sin(Time.time * hoverBobSpeed) * hoverBobAmplitude * dt * 3f;
        transform.position = new Vector3(next.x, next.y + bob, 0f);

        if (_spriteRenderer != null && Mathf.Abs(toTarget.x) > 0.2f)
        {
            _spriteRenderer.flipX = toTarget.x < 0f;
        }
    }

    private void PickNewMoveTarget()
    {
        float margin = 2.4f;
        float x = Random.Range(arenaMinX + margin, arenaMaxX - margin);
        float y = arenaFloorY + hoverHeightAboveFloor + Random.Range(-0.55f, 0.95f);
        _moveTarget = new Vector2(x, y);
        _repositionTimer = isPhase2 ? 2.4f : 3.4f;
    }

    private void TogglePolarity()
    {
        activePolarity = activePolarity == BossPolarity.Kuro_Player1
            ? BossPolarity.Shiro_Player2
            : BossPolarity.Kuro_Player1;

        _shiftTimer = isPhase2 ? phase2ShiftInterval : phase1ShiftInterval;
        _shiftFlashTimer = 0.45f;

        Color newCol = GetActivePolarityColor();
        GameParticlesUtility.SpawnBurst(
            transform.position, newCol,
            count: 20, minSpeed: 2.5f, maxSpeed: 6.5f, minSize: 0.12f, maxSize: 0.24f,
            lifetime: 0.45f, gravity: 0f, directionAngle: 0f, arcSpread: 360f, sortingOrder: 13);
        AudioManager.Play(SfxType.TriggerActivate);

        SyncPolarityVisuals();
        onPolarityChanged?.Invoke(activePolarity);
    }

    private void ExecuteNextAttackPattern()
    {
        _attackCycleCounter++;
        Color accent = GetActivePolarityColor();

        // Wyznaczamy gracza, który aktualnie NIE może atakować (główny cel unikania!) oraz atakującego.
        PlayerController nonAttacker = activePolarity == BossPolarity.Kuro_Player1 ? _player2 : _player1;
        PlayerController attacker = activePolarity == BossPolarity.Kuro_Player1 ? _player1 : _player2;

        if (isPhase2 && _attackCycleCounter % 3 == 0)
        {
            // FAZA 2: Fala kolców przelatująca przez całą podłogę areny!
            if (_waveCoroutine != null) StopCoroutine(_waveCoroutine);
            _waveCoroutine = StartCoroutine(SpawnSpikeWaveCoroutine(accent));
            return;
        }

        // Atak główny: 2 kolce pod graczem unikającym (który nie może teraz zadawać obrażeń) + 1 kolec pomocniczy!
        if (nonAttacker != null && !nonAttacker.IsDowned)
        {
            float targetX = Mathf.Clamp(nonAttacker.transform.position.x, arenaMinX + 0.8f, arenaMaxX - 0.8f);
            SpawnFloorSpikeAt(targetX, accent);

            // Lekkie wyprzedzenie w kierunku biegu gracza unikającego (zmusza do skoku lub wejścia na platformę!).
            float leadOffset = Mathf.Clamp(nonAttacker.CurrentVelocity.x * 0.45f, -2.2f, 2.2f);
            if (Mathf.Abs(leadOffset) < 0.8f) leadOffset = (Random.value > 0.5f ? 1.5f : -1.5f);
            float secondX = Mathf.Clamp(targetX + leadOffset, arenaMinX + 0.8f, arenaMaxX - 0.8f);
            SpawnFloorSpikeAt(secondX, accent);
        }

        // W Fazie 2 (albo co drugi atak w Fazie 1) dorzucamy kule energii, żeby nie można było stać nieruchomo na górnych półkach!
        if (isPhase2 || _attackCycleCounter % 2 == 0)
        {
            FirePolarityOrbs(nonAttacker, attacker, accent);
        }
        else if (attacker != null && !attacker.IsDowned)
        {
            // Pojedynczy losowy kolec dla urozmaicenia przestrzeni podłogi
            float extraX = Mathf.Clamp(attacker.transform.position.x + Random.Range(-2.5f, 2.5f), arenaMinX + 0.8f, arenaMaxX - 0.8f);
            SpawnFloorSpikeAt(extraX, accent);
        }
    }

    private IEnumerator SpawnSpikeWaveCoroutine(Color accent)
    {
        bool leftToRight = Random.value > 0.5f;
        int spikeCount = 9;
        float startX = leftToRight ? arenaMinX + 1.0f : arenaMaxX - 1.0f;
        float endX = leftToRight ? arenaMaxX - 1.0f : arenaMinX + 1.0f;

        for (int i = 0; i < spikeCount; i++)
        {
            if (!encounterActive || isDefeated) yield break;
            float t = spikeCount > 1 ? (float)i / (spikeCount - 1) : 0.5f;
            float x = Mathf.Lerp(startX, endX, t);
            SpawnFloorSpikeAt(x, accent, telegraphOverride: spikeTelegraphDuration * 0.85f);
            yield return new WaitForSeconds(0.16f);
        }

        _waveCoroutine = null;
    }

    private void SpawnFloorSpikeAt(float x, Color accent, float telegraphOverride = -1f)
    {
        float telegraph = telegraphOverride > 0f ? telegraphOverride : spikeTelegraphDuration;
        GroundSpikeHazard spike = GroundSpikeHazard.Spawn(
            new Vector3(x, arenaFloorY, 0f),
            accent,
            telegraph,
            spikeHoldDuration,
            spikeDamage,
            spikeHeight);

        if (spike != null)
        {
            _spawnedHazards.Add(spike.gameObject);
        }
    }

    private void FirePolarityOrbs(PlayerController primaryTarget, PlayerController secondaryTarget, Color accent)
    {
        float speed = isPhase2 ? orbSpeedPhase2 : orbSpeedPhase1;
        int orbCount = isPhase2 ? 3 : 2;

        PlayerController aimTarget = (primaryTarget != null && !primaryTarget.IsDowned) ? primaryTarget : secondaryTarget;
        Vector2 baseDir = aimTarget != null
            ? ((Vector2)aimTarget.transform.position - (Vector2)transform.position).normalized
            : Vector2.down;

        float baseAngle = Mathf.Atan2(baseDir.y, baseDir.x) * Mathf.Rad2Deg;
        float spread = isPhase2 ? 24f : 18f;

        for (int i = 0; i < orbCount; i++)
        {
            float offset = (i - (orbCount - 1) * 0.5f) * spread;
            float rad = (baseAngle + offset) * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            BossProjectile orb = BossProjectile.Spawn(transform.position, dir, speed, orbDamage, accent);
            if (orb != null) _spawnedHazards.Add(orb.gameObject);
        }

        AudioManager.Play(SfxType.BowRelease, 0.7f, 0.1f);
    }

    private void TryContactDamage(Collider2D other)
    {
        if (!encounterActive || isDefeated || contactDamage <= 0f || other == null) return;
        if (Time.time - _lastContactTime < 0.65f) return;

        PlayerVitals vitals = other.GetComponentInParent<PlayerVitals>();
        if (vitals == null || vitals.IsDowned) return;

        _lastContactTime = Time.time;
        vitals.TakeDamage(contactDamage);
    }

    private void ClearSpawnedHazards()
    {
        for (int i = _spawnedHazards.Count - 1; i >= 0; i--)
        {
            if (_spawnedHazards[i] != null) Destroy(_spawnedHazards[i]);
        }
        _spawnedHazards.Clear();
    }

    // -------------------------------------------------------------------------
    // Wizualizacja Aury Tarczy Polarności
    // -------------------------------------------------------------------------

    private void CreatePolarityAuraVisual()
    {
        GameObject auraObj = new GameObject("PolarityShieldAura");
        auraObj.transform.SetParent(transform, false);
        auraObj.transform.localScale = new Vector3(1.55f, 1.55f, 1f);
        _auraRingRenderer = auraObj.AddComponent<SpriteRenderer>();
        _auraRingRenderer.sprite = CreateRingSprite();
        // Unlit HDR ponad DarknessMask (35), dzięki czemu kolor tarczy Kuro/Shiro świeci wyraźnie w mrocznej arenie!
        _auraRingRenderer.sharedMaterial = GameParticlesUtility.GetSharedParticleMaterial();
        _auraRingRenderer.sortingOrder = 39;
    }

    private void SyncPolarityVisuals()
    {
        Color col = GetActivePolarityColor();
        if (_auraRingRenderer != null)
        {
            Color hdr = col * 1.55f;
            hdr.a = 0.92f;
            _auraRingRenderer.color = hdr;
        }

        // Dynamicznie barwimy światło Point Light 2D na Bossie (błękit dla Kuro, złoto dla Shiro)!
        Light2D bossLight = GetComponentInChildren<Light2D>();
        if (bossLight != null)
        {
            bossLight.color = col;
        }

        if (encounterActive)
        {
            StartCoroutine(SpawnPolarityShockwaveRoutine(col));
            string label = activePolarity == BossPolarity.Kuro_Player1
                ? L.Get("boss.polarity_kuro")
                : L.Get("boss.polarity_shiro");
            Color badgeCol = activePolarity == BossPolarity.Kuro_Player1
                ? new Color(0.16f, 0.34f, 0.72f, 0.95f)
                : new Color(0.76f, 0.60f, 0.14f, 0.95f);
            BossHealthBarUI.UpdatePolarityLabel(label, badgeCol);
        }
    }

    private IEnumerator SpawnPolarityShockwaveRoutine(Color col)
    {
        GameObject wave = new GameObject("PolarityShockwave");
        wave.transform.position = transform.position;
        SpriteRenderer sr = wave.AddComponent<SpriteRenderer>();
        sr.sprite = CreateRingSprite();
        sr.sharedMaterial = GameParticlesUtility.GetSharedParticleMaterial();
        sr.sortingOrder = 41;

        float elapsed = 0f;
        const float duration = 0.42f;
        while (elapsed < duration && wave != null)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float scale = Mathf.Lerp(1.2f, 6.2f, 1f - (1f - t) * (1f - t));
            wave.transform.localScale = new Vector3(scale, scale, 1f);
            Color c = col * 1.75f;
            c.a = (1f - t) * 0.85f;
            sr.color = c;
            yield return null;
        }

        if (wave != null) Destroy(wave);
    }

    private void UpdateAuraVisual(float dt)
    {
        if (_damageFlashTimer > 0f) _damageFlashTimer = Mathf.Max(0f, _damageFlashTimer - dt);
        if (_blockFlashTimer > 0f) _blockFlashTimer = Mathf.Max(0f, _blockFlashTimer - dt);
        if (_shiftFlashTimer > 0f) _shiftFlashTimer = Mathf.Max(0f, _shiftFlashTimer - dt);

        Color polarityCol = GetActivePolarityColor();

        if (_spriteRenderer != null)
        {
            Color target = Color.Lerp(_baseBodyColor, polarityCol, 0.28f);
            if (_damageFlashTimer > 0f) target = Color.Lerp(target, damageFlashColor, _damageFlashTimer / 0.16f);
            else if (_shiftFlashTimer > 0f) target = Color.Lerp(target, Color.white, _shiftFlashTimer / 0.45f);
            _spriteRenderer.color = target;
        }

        if (_auraRingRenderer != null)
        {
            float pulse = 1.48f + 0.12f * Mathf.Sin(Time.time * (isPhase2 ? 10f : 5.5f));
            if (_blockFlashTimer > 0f) pulse += 0.22f * (_blockFlashTimer / 0.22f);
            _auraRingRenderer.transform.localScale = new Vector3(pulse, pulse, 1f);
            _auraRingRenderer.transform.Rotate(0f, 0f, (isPhase2 ? 110f : 55f) * dt);

            Color ringCol = _blockFlashTimer > 0f ? Color.Lerp(polarityCol, Color.white, _blockFlashTimer / 0.22f) : polarityCol;
            ringCol *= 1.55f;
            ringCol.a = 0.92f;
            _auraRingRenderer.color = ringCol;
        }
    }

    private Color GetActivePolarityColor()
    {
        return activePolarity == BossPolarity.Kuro_Player1 ? kuroShieldColor : shiroShieldColor;
    }

    private void ResolvePlayers()
    {
        PlayerController[] players = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        for (int i = 0; i < players.Length; i++)
        {
            if (players[i].PlayerNumber == 1) _player1 = players[i];
            else if (players[i].PlayerNumber == 2) _player2 = players[i];
        }
    }

    private static Sprite _ringSprite;
    private static Sprite CreateRingSprite()
    {
        if (_ringSprite != null) return _ringSprite;
        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "BossPolarityRingTex",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        float c = (size - 1) * 0.5f;
        float outer = size * 0.47f;
        float inner = size * 0.37f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(c, c));
                float aOuter = Mathf.Clamp01(outer - d + 1.0f);
                float aInner = Mathf.Clamp01(d - inner + 1.0f);
                float alpha = Mathf.Min(aOuter, aInner);
                // Dodajemy subtelne 4 przerwy (segmenty runiczne), żeby obrót pierścienia był widoczny!
                float ang = Mathf.Atan2(y - c, x - c) * Mathf.Rad2Deg;
                float mod = Mathf.Abs(((ang % 90f) + 90f) % 90f - 45f);
                if (mod > 39f) alpha *= 0.2f;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        tex.Apply();
        _ringSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        return _ringSprite;
    }

    private void OnDrawGizmosSelected()
    {
        // Fioletowy obrys przestrzeni areny oraz czerwona linia podłogi, z której wyrastają kolce.
        Gizmos.color = new Color(0.85f, 0.35f, 1f, 0.85f);
        Vector3 center = new Vector3((arenaMinX + arenaMaxX) * 0.5f, arenaFloorY + 4.0f, 0f);
        Vector3 size = new Vector3(arenaMaxX - arenaMinX, 8.0f, 0.1f);
        Gizmos.DrawWireCube(center, size);

        Gizmos.color = new Color(1f, 0.3f, 0.25f, 0.9f);
        Gizmos.DrawLine(new Vector3(arenaMinX, arenaFloorY, 0f), new Vector3(arenaMaxX, arenaFloorY, 0f));
    }
}
