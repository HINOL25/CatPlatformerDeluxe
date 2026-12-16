using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Kooperacyjna tarcza strzelecka (trigger), która aktywuje się dopiero wtedy, gdy trafi w nią ZARÓWNO Gracz 1, jak i Gracz 2.
///
/// JAK DZIAŁA:
/// - W Awake() automatycznie odnajduje Player1 i Player2 (po PlayerNumber, nazwie lub schemacie klawiszy),
///   jeśli nie zostali przypisani ręcznie w Inspektorze.
/// - Gdy strzała trafi w tarczę, sprawdza arrow.OwnerPlayer i zapamiętuje trafienie P1 lub P2.
/// - Po trafieniu przez obu graczy (opcjonalnie w limicie czasu 'simultaneousTimeWindow') przełącza wszystkie
///   obiekty w 'targetsToActivate' (przez ITriggerable lub SetActive).
///
/// JAK EDYTOWAĆ:
/// - Przeciągnij drzwi, platformę lub inne obiekty do tablicy 'Targets To Activate'.
/// - Ustaw 'Simultaneous Time Window' > 0 (np. 2.5s), jeśli obaj gracze muszą trafić w krótkim odstępie czasu.
/// - Przypisz dwa małe sprite'y do 'Player 1 Indicator' i 'Player 2 Indicator', by pokazywać postęp obu graczy.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class DualPlayerArrowTrigger : MonoBehaviour
{
    public enum ArrowHitBehavior
    {
        Stick,
        Destroy,
        PassThrough
    }

    [Header("Gracze")]
    [Tooltip("Referencja do Gracza 1 (wykrywana automatycznie, jeśli pusta).")]
    [SerializeField] private PlayerController player1;

    [Tooltip("Referencja do Gracza 2 (wykrywana automatycznie, jeśli pusta).")]
    [SerializeField] private PlayerController player2;

    [Header("Ustawienia aktywacji")]
    [Tooltip("Jeśli > 0, obaj gracze muszą trafić tarczę w ciągu tylu sekund, inaczej postęp się resetuje.")]
    [Min(0f)]
    [SerializeField] private float simultaneousTimeWindow = 0f;

    [Tooltip("Jeśli true, tarcza po aktywacji pozostaje włączona na stałe.")]
    [SerializeField] private bool lockOnceActivated = true;

    [Tooltip("Co dzieje się ze strzałą po trafieniu w tarczę (domyślnie Destroy).")]
    [SerializeField] private ArrowHitBehavior arrowBehavior = ArrowHitBehavior.Destroy;

    [Header("Sterowane obiekty (Targets)")]
    [Tooltip("Obiekty z ITriggerable (np. VerticalDoor, MovingPlatform) lub zwykłe obiekty do włączenia/wyłączenia.")]
    [SerializeField] private GameObject[] targetsToActivate;

    [Tooltip("Odwraca stan sterowanych obiektów (np. ukrywa przeszkodę po aktywacji).")]
    [SerializeField] private bool invertTargets = false;

    [Header("Wygląd")]
    [SerializeField] private SpriteRenderer visualRenderer;
    [SerializeField] private Color idleColor = new Color(0.55f, 0.55f, 0.65f, 1f);
    [SerializeField] private Color player1OnlyColor = new Color(0.35f, 0.7f, 1f, 1f);
    [SerializeField] private Color player2OnlyColor = new Color(1f, 0.65f, 0.25f, 1f);
    [SerializeField] private Color activatedColor = new Color(0.25f, 0.95f, 0.45f, 1f);

    [Header("Opcjonalne lampki statusu P1 i P2")]
    [SerializeField] private SpriteRenderer player1Indicator;
    [SerializeField] private SpriteRenderer player2Indicator;

    [Header("Stan w trakcie gry (tylko do odczytu)")]
    [SerializeField] private bool player1HasHit;
    [SerializeField] private bool player2HasHit;
    [SerializeField] private bool isActivated;

    [Header("Zdarzenia (Events)")]
    public UnityEvent<bool> onActivationChanged;
    public UnityEvent onActivated;
    public UnityEvent onReset;

    private float _firstHitTimestamp = -1f;

    public bool IsActivated => isActivated;
    public bool Player1HasHit => player1HasHit;
    public bool Player2HasHit => player2HasHit;

    /// <summary>
    /// Odtwarza stan kooperacyjnej tarczy strzeleckiej z pliku JSON (bez nadpisywania niezależnie zapisanych drzwi).
    /// </summary>
    public void RestoreStateFromSave(bool activated, bool p1Hit, bool p2Hit)
    {
        isActivated = activated;
        player1HasHit = p1Hit;
        player2HasHit = p2Hit;
        if (visualRenderer != null)
        {
            if (isActivated) visualRenderer.color = activatedColor;
            else if (player1HasHit) visualRenderer.color = player1OnlyColor;
            else if (player2HasHit) visualRenderer.color = player2OnlyColor;
            else visualRenderer.color = idleColor;
        }
        if (player1Indicator != null) player1Indicator.color = player1HasHit ? activatedColor : idleColor;
        if (player2Indicator != null) player2Indicator.color = player2HasHit ? activatedColor : idleColor;
    }

    private void Reset()
    {
        visualRenderer = GetComponent<SpriteRenderer>();
        AutoResolvePlayers();
    }

    private void Awake()
    {
        if (visualRenderer == null)
        {
            visualRenderer = GetComponent<SpriteRenderer>();
        }

        AutoResolvePlayers();
        ApplyVisualsAndTargets(invokeEvents: false);
    }

    private void Update()
    {
        if (isActivated || simultaneousTimeWindow <= 0f)
        {
            return;
        }

        if ((player1HasHit || player2HasHit) && _firstHitTimestamp >= 0f)
        {
            if (Time.time - _firstHitTimestamp > simultaneousTimeWindow)
            {
                player1HasHit = false;
                player2HasHit = false;
                _firstHitTimestamp = -1f;
                ApplyVisualsAndTargets(invokeEvents: false);
            }
        }
    }

    private void AutoResolvePlayers()
    {
        if (player1 == null || player2 == null)
        {
            PlayerController[] players = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
            for (int i = 0; i < players.Length; i++)
            {
                PlayerController pc = players[i];
                if (player1 == null && (pc.PlayerNumber == 1 || pc.gameObject.name == "Player1" || pc.Scheme == PlayerController.ControlScheme.WASD))
                {
                    player1 = pc;
                }
                else if (player2 == null && (pc.PlayerNumber == 2 || pc.gameObject.name == "Player2" || pc.Scheme == PlayerController.ControlScheme.Arrows))
                {
                    player2 = pc;
                }
            }
        }
    }

    /// <summary>
    /// Wywoływane przez ArrowProjectile w momencie trafienia strzały w ten trigger.
    /// </summary>
    public ArrowHitBehavior OnArrowHit(ArrowProjectile arrow)
    {
        if (arrow == null)
        {
            return arrowBehavior;
        }

        if (isActivated && lockOnceActivated)
        {
            return arrowBehavior;
        }

        PlayerController shooter = arrow.OwnerPlayer;
        if (shooter == null)
        {
            return arrowBehavior;
        }

        bool changed = false;

        if (shooter == player1 || shooter.PlayerNumber == 1)
        {
            if (!player1HasHit)
            {
                player1HasHit = true;
                changed = true;
            }
        }
        else if (shooter == player2 || shooter.PlayerNumber == 2)
        {
            if (!player2HasHit)
            {
                player2HasHit = true;
                changed = true;
            }
        }

        if (!changed)
        {
            return arrowBehavior;
        }

        if (_firstHitTimestamp < 0f)
        {
            _firstHitTimestamp = Time.time;
        }

        if (player1HasHit && player2HasHit)
        {
            isActivated = true;
            ApplyVisualsAndTargets(invokeEvents: true);
        }
        else
        {
            ApplyVisualsAndTargets(invokeEvents: false);
        }

        return arrowBehavior;
    }

    public void ResetTrigger()
    {
        bool wasActivated = isActivated;
        player1HasHit = false;
        player2HasHit = false;
        isActivated = false;
        _firstHitTimestamp = -1f;

        ApplyVisualsAndTargets(invokeEvents: wasActivated);
    }

    private void ApplyVisualsAndTargets(bool invokeEvents)
    {
        if (visualRenderer != null)
        {
            if (isActivated)
            {
                visualRenderer.color = activatedColor;
            }
            else if (player1HasHit)
            {
                visualRenderer.color = player1OnlyColor;
            }
            else if (player2HasHit)
            {
                visualRenderer.color = player2OnlyColor;
            }
            else
            {
                visualRenderer.color = idleColor;
            }
        }

        if (player1Indicator != null)
        {
            player1Indicator.color = player1HasHit ? activatedColor : idleColor;
        }

        if (player2Indicator != null)
        {
            player2Indicator.color = player2HasHit ? activatedColor : idleColor;
        }

        if (targetsToActivate != null)
        {
            bool activeValue = invertTargets ? !isActivated : isActivated;
            for (int i = 0; i < targetsToActivate.Length; i++)
            {
                GameObject target = targetsToActivate[i];
                if (target == null) continue;

                ITriggerable[] triggerables = target.GetComponents<ITriggerable>();
                if (triggerables.Length > 0)
                {
                    for (int j = 0; j < triggerables.Length; j++)
                    {
                        triggerables[j].SetTriggered(activeValue);
                    }
                }
                else
                {
                    target.SetActive(activeValue);
                }
            }
        }

        if (!invokeEvents)
        {
            return;
        }

        onActivationChanged?.Invoke(isActivated);
        if (isActivated) onActivated?.Invoke();
        else onReset?.Invoke();
    }
}
