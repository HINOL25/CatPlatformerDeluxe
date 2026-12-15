using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Płyta naciskowa aktywowana ciężarem graczy oraz ciężkich strzał (Heavy Arrow).
///
/// JAK DZIAŁA:
/// - W każdej klatce fizyki (FixedUpdate) sprawdza obszar OverlapBox nad płytą i sumuje wagi obiektów.
/// - Każdy gracz dodaje 'playerWeight' (domyślnie 1.0), a każda Ciężka Strzała dodaje 'ArrowWeight' (domyślnie 1.5).
/// - Używa zbiorów HashSet, aby pojedynczy gracz lub strzała z wieloma koliderami nigdy nie byli policzeni podwójnie.
/// - Gdy suma przekroczy 'requiredWeight', płyta wciska się i aktywuje wszystkie obiekty z 'targetsToActivate'
///   (przez interfejs ITriggerable, np. VerticalDoor/MovingPlatform, lub przez SetActive).
///
/// JAK EDYTOWAĆ:
/// - Ustaw 'Required Weight' na 1.2 i 'Player Weight' na 1.0, aby pojedynczy gracz NIE wystarczył
///   (trzeba 2 graczy ALBO 1 Ciężkiej Strzały o wadze 1.5).
/// - Ustaw 'Required Weight' na 0.8, aby wystarczył 1 gracz.
/// - Zaznacz 'Latch When Pressed', jeśli płyta po wciśnięciu ma zostać wciśnięta na stałe.
/// - Dopasuj żółty prostokąt (Gizmo) w Scene View polami 'Detection Offset' i 'Detection Size'.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class PressurePlate : MonoBehaviour
{
    [Header("Waga aktywacji")]
    [Tooltip("Minimalna łączna waga na płycie potrzebna do jej wciśnięcia (Gracz = playerWeight, Ciężka Strzała = arrowWeight).")]
    [Min(0.1f)]
    [SerializeField] private float requiredWeight = 1.2f;

    [Tooltip("Waga pojedynczego gracza stojącego na płycie.")]
    [Min(0f)]
    [SerializeField] private float playerWeight = 1f;

    [Tooltip("Czy gracze stojący na płycie dokładają swoją wagę.")]
    [SerializeField] private bool acceptPlayers = true;

    [Tooltip("Czy Ciężkie Strzały (ArrowWeight > 0) mogą wciskać tę płytę (pozwala im też wbijać się w płytę).")]
    [SerializeField] private bool acceptHeavyArrows = true;

    [Tooltip("Jeśli true, po jednokrotnym wciśnięciu płyta pozostaje wciśnięta na stałe.")]
    [SerializeField] private bool latchWhenPressed = false;

    [Tooltip("Opóźnienie w sekundach zanim płyta odskoczy po zejściu ciężaru.")]
    [Min(0f)]
    [SerializeField] private float releaseDelay = 0.25f;

    [Header("Obszar wykrywania")]
    [SerializeField] private Vector2 detectionOffset = new Vector2(0f, 0.2f);
    [SerializeField] private Vector2 detectionSize = new Vector2(1.1f, 0.35f);

    [Header("Sterowane obiekty (Targets)")]
    [Tooltip("Obiekty z ITriggerable (np. drzwi, ruchoma platforma) lub zwykłe GameObjecty do włączenia/wyłączenia.")]
    [SerializeField] private GameObject[] targetsToActivate;

    [Tooltip("Odwraca stan sterowanych obiektów (np. wyłącza obiekt, gdy płyta jest wciśnięta).")]
    [SerializeField] private bool invertTargets = false;

    [Header("Wygląd")]
    [SerializeField] private Transform visualPlate;
    [Min(0f)]
    [SerializeField] private float pressSinkDistance = 0.1f;
    [SerializeField] private SpriteRenderer visualRenderer;
    [SerializeField] private Color unpressedColor = new Color(0.75f, 0.5f, 0.25f, 1f);
    [SerializeField] private Color pressedColor = new Color(0.3f, 0.95f, 0.45f, 1f);

    [Header("Zdarzenia (Events)")]
    public UnityEvent<bool> onStateChanged;
    public UnityEvent onPressed;
    public UnityEvent onReleased;

    [Header("Stan w trakcie gry (tylko do odczytu)")]
    [SerializeField] private float currentWeight;
    [SerializeField] private bool isPressed;

    private Vector3 _initialVisualLocalPos;
    private float _releaseTimer;
    private readonly Collider2D[] _hits = new Collider2D[16];
    private readonly HashSet<int> _countedPlayerIds = new HashSet<int>();
    private readonly HashSet<int> _countedArrowIds = new HashSet<int>();

    public bool IsPressed => isPressed;
    public bool AcceptHeavyArrows => acceptHeavyArrows;

    private void Reset()
    {
        visualRenderer = GetComponent<SpriteRenderer>();
        visualPlate = transform;
    }

    private void Awake()
    {
        if (visualRenderer == null)
        {
            visualRenderer = GetComponent<SpriteRenderer>();
        }

        if (visualPlate == null)
        {
            visualPlate = transform;
        }

        _initialVisualLocalPos = visualPlate.localPosition;
        ApplyState(false, invokeEvents: false);
    }

    private void FixedUpdate()
    {
        currentWeight = ComputeCurrentWeight();
        bool shouldBePressed = currentWeight >= requiredWeight;

        if (shouldBePressed)
        {
            _releaseTimer = releaseDelay;
            if (!isPressed)
            {
                ApplyState(true, invokeEvents: true);
            }
        }
        else if (isPressed && !latchWhenPressed)
        {
            _releaseTimer -= Time.fixedDeltaTime;
            if (_releaseTimer <= 0f)
            {
                ApplyState(false, invokeEvents: true);
            }
        }
    }

    private float ComputeCurrentWeight()
    {
        Vector2 center = (Vector2)transform.position + detectionOffset;
        ContactFilter2D filter = new ContactFilter2D
        {
            useLayerMask = false,
            useTriggers = true
        };

        int count = Physics2D.OverlapBox(center, detectionSize, 0f, filter, _hits);
        float total = 0f;

        _countedPlayerIds.Clear();
        _countedArrowIds.Clear();

        for (int i = 0; i < count; i++)
        {
            Collider2D col = _hits[i];
            if (col == null || col.transform.IsChildOf(transform))
            {
                continue;
            }

            if (acceptPlayers)
            {
                PlayerController player = col.GetComponentInParent<PlayerController>();
                if (player != null)
                {
                    // Liczymy każdego gracza maksymalnie raz, nawet jeśli ma więcej niż jeden kolider.
                    if (_countedPlayerIds.Add(player.GetInstanceID()))
                    {
                        total += playerWeight;
                    }
                    continue;
                }
            }

            if (acceptHeavyArrows)
            {
                ArrowProjectile arrow = col.GetComponentInParent<ArrowProjectile>();
                if (arrow != null && arrow.ArrowWeight > 0f && _countedArrowIds.Add(arrow.GetInstanceID()))
                {
                    total += arrow.ArrowWeight;
                }
            }
        }

        return total;
    }

    private void ApplyState(bool pressed, bool invokeEvents)
    {
        isPressed = pressed;

        if (visualRenderer != null)
        {
            visualRenderer.color = isPressed ? pressedColor : unpressedColor;
        }

        // Obniżamy element wizualny płyty tylko wtedy, gdy jest osobnym obiektem-dzieckiem
        // (aby nie przesuwać samego obszaru detekcji razem z transformem głównym).
        if (visualPlate != null && visualPlate != transform)
        {
            visualPlate.localPosition = _initialVisualLocalPos + (isPressed ? Vector3.down * pressSinkDistance : Vector3.zero);
        }

        if (targetsToActivate != null)
        {
            bool activeValue = invertTargets ? !isPressed : isPressed;
            for (int i = 0; i < targetsToActivate.Length; i++)
            {
                GameObject target = targetsToActivate[i];
                if (target == null)
                {
                    continue;
                }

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

        onStateChanged?.Invoke(isPressed);
        if (isPressed) onPressed?.Invoke();
        else onReleased?.Invoke();
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = isPressed ? Color.green : Color.yellow;
        Gizmos.DrawWireCube((Vector2)transform.position + detectionOffset, detectionSize);
    }
}
