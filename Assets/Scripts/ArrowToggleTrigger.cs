using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Tarcza / przełącznik reagujący na trafienie strzałą (zmienia stan ON <-> OFF przy każdym trafieniu).
///
/// JAK DZIAŁA:
/// - Wywoływany przez ArrowProjectile.HandleImpact() przed filtrowaniem warstw.
/// - Zapamiętuje ID strzał, które już go trafiły (_hitArrowIds) oraz pilnuje 'toggleCooldown',
///   aby jedna strzała nie przełączyła tarczy dwa razy.
/// - Zmienia kolor (offColor / onColor) i steruje tablicą 'targetsToControl' (przez ITriggerable lub SetActive).
///
/// JAK EDYTOWAĆ:
/// - Przeciągnij obiekty (np. drzwi VerticalDoor, platformę MovingPlatform, platformę do włączenia) do 'Targets To Control'.
/// - Ustaw 'Arrow Behavior' na Destroy (domyślnie), PassThrough (strzała leci dalej) lub Stick (strzała zostaje w tarczy).
/// - Zaznacz 'Invert Targets', jeśli trafienie ma wyłączać (np. chować barierę) zamiast włączać obiekty.
/// - Zaznacz 'Require Ricochet Bounce' (wymaga odbicia od lustra) i/lub 'Require Trajectory Aim' (wymaga celowania z trajektorią),
///   aby zablokować przypadkowe lub bezpośrednie trafienie tarczy bez rozwiązania zagadki!
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class ArrowToggleTrigger : MonoBehaviour
{
    public enum ArrowHitBehavior
    {
        Stick,
        Destroy,
        PassThrough
    }

    [Header("Stan przełącznika")]
    [Tooltip("Początkowy stan ON/OFF tego przełącznika.")]
    [SerializeField] private bool isOn = false;

    [Tooltip("Minimalny odstęp (w sekundach) między kolejnymi przełączeniami.")]
    [Min(0f)]
    [SerializeField] private float toggleCooldown = 0.1f;

    [Header("Reakcja strzały")]
    [Tooltip("Co dzieje się ze strzałą po trafieniu w tę tarczę.")]
    [SerializeField] private ArrowHitBehavior arrowBehavior = ArrowHitBehavior.Destroy;

    [Header("Blokada strzału bez odbicia / trajektorii")]
    [Tooltip("Jeśli true, tarcza reaguje TYLKO na strzałę, która wcześniej odbiła się od lustra (ArrowReflectiveSurface / RotatableMirror).")]
    [SerializeField] private bool requireRicochetBounce = false;

    [Min(1)]
    [SerializeField] private int minReflectionsRequired = 1;

    [Tooltip("Jeśli true, gracz musi wycelować łukiem i pokazać podgląd trajektorii przez minimum 'Min Aim Seconds' (blokuje szybkie strzały na ślepo).")]
    [SerializeField] private bool requireTrajectoryAim = true;

    [Min(0.05f)]
    [SerializeField] private float minAimSecondsRequired = 0.18f;

    [Header("Sterowane obiekty (Targets)")]
    [Tooltip("Obiekty sterowane przez ten przełącznik (ITriggerable lub GameObject.SetActive).")]
    [SerializeField] private GameObject[] targetsToControl;

    [Tooltip("Odwraca stan sterowanych obiektów (np. wyłącza przeszkodę, gdy przełącznik jest ON).")]
    [SerializeField] private bool invertTargets = false;

    [Header("Wygląd")]
    [SerializeField] private SpriteRenderer visualRenderer;
    [SerializeField] private Color offColor = new Color(0.85f, 0.25f, 0.25f, 1f);
    [SerializeField] private Color onColor = new Color(0.25f, 0.9f, 0.35f, 1f);

    [Header("Zdarzenia (Events)")]
    public UnityEvent<bool> onStateChanged;
    public UnityEvent onTurnedOn;
    public UnityEvent onTurnedOff;

    private readonly HashSet<int> _hitArrowIds = new HashSet<int>();
    private float _lastToggleTime = -999f;

    public bool IsOn => isOn;
    public bool RequireRicochetBounce => requireRicochetBounce;
    public bool RequireTrajectoryAim => requireTrajectoryAim;

    private void Reset()
    {
        visualRenderer = GetComponent<SpriteRenderer>();
    }

    private void Awake()
    {
        if (visualRenderer == null) visualRenderer = GetComponent<SpriteRenderer>();
        ApplyStateVisualsAndTargets(invokeEvents: false);
    }

    private void OnValidate()
    {
        if (visualRenderer == null) visualRenderer = GetComponent<SpriteRenderer>();
        if (visualRenderer != null) visualRenderer.color = isOn ? onColor : offColor;
    }

    public ArrowHitBehavior OnArrowHit(ArrowProjectile arrow)
    {
        if (arrow == null) return arrowBehavior;

        int arrowId = arrow.GetInstanceID();
        if (_hitArrowIds.Contains(arrowId)) return ArrowHitBehavior.PassThrough;
        if (Time.time - _lastToggleTime < toggleCooldown) return arrowBehavior;

        // Blokada 1: Wymagane odbicie od lustra (np. zagadka w Galerii Luster).
        if (requireRicochetBounce && arrow.ReflectionCount < minReflectionsRequired)
        {
            _hitArrowIds.Add(arrowId);
            AudioManager.Play(SfxType.ShieldBlock);
            GameParticlesUtility.SpawnDamageSparks(transform.position, new Color(0.55f, 0.85f, 1f, 1f), 7);
            return ArrowHitBehavior.Destroy;
        }

        // Blokada 2: Wymagane celowanie z podglądem trajektorii (blokuje szybkie kliknięcie bez celowania).
        if (requireTrajectoryAim && arrow.LaunchAimSeconds < minAimSecondsRequired)
        {
            _hitArrowIds.Add(arrowId);
            AudioManager.Play(SfxType.ShieldBlock);
            GameParticlesUtility.SpawnDamageSparks(transform.position, new Color(1f, 0.72f, 0.28f, 1f), 6);
            return ArrowHitBehavior.Destroy;
        }

        _hitArrowIds.Add(arrowId);
        _lastToggleTime = Time.time;

        SetState(!isOn);
        return arrowBehavior;
    }

    public void SetState(bool newState)
    {
        if (isOn == newState) return;
        isOn = newState;
        ApplyStateVisualsAndTargets(invokeEvents: true);
    }

    /// <summary>
    /// Odtwarza stan tarczy strzeleckiej z zapisu JSON (bez ponownego przełączania niezależnie zapisanych drzwi).
    /// </summary>
    public void RestoreStateFromSave(bool stateOn)
    {
        isOn = stateOn;
        if (visualRenderer != null) visualRenderer.color = isOn ? onColor : offColor;
    }

    private void ApplyStateVisualsAndTargets(bool invokeEvents)
    {
        if (visualRenderer != null) visualRenderer.color = isOn ? onColor : offColor;

        if (targetsToControl != null)
        {
            bool activeValue = invertTargets ? !isOn : isOn;
            for (int i = 0; i < targetsToControl.Length; i++)
            {
                GameObject target = targetsToControl[i];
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

        if (!invokeEvents) return;

        onStateChanged?.Invoke(isOn);
        if (isOn) onTurnedOn?.Invoke();
        else onTurnedOff?.Invoke();
    }
}
