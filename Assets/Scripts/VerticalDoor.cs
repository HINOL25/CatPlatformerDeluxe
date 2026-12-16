using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Pionowo przesuwane drzwi (domyślnie wysuwają się w górę).
/// Implementuje interfejs ITriggerable, więc współpracuje z PressurePlate, InteractableSwitch,
/// ArrowToggleTrigger oraz DualPlayerArrowTrigger, ale może też działać samodzielnie (bez triggera).
///
/// JAK DZIAŁA:
/// - W Awake() zapamiętuje pozycję zamkniętą (_closedPos) oraz otwartą (_closedPos + openOffset).
/// - W FixedUpdate() płynnie przesuwa Rigidbody2D metodą MovePosition między zamknięciem a otwarciem.
/// - Gdy 'workingTime > 0', drzwi po otwarciu odliczają czas i same się zamykają (poza trybem LoopOpenClose,
///   który używa tego czasu jako długość cyklu otwarte/zamknięte).
///
/// JAK EDYTOWAĆ:
/// - Zmień 'Open Offset' (np. (0, 3) = w górę, (0, -3) = w dół, (3, 0) = w prawo) — zielone Gizmo pokaże pozycję otwartą.
/// - Zaznacz 'Require Trigger', jeśli drzwi mają się otwierać wyłącznie przez płytę naciskową/dźwignię/tarczę.
/// - Zaznacz 'Start Open', jeśli drzwi mają zaczynać w pozycji otwartej (np. brama wejściowa areny bossa lub drzwi zamykane po użyciu kapliczki).
/// - Ustaw 'Working Time' > 0, aby drzwi zamykały się automatycznie po X sekundach (zagadki czasowe).
/// </summary>
[RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
public class VerticalDoor : MonoBehaviour, ITriggerable
{
    public enum NoTriggerBehavior
    {
        OpenOnPlayerProximity,
        OpenOnStart,
        LoopOpenClose
    }

    [Header("Ruch drzwi")]
    [Tooltip("Przesunięcie względem pozycji zamkniętej, gdy drzwi są otwarte (domyślnie 3 jednostki w górę).")]
    [SerializeField] private Vector2 openOffset = new Vector2(0f, 3f);

    [Tooltip("Czas w sekundach potrzebny na pełne otwarcie/zamknięcie.")]
    [Min(0.05f)]
    [SerializeField] private float openDuration = 0.75f;

    [Tooltip("Płynne przyspieszanie i zwalnianie na końcach ruchu (SmoothStep).")]
    [SerializeField] private bool easeMovement = true;

    [Header("Trigger i Czas działania (Working Time)")]
    [Tooltip("Jeśli true, drzwi otwierają się tylko przez trigger (ITriggerable). Jeśli false, działa 'No Trigger Behavior'.")]
    [SerializeField] private bool requireTrigger = false;

    [Tooltip("Automatyczne zachowanie drzwi, gdy Require Trigger jest wyłączone.")]
    [SerializeField] private NoTriggerBehavior noTriggerBehavior = NoTriggerBehavior.OpenOnPlayerProximity;

    [Tooltip("Promień wykrywania gracza w trybie OpenOnPlayerProximity.")]
    [Min(0.2f)]
    [SerializeField] private float proximityRadius = 2.6f;

    [Tooltip("Jak długo drzwi pozostają otwarte zanim same się zamkną (0 = bez limitu czasu).")]
    [Min(0f)]
    [SerializeField] private float workingTime = 0f;

    [Tooltip("Czas postoju w pętli LoopOpenClose, gdy Working Time wynosi 0.")]
    [Min(0.2f)]
    [SerializeField] private float defaultLoopHoldTime = 2f;

    [Header("Konfiguracja")]
    [Tooltip("Jeśli true, drzwi zaczynają od razu w pozycji otwartej (przydatne np. dla bramy bossa lub drzwi zamykanych po kapliczce).")]
    [SerializeField] private bool startOpen = false;

    [Tooltip("Automatycznie ustawia warstwę Ground, jeśli obiekt był na Default.")]
    [SerializeField] private bool autoSetGroundLayer = true;

    [Header("Zdarzenia (Events)")]
    public UnityEvent onOpened;
    public UnityEvent onClosed;

    [Header("Stan w trakcie gry (tylko do odczytu)")]
    [SerializeField] private bool isOpen;
    [SerializeField] private float remainingWorkingTime;

    private Rigidbody2D _rb;
    private Vector2 _closedPos;
    private Vector2 _openPos;
    private float _progress;
    private float _loopTimer;
    private readonly Collider2D[] _proximityHits = new Collider2D[8];

    public bool RequireTrigger
    {
        get => requireTrigger;
        set => requireTrigger = value;
    }

    public float WorkingTime
    {
        get => workingTime;
        set => workingTime = Mathf.Max(0f, value);
    }

    public float OpenDuration
    {
        get => openDuration;
        set => openDuration = Mathf.Max(0.05f, value);
    }

    public bool StartOpen
    {
        get => startOpen;
        set => startOpen = value;
    }

    public bool IsOpen => isOpen;

    private void Awake()
    {
        _rb = GetComponent<Rigidbody2D>();
        _rb.bodyType = RigidbodyType2D.Kinematic;
        _rb.interpolation = RigidbodyInterpolation2D.Interpolate;
        _rb.freezeRotation = true;

        if (autoSetGroundLayer && gameObject.layer == 0)
        {
            int groundLayer = LayerMask.NameToLayer("Ground");
            if (groundLayer >= 0)
            {
                gameObject.layer = groundLayer;
            }
        }

        _closedPos = _rb.position;
        _openPos = _closedPos + openOffset;

        if (startOpen)
        {
            isOpen = true;
            _progress = 1f;
            _rb.position = _openPos;
            transform.position = new Vector3(_openPos.x, _openPos.y, transform.position.z);
        }
    }

    private void Start()
    {
        if (!requireTrigger)
        {
            if (noTriggerBehavior == NoTriggerBehavior.OpenOnStart)
            {
                Open();
            }
            else if (noTriggerBehavior == NoTriggerBehavior.LoopOpenClose)
            {
                _loopTimer = workingTime > 0f ? workingTime : defaultLoopHoldTime;
                Open();
            }
        }
    }

    private void OnValidate()
    {
        openDuration = Mathf.Max(0.05f, openDuration);
        proximityRadius = Mathf.Max(0.2f, proximityRadius);
        workingTime = Mathf.Max(0f, workingTime);
        defaultLoopHoldTime = Mathf.Max(0.2f, defaultLoopHoldTime);
    }

    public void SetTriggered(bool active)
    {
        if (active)
        {
            Open();
        }
        else
        {
            Close();
        }
    }

    public void Open()
    {
        bool changed = !isOpen;
        isOpen = true;
        remainingWorkingTime = workingTime;

        if (changed)
        {
            onOpened?.Invoke();
        }
    }

    public void Close()
    {
        bool changed = isOpen;
        isOpen = false;
        remainingWorkingTime = 0f;

        if (changed)
        {
            onClosed?.Invoke();
        }
    }

    public void Toggle()
    {
        SetTriggered(!isOpen);
    }

    /// <summary>
    /// Natychmiastowo ustawia pozycję drzwi (bez animacji i bez wywoływania zdarzeń) podczas wczytywania zapisu JSON.
    /// </summary>
    public void SetStateImmediate(bool open)
    {
        isOpen = open;
        remainingWorkingTime = 0f;
        _progress = open ? 1f : 0f;
        Vector2 targetPos = open ? _openPos : _closedPos;
        if (_rb != null) _rb.position = targetPos;
        transform.position = new Vector3(targetPos.x, targetPos.y, transform.position.z);
    }

    private void FixedUpdate()
    {
        if (!requireTrigger)
        {
            UpdateNoTriggerBehavior(Time.fixedDeltaTime);
        }

        // W trybie LoopOpenClose zegarem steruje wyłącznie UpdateNoTriggerBehavior (bez konfliktu dwóch timerów).
        bool isLoopMode = !requireTrigger && noTriggerBehavior == NoTriggerBehavior.LoopOpenClose;
        if (isOpen && workingTime > 0f && !isLoopMode)
        {
            bool shouldCountDown = requireTrigger || noTriggerBehavior != NoTriggerBehavior.OpenOnPlayerProximity || !IsPlayerNearby();
            if (shouldCountDown)
            {
                remainingWorkingTime -= Time.fixedDeltaTime;
                if (remainingWorkingTime <= 0f)
                {
                    Close();
                }
            }
        }

        float targetProgress = isOpen ? 1f : 0f;
        if (!Mathf.Approximately(_progress, targetProgress))
        {
            _progress = Mathf.MoveTowards(_progress, targetProgress, Time.fixedDeltaTime / openDuration);
            float t = easeMovement ? Mathf.SmoothStep(0f, 1f, _progress) : _progress;
            Vector2 nextPos = Vector2.Lerp(_closedPos, _openPos, t);
            _rb.MovePosition(nextPos);
        }
    }

    private void UpdateNoTriggerBehavior(float fixedDeltaTime)
    {
        switch (noTriggerBehavior)
        {
            case NoTriggerBehavior.OpenOnPlayerProximity:
                bool nearby = IsPlayerNearby();
                if (nearby)
                {
                    Open();
                }
                else if (isOpen && workingTime <= 0f)
                {
                    Close();
                }
                break;

            case NoTriggerBehavior.LoopOpenClose:
                float holdDuration = workingTime > 0f ? workingTime : defaultLoopHoldTime;
                if (_progress >= 0.999f || _progress <= 0.001f)
                {
                    _loopTimer -= fixedDeltaTime;
                    if (_loopTimer <= 0f)
                    {
                        _loopTimer = holdDuration;
                        Toggle();
                    }
                }
                break;
        }
    }

    private bool IsPlayerNearby()
    {
        ContactFilter2D filter = new ContactFilter2D
        {
            useLayerMask = false,
            useTriggers = false
        };

        int count = Physics2D.OverlapCircle(_closedPos, proximityRadius, filter, _proximityHits);
        for (int i = 0; i < count; i++)
        {
            if (_proximityHits[i] != null && _proximityHits[i].GetComponentInParent<PlayerController>() != null)
            {
                return true;
            }
        }

        return false;
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 closed = Application.isPlaying ? (Vector3)_closedPos : transform.position;
        Vector3 open = closed + (Vector3)openOffset;

        Gizmos.color = Color.green;
        Gizmos.DrawLine(closed, open);
        Gizmos.DrawWireCube(open, transform.localScale);

        if (!requireTrigger && noTriggerBehavior == NoTriggerBehavior.OpenOnPlayerProximity)
        {
            Gizmos.color = new Color(1f, 0.9f, 0.2f, 0.7f);
            Gizmos.DrawWireSphere(closed, proximityRadius);
        }
    }
}
