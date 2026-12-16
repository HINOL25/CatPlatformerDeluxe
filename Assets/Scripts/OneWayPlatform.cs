using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Platforma jednostronna (One-Way Platform): pozwala postaciom swobodnie wskakiwać na nią OD DOŁU
/// (bez uderzania w nią głową) i bezpiecznie lądować na jej górnej krawędzi.
/// Opcjonalnie pozwala również zeskoczyć w dół przez platformę (klawisz S / Strzałka w dół / Gałka w dół),
/// przepuszcza strzały wystrzeliwane od dołu w górę oraz może być włączana/wyłączana dowolnym triggerem (ITriggerable)!
///
/// JAK DZIAŁA:
/// - Automatycznie konfiguruje komponent PlatformEffector2D (useOneWay = true, surfaceArc = 160°),
///   podpina kolider (usedByEffector = true) i ustawia warstwę Ground, aby PlayerController wykrywał ją jako podłoże.
/// - PlayerController.CheckGrounded() automatycznie ignoruje platformy z effectorami podczas wznoszenia (vel.y > 0.05),
///   a CheckWalls() pomija je przy ślizgu po ścianach, dzięki czemu gracz nigdy nie zahacza o krawędź.
/// - Zeskakiwanie w dół (Drop Through): gdy gracz stoi na tej platformie, nie celuje łukiem i wciśnie kierunek w dół
///   (S / Strzałka w dół / Gałka w dół), kolizja z tą platformą jest chwilowo wyłączana na 'dropThroughDuration' (0.28s).
/// - Opcjonalny Trigger (ITriggerable): gdy 'requireTrigger = false' (domyślnie), platforma działa cały czas.
///   Gdy zaznaczysz 'requireTrigger = true', platforma startuje wyłączona (kolizja OFF + półprzezroczysty zarys
///   lub całkowite ukrycie) i pojawia się po aktywacji przez PressurePlate, InteractiveLever, ArrowToggleTrigger
///   lub DualPlayerArrowTrigger!
/// - Implementuje INetSyncable i respektuje CoopNet.IsAuthoritative (gotowe pod Steam Remote Play Together / Netcode).
/// - Współpracuje z PlayerPhaseBlock (po zakończeniu zeskoku przywraca poprawną maskę Kuro/Shiro)
///   oraz z MovingPlatform (możesz połączyć oba skrypty na jednym obiekcie!).
///
/// JAK EDYTOWAĆ:
/// - Dodaj ten skrypt do dowolnej platformy z Collider2D (lub użyj prefaba Assets/Prefabs/Mechanisms/OneWayPlatform.prefab).
/// - Aby platforma pojawiała się dopiero po aktywacji triggerem: zaznacz 'Require Trigger' i przeciągnij tę platformę
///   na listę celów w PressurePlate / InteractiveLever / ArrowToggleTrigger / DualPlayerArrowTrigger.
/// - Zaznacz 'Hide Completely When Disabled', jeśli nieaktywna platforma ma być w 100% niewidoczna zamiast półprzezroczystego ducha.
/// - Zaznacz 'Invert Trigger', jeśli trigger ma WYŁĄCZAĆ platformę zamiast ją włączać.
/// - Odznacz 'Allow Drop Through', jeśli chcesz, aby gracz mógł wskakiwać od dołu, ale NIE mógł zeskakiwać w dół.
/// </summary>
[RequireComponent(typeof(Collider2D), typeof(PlatformEffector2D))]
public class OneWayPlatform : MonoBehaviour, ITriggerable, INetSyncable
{
    [Header("Ustawienia platformy jednostronnej")]
    [Tooltip("Kąt górnej powierzchni platformy traktowany jako solidne podłoże (domyślnie 160°).")]
    [Range(60f, 180f)]
    [SerializeField] private float surfaceArc = 160f;

    [Tooltip("Automatycznie ustawia warstwę Ground, jeśli obiekt był na Default (wymagane do skakania).")]
    [SerializeField] private bool autoSetGroundLayer = true;

    [Tooltip("Jeśli true, strzały wystrzelone w górę (vel.y > 0) przelatują przez platformę od dołu zamiast się na niej rozbijać.")]
    [SerializeField] private bool arrowsPassThroughFromBelow = true;

    [Header("Zeskakiwanie w dół (Drop Through)")]
    [Tooltip("Pozwala graczowi stojącemu na platformie zeskoczyć przez nią w dół (S / Strzałka w dół / Gałka w dół).")]
    [SerializeField] private bool allowDropThrough = true;

    [Tooltip("Próg wychylenia w dół (np. -0.65 dla gałki / -1 dla klawiatury) aktywujący zeskoczenie.")]
    [Range(0.2f, 0.95f)]
    [SerializeField] private float dropInputThreshold = 0.65f;

    [Tooltip("Czas (w sekundach) chwilowego ignorowania kolizji podczas spadania przez platformę.")]
    [Min(0.1f)]
    [SerializeField] private float dropThroughDuration = 0.28f;

    [Header("Aktywacja triggerem (opcjonalnie — domyślnie wyłączona)")]
    [Tooltip("Jeśli false (domyślnie), platforma działa cały czas bez triggera. Jeśli true, włącza się po sygnale ITriggerable.")]
    [SerializeField] private bool requireTrigger = false;

    [Tooltip("Odwraca działanie triggera (gdy Require Trigger = true, platforma startuje włączona, a trigger ją wyłącza).")]
    [SerializeField] private bool invertTrigger = false;

    [Tooltip("Gdy true, nieaktywna platforma jest całkowicie niewidoczna; gdy false, zostaje delikatny półprzezroczysty obrys.")]
    [SerializeField] private bool hideCompletelyWhenDisabled = false;

    [Tooltip("Przezroczystość nieaktywnej platformy (gdy Hide Completely When Disabled = false).")]
    [Range(0f, 0.6f)]
    [SerializeField] private float disabledAlpha = 0.22f;

    [Tooltip("Szybkość płynnego pojawiania się i zanikania platformy przy zmianie stanu triggera.")]
    [Min(1f)]
    [SerializeField] private float fadeSpeed = 12f;

    [Header("Stan w trakcie gry (tylko do odczytu)")]
    [SerializeField] private bool isPlatformActive = true;

    private Collider2D _collider;
    private PlatformEffector2D _effector;
    private PlayerPhaseBlock _phaseBlock;
    private SpriteRenderer[] _renderers;
    private Color[] _baseColors;
    private float _currentAlphaFactor = 1f;

    private readonly Collider2D[] _standingHits = new Collider2D[8];
    private readonly HashSet<int> _droppingPlayerIds = new HashSet<int>();

    public bool ArrowsPassThroughFromBelow => arrowsPassThroughFromBelow;
    public bool RequireTrigger
    {
        get => requireTrigger;
        set
        {
            requireTrigger = value;
            ApplyActiveState(ComputeInitialActiveState(), instant: true, playAudio: false);
        }
    }
    public bool IsPlatformActive => isPlatformActive;

    public string NetPersistentId => $"OneWayPlatform_{gameObject.name}_{Mathf.RoundToInt(transform.position.x * 10f)}_{Mathf.RoundToInt(transform.position.y * 10f)}";

    private void Reset()
    {
        ConfigureComponents();
    }

    private void Awake()
    {
        ConfigureComponents();
        _phaseBlock = GetComponent<PlayerPhaseBlock>();
        CacheRenderers();
        ApplyActiveState(ComputeInitialActiveState(), instant: true, playAudio: false);
    }

    private void OnValidate()
    {
        surfaceArc = Mathf.Clamp(surfaceArc, 60f, 180f);
        dropThroughDuration = Mathf.Max(0.1f, dropThroughDuration);
        disabledAlpha = Mathf.Clamp(disabledAlpha, 0f, 0.6f);
        fadeSpeed = Mathf.Max(1f, fadeSpeed);
        if (_effector == null) _effector = GetComponent<PlatformEffector2D>();
        if (_effector != null) _effector.surfaceArc = surfaceArc;
        if (!Application.isPlaying)
        {
            isPlatformActive = ComputeInitialActiveState();
        }
    }

    private void Update()
    {
        if (!requireTrigger && _currentAlphaFactor >= 0.999f) return;

        float targetAlpha = isPlatformActive ? 1f : (hideCompletelyWhenDisabled ? 0f : disabledAlpha);
        if (Mathf.Abs(_currentAlphaFactor - targetAlpha) > 0.002f)
        {
            _currentAlphaFactor = Mathf.MoveTowards(_currentAlphaFactor, targetAlpha, fadeSpeed * Time.deltaTime);
            ApplyRendererAlpha(_currentAlphaFactor);
        }
    }

    /// <summary>
    /// Interfejs ITriggerable: wywoływany przez PressurePlate, InteractiveLever, ArrowToggleTrigger, DualPlayerArrowTrigger.
    /// Jeśli Require Trigger jest wyłączone, platforma ignoruje trigger i zawsze pozostaje aktywna.
    /// </summary>
    public void SetTriggered(bool active)
    {
        if (!requireTrigger) return;
        if (!CoopNet.IsAuthoritative) return;

        bool nextActive = invertTrigger ? !active : active;
        if (nextActive == isPlatformActive) return;

        ApplyActiveState(nextActive, instant: false, playAudio: true);
        CoopNet.BroadcastEvent(CoopNetEvent.Create(CoopNetEventKind.SwitchToggled, NetPersistentId, nextActive ? 1 : 0));
    }

    public string CaptureNetState() => isPlatformActive ? "1" : "0";

    public void ApplyNetState(string statePayload)
    {
        bool nextActive = statePayload == "1";
        ApplyActiveState(nextActive, instant: false, playAudio: false);
    }

    private bool ComputeInitialActiveState()
    {
        if (!requireTrigger) return true;
        return invertTrigger;
    }

    private void CacheRenderers()
    {
        _renderers = GetComponentsInChildren<SpriteRenderer>(true);
        _baseColors = new Color[_renderers.Length];
        for (int i = 0; i < _renderers.Length; i++)
        {
            _baseColors[i] = _renderers[i] != null ? _renderers[i].color : Color.white;
        }
    }

    private void ApplyActiveState(bool active, bool instant, bool playAudio)
    {
        isPlatformActive = active;

        if (_collider != null) _collider.enabled = active;
        if (_effector != null) _effector.enabled = active;

        if (active && _phaseBlock != null)
        {
            _phaseBlock.RefreshPlayerCollisions();
        }

        if (instant)
        {
            _currentAlphaFactor = active ? 1f : (hideCompletelyWhenDisabled ? 0f : disabledAlpha);
            ApplyRendererAlpha(_currentAlphaFactor);
        }

        if (playAudio && Application.isPlaying)
        {
            AudioManager.Play(SfxType.TriggerActivate, 0.55f, active ? 1.15f : 0.85f);
        }
    }

    private void ApplyRendererAlpha(float alphaFactor)
    {
        if (_renderers == null || _baseColors == null) return;
        bool visible = !hideCompletelyWhenDisabled || alphaFactor > 0.01f;

        for (int i = 0; i < _renderers.Length; i++)
        {
            SpriteRenderer sr = _renderers[i];
            if (sr == null) continue;
            // Pomijamy opcjonalne tło etykiety WorldObjectLabel
            if (sr.gameObject.name.StartsWith("Label_")) continue;

            sr.enabled = visible;
            Color c = _baseColors[i];
            c.a = _baseColors[i].a * alphaFactor;
            sr.color = c;
        }
    }

    private void ConfigureComponents()
    {
        _collider = GetComponent<Collider2D>();
        _effector = GetComponent<PlatformEffector2D>();

        if (autoSetGroundLayer && gameObject.layer == 0)
        {
            int groundLayer = LayerMask.NameToLayer("Ground");
            if (groundLayer >= 0) gameObject.layer = groundLayer;
        }

        if (_collider != null)
        {
            _collider.isTrigger = false;
            _collider.usedByEffector = true;
        }

        if (_effector != null)
        {
            _effector.useOneWay = true;
            _effector.useOneWayGrouping = true;
            _effector.surfaceArc = surfaceArc;
            _effector.useSideBounce = false;
            _effector.useSideFriction = false;
            _effector.useColliderMask = true;
            _effector.colliderMask = ~0;
        }
    }

    private void FixedUpdate()
    {
        if (!isPlatformActive || !allowDropThrough || _collider == null) return;

        // Sprawdzamy graczy stojących bezpośrednio na górnej krawędzi tej platformy.
        Bounds b = _collider.bounds;
        Vector2 checkCenter = new Vector2(b.center.x, b.max.y + 0.08f);
        Vector2 checkSize = new Vector2(Mathf.Max(0.1f, b.size.x - 0.04f), 0.18f);

        ContactFilter2D filter = new ContactFilter2D
        {
            useLayerMask = false,
            useTriggers = false
        };

        int count = Physics2D.OverlapBox(checkCenter, checkSize, 0f, filter, _standingHits);
        for (int i = 0; i < count; i++)
        {
            Collider2D hit = _standingHits[i];
            if (hit == null || hit == _collider) continue;

            PlayerController player = hit.GetComponentInParent<PlayerController>();
            if (player == null || player.IsMovementLocked || player.IsDowned || !player.IsGrounded) continue;

            int pid = player.GetInstanceID();
            if (_droppingPlayerIds.Contains(pid)) continue;

            // Sprawdzamy, czy gracz naciska kierunek w dół (S / Strzałka w dół / Gałka w dół).
            Vector2 moveInput = player.GetMovementInputVector();
            if (moveInput.y <= -dropInputThreshold)
            {
                StartCoroutine(DropThroughCoroutine(player, pid));
            }
        }
    }

    private IEnumerator DropThroughCoroutine(PlayerController player, int playerId)
    {
        _droppingPlayerIds.Add(playerId);

        Collider2D[] playerCols = player.GetComponentsInChildren<Collider2D>(true);
        for (int i = 0; i < playerCols.Length; i++)
        {
            if (playerCols[i] != null && !playerCols[i].isTrigger)
            {
                Physics2D.IgnoreCollision(_collider, playerCols[i], true);
            }
        }

        // Delikatny impuls w dół zapewnia natychmiastowe, responsywne zejście z platformy.
        Rigidbody2D rb = player.GetComponent<Rigidbody2D>();
        if (rb != null && rb.linearVelocity.y >= -0.5f)
        {
            rb.linearVelocity = new Vector2(rb.linearVelocity.x, -1.8f);
        }

        yield return new WaitForSeconds(dropThroughDuration);

        if (this != null && _collider != null && player != null)
        {
            if (_phaseBlock != null)
            {
                // Jeśli platforma jest jednocześnie PlayerPhaseBlock (Kuro/Shiro), przywracamy regułę fazową!
                _phaseBlock.RefreshPlayerCollisions();
            }
            else
            {
                for (int i = 0; i < playerCols.Length; i++)
                {
                    if (playerCols[i] != null && !playerCols[i].isTrigger)
                    {
                        Physics2D.IgnoreCollision(_collider, playerCols[i], false);
                    }
                }
            }
        }

        _droppingPlayerIds.Remove(playerId);
    }

    private void OnDrawGizmosSelected()
    {
        Collider2D col = GetComponent<Collider2D>();
        if (col == null) return;

        Bounds b = col.bounds;
        Gizmos.color = new Color(0.35f, 1f, 0.75f, 0.9f);
        // Zielono-miętowa linia na górze + strzałka w górę oznaczająca kierunek przejścia od dołu.
        Gizmos.DrawLine(new Vector3(b.min.x, b.max.y + 0.04f, 0f), new Vector3(b.max.x, b.max.y + 0.04f, 0f));
        Vector3 mid = new Vector3(b.center.x, b.min.y - 0.15f, 0f);
        Gizmos.DrawLine(mid, mid + Vector3.up * (b.size.y + 0.45f));
    }
}
