using System;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Moneta / znajdźka do zbierania (np. WispCoin), obsługująca filtr gracza (Both / P1Only / P2Only),
/// opcjonalną aktywację triggerem (ITriggerable) oraz limit czasu działania ('workingTime').
///
/// JAK DZIAŁA:
/// - Gdy gracz dotknie kolidera (isTrigger = true) i spełnia filtr 'allowedPlayers', moneta zwiększa
///   wspólny licznik TotalCoinsCollected i wysyła zdarzenie OnAnyCoinCollected (odbierane m.in. przez CoopHUD).
/// - Unosi się lekko góra-dół (bobbing) i opcjonalnie animuje klatki z 'animationFrames' (jeśli brak Animatora).
///
/// JAK EDYTOWAĆ:
/// - Ustaw 'Allowed Players' na Player1Only lub Player2Only, aby stworzyć monety przypisane do jednego z kotów.
/// - Zaznacz 'Require Trigger' i ustaw 'Working Time' > 0, aby stworzyć czasowe wyzwanie zbierania monet po strzale w tarczę.
/// - Zmień 'Coin Value' dla rzadszych monet o większej wartości.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class CoinPickup : MonoBehaviour, ITriggerable
{
    public enum PlayerFilter
    {
        Both,
        Player1Only,
        Player2Only
    }

    public static int TotalCoinsCollected { get; private set; }
    public static event Action<CoinPickup, PlayerController> OnAnyCoinCollected;

    [Header("Ustawienia monety")]
    [Min(1)]
    [SerializeField] private int coinValue = 1;

    [Tooltip("Który gracz może zebrać tę monetę (obaj, tylko P1 lub tylko P2).")]
    [SerializeField] private PlayerFilter allowedPlayers = PlayerFilter.Both;

    [Tooltip("Opcjonalny własny sprite; jeśli pusty, używany jest proceduralny złoty krążek.")]
    [SerializeField] private Sprite coinSprite;

    [Tooltip("Opcjonalne klatki animacji (używane tylko, gdy brak AnimatorControllera).")]
    [SerializeField] private Sprite[] animationFrames;

    [Min(1f)]
    [SerializeField] private float animationFps = 8f;

    [Header("Trigger i Czas działania (Working Time)")]
    [Tooltip("Jeśli true, moneta jest nieaktywna aż do uruchomienia triggerem.")]
    [SerializeField] private bool requireTrigger = false;

    [Tooltip("Przez ile sekund po aktywacji moneta jest możliwa do zebrania (0 = bez limitu).")]
    [Min(0f)]
    [SerializeField] private float workingTime = 0f;

    [Tooltip("Po upływie Working Time: true = zniszcz monetę, false = zablokuj do ponownego wywołania triggera.")]
    [SerializeField] private bool destroyWhenWorkingTimeExpires = false;

    [Header("Odradzanie monety")]
    [SerializeField] private bool respawnAfterCollect = false;

    [Min(0.1f)]
    [SerializeField] private float respawnDelay = 3f;

    [Header("Wygląd i Lewitacja")]
    [SerializeField] private SpriteRenderer visualRenderer;
    [SerializeField] private Color activeColor = Color.white;
    [SerializeField] private Color lockedColor = new Color(1f, 1f, 1f, 0.25f);

    [Min(0f)]
    [SerializeField] private float bobAmplitude = 0.1f;

    [Min(0f)]
    [SerializeField] private float bobSpeed = 3f;

    [Header("Zdarzenia (Events)")]
    public UnityEvent<PlayerController> onCollected;

    [Header("Stan w trakcie gry (tylko do odczytu)")]
    [SerializeField] private bool isActive;
    [SerializeField] private bool isCollected;
    [SerializeField] private float remainingWorkingTime;

    private Collider2D _collider;
    private Animator _animator;
    private Vector3 _basePosition;
    private float _respawnTimer;
    private float _animTimer;

    public bool RequireTrigger { get => requireTrigger; set => requireTrigger = value; }
    public float WorkingTime { get => workingTime; set => workingTime = Mathf.Max(0f, value); }
    public int CoinValue { get => coinValue; set => coinValue = Mathf.Max(1, value); }
    public PlayerFilter AllowedPlayers => allowedPlayers;

    public static void ResetTotalCoins()
    {
        TotalCoinsCollected = 0;
    }

    private void Reset()
    {
        _collider = GetComponent<Collider2D>();
        if (_collider != null) _collider.isTrigger = true;
        visualRenderer = GetComponent<SpriteRenderer>();
    }

    private void Awake()
    {
        _collider = GetComponent<Collider2D>();
        _animator = GetComponent<Animator>();
        if (_collider != null) _collider.isTrigger = true;

        if (visualRenderer == null) visualRenderer = GetComponent<SpriteRenderer>();

        if (visualRenderer != null)
        {
            if (animationFrames != null && animationFrames.Length > 0 && animationFrames[0] != null)
            {
                visualRenderer.sprite = animationFrames[0];
            }
            else if (coinSprite != null)
            {
                visualRenderer.sprite = coinSprite;
            }
            else if (visualRenderer.sprite == null)
            {
                visualRenderer.sprite = ProceduralSpriteUtility.GetCoinSprite();
            }
        }

        _basePosition = transform.position;
    }

    private void Start()
    {
        if (!requireTrigger) Activate();
        else Deactivate();
    }

    private void OnValidate()
    {
        coinValue = Mathf.Max(1, coinValue);
        workingTime = Mathf.Max(0f, workingTime);
        respawnDelay = Mathf.Max(0.1f, respawnDelay);
        bobAmplitude = Mathf.Max(0f, bobAmplitude);
        bobSpeed = Mathf.Max(0f, bobSpeed);
        animationFps = Mathf.Max(1f, animationFps);
    }

    private void Update()
    {
        if (isCollected)
        {
            if (respawnAfterCollect)
            {
                _respawnTimer -= Time.deltaTime;
                if (_respawnTimer <= 0f)
                {
                    isCollected = false;
                    if (!requireTrigger) Activate();
                    else UpdateVisualState();
                }
            }
            return;
        }

        if (isActive && workingTime > 0f)
        {
            remainingWorkingTime -= Time.deltaTime;
            if (remainingWorkingTime <= 0f)
            {
                if (destroyWhenWorkingTimeExpires)
                {
                    Destroy(gameObject);
                    return;
                }

                Deactivate();
            }
        }

        if (isActive && bobAmplitude > 0f && bobSpeed > 0f)
        {
            float yOffset = Mathf.Sin(Time.time * bobSpeed) * bobAmplitude;
            transform.position = _basePosition + new Vector3(0f, yOffset, 0f);
        }

        if (visualRenderer != null && animationFrames != null && animationFrames.Length > 0 &&
            (_animator == null || _animator.runtimeAnimatorController == null))
        {
            _animTimer += Time.deltaTime;
            int frameIndex = Mathf.FloorToInt(_animTimer * animationFps) % animationFrames.Length;
            if (animationFrames[frameIndex] != null)
            {
                visualRenderer.sprite = animationFrames[frameIndex];
            }
        }
    }

    public void SetTriggered(bool active)
    {
        if (active) Activate();
        else Deactivate();
    }

    public void Activate()
    {
        if (isCollected) return;

        isActive = true;
        remainingWorkingTime = workingTime;
        UpdateVisualState();
    }

    public void Deactivate()
    {
        isActive = false;
        remainingWorkingTime = 0f;
        transform.position = _basePosition;
        UpdateVisualState();
    }

    private void UpdateVisualState()
    {
        bool canCollect = isActive && !isCollected;

        if (_collider != null) _collider.enabled = canCollect;

        if (visualRenderer != null)
        {
            visualRenderer.enabled = !isCollected;
            visualRenderer.color = canCollect ? activeColor : lockedColor;
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!isActive || isCollected || other == null) return;

        PlayerController player = other.GetComponentInParent<PlayerController>();
        if (player == null || !IsPlayerAllowed(player)) return;

        Collect(player);
    }

    private bool IsPlayerAllowed(PlayerController player)
    {
        switch (allowedPlayers)
        {
            case PlayerFilter.Player1Only:
                return player.PlayerNumber == 1 || player.Scheme == PlayerController.ControlScheme.WASD || player.gameObject.name == "Player1";
            case PlayerFilter.Player2Only:
                return player.PlayerNumber == 2 || player.Scheme == PlayerController.ControlScheme.Arrows || player.gameObject.name == "Player2";
            default:
                return true;
        }
    }

    private void Collect(PlayerController player)
    {
        isCollected = true;
        isActive = false;
        TotalCoinsCollected += coinValue;

        UpdateVisualState();
        AudioManager.Play(SfxType.CoinPickup);
        onCollected?.Invoke(player);
        OnAnyCoinCollected?.Invoke(this, player);

        if (respawnAfterCollect)
        {
            _respawnTimer = respawnDelay;
        }
        else
        {
            Destroy(gameObject);
        }
    }
}
