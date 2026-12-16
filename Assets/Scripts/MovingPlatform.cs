using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Ruchoma platforma 2D (kinematyczna), która przewozi graczy (a przy dodaniu ArrowStickySurface także wbite strzały).
/// Może poruszać się automatycznie lub po aktywacji triggerem (ITriggerable) z opcjonalnym limitem czasu 'workingTime'.
///
/// JAK DZIAŁA:
/// - W Awake() zapisuje punkt startowy (_startPos) oraz docelowy (_endPos — z 'targetPoint' lub 'moveOffset').
/// - W FixedUpdate() przesuwa platformę płynnie tam i z powrotem (ComputeNextPingPongPosition) i wywołuje CarryPassengers(),
///   aby gracze stojący na wierzchu przesuwali się idealnie razem z platformą bez zsuwania.
///
/// JAK EDYTOWAĆ:
/// - Zmień 'Move Offset' (np. (4, 0) w prawo, (0, 3) w górę) albo przypisz pusty obiekt w 'Target Point' (błękitne Gizmo pokazuje trasę).
/// - Zaznacz 'Require Trigger', jeśli platforma ma ruszać dopiero po naciśnięciu płyty/dźwigni/tarczy strzeleckiej.
/// - Ustaw 'Working Time' > 0, aby po aktywacji platforma działała tylko przez określoną liczbę sekund.
/// - Aby strzały mogły się wbijać w tę platformę, dodaj do niej komponent ArrowStickySurface!
/// </summary>
[RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
public class MovingPlatform : MonoBehaviour, ITriggerable
{
    [Header("Trasa ruchu")]
    [Tooltip("Przesunięcie od pozycji startowej, gdy Target Point nie jest przypisany.")]
    [SerializeField] private Vector2 moveOffset = new Vector2(4f, 0f);

    [Tooltip("Opcjonalny obiekt w świecie wyznaczający punkt końcowy (ma pierwszeństwo przed Move Offset).")]
    [SerializeField] private Transform targetPoint;

    [Tooltip("Czas w sekundach potrzebny na przebycie trasy w jedną stronę.")]
    [Min(0.1f)]
    [SerializeField] private float travelTime = 2f;

    [Tooltip("Czas postoju (w sekundach) na obu końcach trasy.")]
    [Min(0f)]
    [SerializeField] private float waitAtEnds = 0.35f;

    [Tooltip("Płynne przyspieszanie i hamowanie przy końcach trasy (SmoothStep).")]
    [SerializeField] private bool easeMovement = true;

    [Header("Trigger i Czas działania (Working Time)")]
    [Tooltip("Jeśli true, platforma stoi w miejscu aż do aktywacji przez trigger. Jeśli false, rusza od razu.")]
    [SerializeField] private bool requireTrigger = false;

    [Tooltip("Ile sekund platforma działa po aktywacji (0 = działa bez limitu czasu).")]
    [Min(0f)]
    [SerializeField] private float workingTime = 0f;

    [Tooltip("Czy po zakończeniu Working Time platforma ma płynnie wrócić do punktu startowego.")]
    [SerializeField] private bool returnToStartWhenStopped = false;

    [Tooltip("Resetuje licznik Working Time przy ponownym aktywowaniu triggera.")]
    [SerializeField] private bool resetTimerOnRetrigger = true;

    [Header("Konfiguracja")]
    [Tooltip("Automatycznie ustawia warstwę Ground, aby gracze mogli po niej chodzić i skakać.")]
    [SerializeField] private bool autoSetGroundLayer = true;

    [Header("Stan w trakcie gry (tylko do odczytu)")]
    [SerializeField] private bool isWorking;
    [SerializeField] private float remainingWorkingTime;

    private Rigidbody2D _rb;
    private Collider2D _collider;

    private Vector2 _startPos;
    private Vector2 _endPos;
    private bool _targetPointIsChildOrSelf;
    private float _progress;
    private int _direction = 1;
    private float _waitTimer;
    private bool _returningToStart;

    private readonly Collider2D[] _passengerHits = new Collider2D[16];
    private readonly HashSet<Rigidbody2D> _movedBodies = new HashSet<Rigidbody2D>();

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

    public float TravelTime
    {
        get => travelTime;
        set => travelTime = Mathf.Max(0.1f, value);
    }

    private void Awake()
    {
        _rb = GetComponent<Rigidbody2D>();
        _collider = GetComponent<Collider2D>();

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

        _startPos = _rb.position;
        _targetPointIsChildOrSelf = targetPoint != null && (targetPoint == transform || targetPoint.IsChildOf(transform));
        _endPos = targetPoint != null ? (Vector2)targetPoint.position : _startPos + moveOffset;
    }

    private void Start()
    {
        if (!requireTrigger)
        {
            Activate();
        }
        else
        {
            isWorking = false;
            remainingWorkingTime = 0f;
        }
    }

    private void OnValidate()
    {
        travelTime = Mathf.Max(0.1f, travelTime);
        waitAtEnds = Mathf.Max(0f, waitAtEnds);
        workingTime = Mathf.Max(0f, workingTime);
    }

    public void SetTriggered(bool active)
    {
        if (!CoopNet.IsAuthoritative) return;
        if (active)
        {
            Activate();
        }
        else
        {
            Deactivate();
        }
    }

    public void Activate()
    {
        _returningToStart = false;
        if (!isWorking || resetTimerOnRetrigger)
        {
            remainingWorkingTime = workingTime;
        }
        isWorking = true;
    }

    public void Deactivate()
    {
        isWorking = false;
        remainingWorkingTime = 0f;
        _returningToStart = returnToStartWhenStopped;
    }

    public void Toggle()
    {
        SetTriggered(!isWorking);
    }

    private void FixedUpdate()
    {
        // Jeśli targetPoint jest dzieckiem platformy, jego pozycję zapamiętujemy RAZ w Awake() —
        // inaczej platforma goniłaby własne dziecko w nieskończoność po całej mapie!
        if (targetPoint != null && !_targetPointIsChildOrSelf)
        {
            _endPos = targetPoint.position;
        }

        if (isWorking && workingTime > 0f)
        {
            remainingWorkingTime -= Time.fixedDeltaTime;
            if (remainingWorkingTime <= 0f)
            {
                Deactivate();
            }
        }

        Vector2 currentPos = _rb.position;
        Vector2 nextPos = currentPos;

        if (isWorking)
        {
            nextPos = ComputeNextPingPongPosition(Time.fixedDeltaTime);
        }
        else if (_returningToStart)
        {
            _progress = Mathf.MoveTowards(_progress, 0f, Time.fixedDeltaTime / travelTime);
            float t = easeMovement ? Mathf.SmoothStep(0f, 1f, _progress) : _progress;
            nextPos = Vector2.Lerp(_startPos, _endPos, t);

            if (_progress <= 0.0001f)
            {
                _progress = 0f;
                _direction = 1;
                _returningToStart = false;
            }
        }

        Vector2 delta = nextPos - currentPos;
        if (delta.sqrMagnitude > 0.0000001f)
        {
            _rb.MovePosition(nextPos);
            CarryPassengers(delta);
        }
    }

    private Vector2 ComputeNextPingPongPosition(float fixedDeltaTime)
    {
        if (_waitTimer > 0f)
        {
            _waitTimer -= fixedDeltaTime;
            float pausedT = easeMovement ? Mathf.SmoothStep(0f, 1f, _progress) : _progress;
            return Vector2.Lerp(_startPos, _endPos, pausedT);
        }

        _progress += (_direction * fixedDeltaTime) / travelTime;

        if (_progress >= 1f)
        {
            _progress = 1f;
            _direction = -1;
            _waitTimer = waitAtEnds;
        }
        else if (_progress <= 0f)
        {
            _progress = 0f;
            _direction = 1;
            _waitTimer = waitAtEnds;
        }

        float t = easeMovement ? Mathf.SmoothStep(0f, 1f, _progress) : _progress;
        return Vector2.Lerp(_startPos, _endPos, t);
    }

    private void CarryPassengers(Vector2 delta)
    {
        if (_collider == null)
        {
            return;
        }

        Bounds b = _collider.bounds;
        Vector2 checkCenter = new Vector2(b.center.x, b.max.y + 0.08f);
        Vector2 checkSize = new Vector2(Mathf.Max(0.1f, b.size.x - 0.04f), 0.18f);

        ContactFilter2D filter = new ContactFilter2D
        {
            useLayerMask = false,
            useTriggers = false
        };

        int count = Physics2D.OverlapBox(checkCenter, checkSize, 0f, filter, _passengerHits);
        _movedBodies.Clear();

        for (int i = 0; i < count; i++)
        {
            Collider2D hit = _passengerHits[i];
            if (hit == null || hit == _collider)
            {
                continue;
            }

            PlayerController player = hit.GetComponentInParent<PlayerController>();
            if (player != null)
            {
                Rigidbody2D playerRb = player.GetComponent<Rigidbody2D>();
                if (playerRb != null && playerRb.bodyType == RigidbodyType2D.Dynamic && _movedBodies.Add(playerRb))
                {
                    playerRb.position += delta;
                }
                continue;
            }

            // Strzały śledzące powierzchnię samodzielnie (IsTrackingSurface) ruszają się w ArrowProjectile.FixedUpdate,
            // więc przesuwamy tutaj tylko takie, które nie mają przypisanej powierzchni bazowej.
            ArrowProjectile arrow = hit.GetComponentInParent<ArrowProjectile>();
            if (arrow != null && arrow.IsStuck && !arrow.IsTrackingSurface)
            {
                arrow.transform.position += (Vector3)delta;
            }
        }
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 start = Application.isPlaying ? (Vector3)_startPos : transform.position;
        Vector3 end = Application.isPlaying
            ? (Vector3)_endPos
            : (targetPoint != null ? targetPoint.position : start + (Vector3)moveOffset);

        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(start, end);
        Gizmos.DrawWireCube(end, transform.localScale);
    }
}
