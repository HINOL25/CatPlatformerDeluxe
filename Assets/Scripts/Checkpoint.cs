using System;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Punkt kontrolny (Checkpoint), który zapisuje pozycję odrodzenia graczy (i opcjonalnie leczy ich przy aktywacji).
///
/// JAK DZIAŁA:
/// - Gracz może aktywować checkpoint wchodząc w jego kolider (gdy 'activateOnTouch' == true)
///   lub naciskając przycisk Interakcji (E / Enter / Y na padzie).
/// - Statyczna właściwość ActiveCheckpoint przechowuje ostatnio aktywowany checkpoint na scenie.
/// - Gdy KTÓRYKOLWIEK z graczy zginie (PlayerVitals.TakeDamage -> HP <= 0) lub gracz wybierze
///   "Return to Checkpoint" w menu pauzy, metoda RespawnAllPlayersToActiveCheckpoint()
///   przenosi OBU graczy do aktywnego checkpointu z lekkim rozsunięciem poziomym ('coopRespawnSpacing'),
///   aby nie blokowali się nawzajem w tym samym punkcie.
/// - Jeśli żaden checkpoint nie był jeszcze aktywowany, każdy gracz wraca na swoją pozycję startową z początku sceny.
///
/// JAK EDYTOWAĆ:
/// - Ustaw obiekt Checkpoint w wybranym miejscu na poziomie i dopasuj 'Respawn Offset' (np. Y = 0.5, by gracze stali nad ziemią).
/// - Zmień 'Coop Respawn Spacing', aby dostosować odstęp między P1 i P2 po wspólnym odrodzeniu.
/// - Zmień kolory 'Inactive Color' / 'Active Color' lub podepnij animację/dźwięk pod 'On Checkpoint Activated'.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class Checkpoint : MonoBehaviour, IInteractable
{
    public static Checkpoint ActiveCheckpoint { get; private set; }

    /// <summary>
    /// Zdarzenie wywoływane PO przeniesieniu WSZYSTKICH graczy na checkpoint (np. po śmierci obu lub wyborze opcji w pauzie).
    /// Subskrybowane m.in. przez TwinPhaseBoss i CameraLockZone do czystego resetu areny.
    /// </summary>
    public static event Action OnAllPlayersRespawnedAtCheckpoint;

    [Header("Ustawienia Checkpointu")]
    [Tooltip("Czy aktywować checkpoint automatycznie po wejściu gracza w jego trigger.")]
    [SerializeField] private bool activateOnTouch = true;

    [Tooltip("Jeśli true, aktywacja zapisuje ten checkpoint dla obu graczy naraz.")]
    [SerializeField] private bool updateBothPlayers = true;

    [Tooltip("Jeśli true, aktywacja checkpointu leczy graczy do pełnego HP.")]
    [SerializeField] private bool healPlayersOnActivate = true;

    [Tooltip("Przesunięcie punktu odrodzenia względem środka obiektu Checkpoint.")]
    [SerializeField] private Vector3 respawnOffset = new Vector3(0f, 0.5f, 0f);

    [Tooltip("Poziomy odstęp między P1 i P2 podczas wspólnego odrodzenia przy tym checkpoincie.")]
    [Min(0f)]
    [SerializeField] private float coopRespawnSpacing = 0.9f;

    [Header("Wygląd")]
    [SerializeField] private SpriteRenderer visualRenderer;
    [SerializeField] private Color inactiveColor = new Color(0.5f, 0.55f, 0.65f, 1f);
    [SerializeField] private Color activeColor = new Color(0.3f, 1f, 0.55f, 1f);

    [Header("Zdarzenia (Events)")]
    public UnityEvent onCheckpointActivated;

    public string InteractionPrompt => L.Get("prompt.checkpoint");
    public Vector3 RespawnWorldPosition => transform.position + respawnOffset;
    public float CoopRespawnSpacing => coopRespawnSpacing;

    private void Reset()
    {
        Collider2D col = GetComponent<Collider2D>();
        if (col != null) col.isTrigger = true;
        visualRenderer = GetComponent<SpriteRenderer>();
    }

    private void Awake()
    {
        Collider2D col = GetComponent<Collider2D>();
        if (col != null) col.isTrigger = true;
        if (visualRenderer == null) visualRenderer = GetComponent<SpriteRenderer>();
        RefreshVisual();
    }

    private void OnDestroy()
    {
        // Czyścimy referencję statyczną przy przeładowaniu sceny lub zniszczeniu obiektu.
        if (ActiveCheckpoint == this)
        {
            ActiveCheckpoint = null;
        }
    }

    public bool CanInteract(PlayerController player)
    {
        return player != null;
    }

    public void Interact(PlayerController player)
    {
        Activate(player);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!activateOnTouch || other == null)
        {
            return;
        }

        PlayerController player = other.GetComponentInParent<PlayerController>();
        if (player != null)
        {
            Activate(player);
        }
    }

    public void Activate(PlayerController triggeringPlayer = null)
    {
        if (!CoopNet.IsAuthoritative) return;

        Checkpoint previous = ActiveCheckpoint;
        ActiveCheckpoint = this;

        if (previous != null && previous != this)
        {
            previous.RefreshVisual();
        }

        if (updateBothPlayers)
        {
            PlayerVitals[] allVitals = FindObjectsByType<PlayerVitals>(FindObjectsSortMode.None);
            for (int i = 0; i < allVitals.Length; i++)
            {
                Vector3 slotPos = ComputePlayerSlotPosition(allVitals[i], i, allVitals.Length);
                allVitals[i].SetCheckpoint(slotPos);
                if (healPlayersOnActivate)
                {
                    allVitals[i].Heal(allVitals[i].MaxHealth);
                }
                allVitals[i].RestoreRevives();
            }
        }
        else if (triggeringPlayer != null)
        {
            PlayerVitals vitals = triggeringPlayer.GetComponent<PlayerVitals>();
            if (vitals != null)
            {
                vitals.SetCheckpoint(RespawnWorldPosition);
                if (healPlayersOnActivate)
                {
                    vitals.Heal(vitals.MaxHealth);
                }
                vitals.RestoreRevives();
            }
        }

        RefreshVisual();
        AudioManager.Play(SfxType.CheckpointActivate);
        onCheckpointActivated?.Invoke();
        CoopNet.BroadcastEvent(CoopNetEvent.Create(CoopNetEventKind.CheckpointActivated, SaveGameManager.GetPersistentId(transform)));
        SaveGameManager.NotifyCheckpointActivated(this);
    }

    /// <summary>
    /// Przywraca aktywny checkpoint podczas wczytywania zapisu JSON (bez dźwięku i ponownego auto-zapisu).
    /// </summary>
    public void ActivateFromSave()
    {
        Checkpoint previous = ActiveCheckpoint;
        ActiveCheckpoint = this;
        if (previous != null && previous != this) previous.RefreshVisual();

        PlayerVitals[] allVitals = FindObjectsByType<PlayerVitals>(FindObjectsSortMode.None);
        for (int i = 0; i < allVitals.Length; i++)
        {
            Vector3 slotPos = ComputePlayerSlotPosition(allVitals[i], i, allVitals.Length);
            allVitals[i].SetCheckpoint(slotPos);
        }
        RefreshVisual();
    }

    /// <summary>
    /// Resetuje wszystkich graczy na scenie do ostatniego aktywnego checkpointu
    /// (albo do ich pozycji startowych, jeśli żaden checkpoint nie został jeszcze dotknięty).
    /// </summary>
    public static void RespawnAllPlayersToActiveCheckpoint()
    {
        PlayerVitals[] allVitals = FindObjectsByType<PlayerVitals>(FindObjectsSortMode.None);
        for (int i = 0; i < allVitals.Length; i++)
        {
            PlayerVitals vitals = allVitals[i];
            if (vitals == null) continue;

            if (ActiveCheckpoint != null)
            {
                Vector3 slotPos = ActiveCheckpoint.ComputePlayerSlotPosition(vitals, i, allVitals.Length);
                vitals.SetCheckpoint(slotPos);
                vitals.RespawnAt(slotPos);
            }
            else
            {
                vitals.Respawn();
            }
        }

        OnAllPlayersRespawnedAtCheckpoint?.Invoke();
        SaveGameManager.NotifyPartyRespawnedFromDeath();
    }

    /// <summary>
    /// Rozsuwa P1 i P2 lekko w lewo/prawo wokół punktu checkpointu, aby nie nachodzili na siebie po odrodzeniu.
    /// </summary>
    private Vector3 ComputePlayerSlotPosition(PlayerVitals vitals, int fallbackIndex, int totalPlayers)
    {
        Vector3 basePos = RespawnWorldPosition;
        if (totalPlayers <= 1 || coopRespawnSpacing <= 0.001f)
        {
            return basePos;
        }

        PlayerController pc = vitals != null ? vitals.GetComponent<PlayerController>() : null;
        float sideSign;
        if (pc != null)
        {
            sideSign = pc.PlayerNumber == 1 ? -0.5f : 0.5f;
        }
        else
        {
            sideSign = (fallbackIndex % 2 == 0) ? -0.5f : 0.5f;
        }

        return basePos + new Vector3(sideSign * coopRespawnSpacing, 0f, 0f);
    }

    private void RefreshVisual()
    {
        if (visualRenderer != null)
        {
            visualRenderer.color = ActiveCheckpoint == this ? activeColor : inactiveColor;
        }
    }
}
