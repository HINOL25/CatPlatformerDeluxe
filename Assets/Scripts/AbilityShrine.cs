using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Kapliczka / artefakt (Metroidvania), który odblokowuje (lub blokuje) wybraną umiejętność ruchu albo typ strzały.
///
/// JAK DZIAŁA:
/// - Implementuje IInteractable, więc reaguje na przycisk Interakcji (E / Enter / Y na padzie)
///   lub automatycznie po dotknięciu, jeśli zaznaczono 'unlockOnTouch'.
/// - Po aktywacji ustawia odpowiednią flagę na PlayerController / PlayerArrowShooter (dla obu graczy lub tylko jednego).
///
/// JAK EDYTOWAĆ:
/// - Wybierz w polu 'Ability To Unlock', co kapliczka ma odblokować (Dash, DoubleJump, WallJump, konkretna strzała lub AllAbilities).
/// - Odznacz 'Apply To Both Players', jeśli w ko-opie każdy kot ma mieć inne umiejętności (asymetryczny co-op).
/// - Zaznacz 'Unlock On Touch', jeśli nie chcesz wymagać wciśnięcia przycisku Interakcji.
/// - Zaznacz 'Require Both Players Nearby' oraz ustaw 'Both Players Range', jeśli kapliczka zamyka drzwi za graczami —
///   zapobiega to przypadkowemu odcięciu drugiego kota za zamkniętą bramą!
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class AbilityShrine : MonoBehaviour, IInteractable
{
    public enum ShrineAbility
    {
        Dash,
        DoubleJump,
        WallJump,
        HeavyArrow,
        GrappleArrow,
        ArmorPiercingArrow,
        FireArrow,
        AllAbilities
    }

    [Header("Przyznawana umiejętność")]
    [SerializeField] private ShrineAbility abilityToUnlock = ShrineAbility.Dash;

    [Tooltip("True = odblokuj umiejętność; False = zablokuj ją (przydatne np. na starcie etapu).")]
    [SerializeField] private bool grantUnlockState = true;

    [Tooltip("Zastosuj dla obu graczy (P1 i P2) naraz w kooperacji.")]
    [SerializeField] private bool applyToBothPlayers = true;

    [Tooltip("Jeśli true, kapliczka aktywuje się od razu po wejściu w nią (bez naciskania Interakcji).")]
    [SerializeField] private bool unlockOnTouch = false;

    [SerializeField] private bool oneTimeUse = true;

    [Header("Ochrona przed rozdzieleniem graczy (Detection Range)")]
    [Tooltip("Jeśli true, kapliczkę można aktywować dopiero wtedy, gdy OBAJ gracze znajdują się w zasięgu 'Both Players Range' (chroni przed zamknięciem partnera za drzwiami!).")]
    [SerializeField] private bool requireBothPlayersNearby = false;

    [Tooltip("Promień wykrywania obu graczy wokół kapliczki (widoczny jako niebieski okrąg Gizmo).")]
    [Min(1f)]
    [SerializeField] private float bothPlayersRange = 8.5f;

    [Header("Wygląd")]
    [SerializeField] private SpriteRenderer visualRenderer;
    [SerializeField] private Color availableColor = new Color(0.35f, 0.85f, 1f, 1f);
    [SerializeField] private Color usedColor = new Color(0.4f, 0.45f, 0.5f, 0.6f);

    [Header("Zdarzenia (Events)")]
    public UnityEvent<PlayerController> onShrineUsed;

    private bool _hasBeenUsed;

    public string InteractionPrompt
    {
        get
        {
            if (requireBothPlayersNearby && !AreAllPlayersInRange())
            {
                return L.Get("prompt.wait_partner");
            }
            return L.Format("prompt.unlock", FormatAbilityLocalized(abilityToUnlock));
        }
    }

    public bool RequireBothPlayersNearby => requireBothPlayersNearby;
    public float BothPlayersRange => bothPlayersRange;
    public bool HasBeenUsed => _hasBeenUsed;

    /// <summary>
    /// Oznacza kapliczkę jako już aktywowaną podczas wczytywania zapisu JSON (bez dźwięku i banera).
    /// </summary>
    public void MarkUsedFromSave()
    {
        _hasBeenUsed = true;
        UpdateVisual();
    }

    /// <summary>
    /// Sprawdza, czy wszyscy aktywni gracze na scenie znajdują się wewnątrz promienia 'bothPlayersRange'.
    /// </summary>
    public bool AreAllPlayersInRange()
    {
        PlayerController[] allPlayers = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        if (allPlayers.Length == 0) return true;

        float maxDistSq = bothPlayersRange * bothPlayersRange;
        Vector2 center = transform.position;
        for (int i = 0; i < allPlayers.Length; i++)
        {
            if (allPlayers[i] == null || !allPlayers[i].gameObject.activeInHierarchy) continue;
            if (((Vector2)allPlayers[i].transform.position - center).sqrMagnitude > maxDistSq)
            {
                return false;
            }
        }
        return true;
    }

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
        UpdateVisual();
    }

    public bool CanInteract(PlayerController player)
    {
        return !oneTimeUse || !_hasBeenUsed;
    }

    public void Interact(PlayerController player)
    {
        if (!CoopNet.IsAuthoritative) return;
        if (!CanInteract(player) || player == null)
        {
            return;
        }

        if (requireBothPlayersNearby && !AreAllPlayersInRange())
        {
            AudioManager.Play(SfxType.ShieldBlock);
            GameParticlesUtility.SpawnDamageSparks(transform.position, new Color(1f, 0.72f, 0.25f, 1f), 6);
            return;
        }

        if (applyToBothPlayers)
        {
            PlayerController[] allPlayers = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
            for (int i = 0; i < allPlayers.Length; i++)
            {
                ApplyToPlayer(allPlayers[i]);
            }
        }
        else
        {
            ApplyToPlayer(player);
        }

        _hasBeenUsed = true;
        UpdateVisual();
        AudioManager.Play(SfxType.AbilityUnlock);
        GameBannerUI.ShowBanner(L.Format("banner.ability_unlocked_title", FormatAbilityLocalized(abilityToUnlock)), L.Get("banner.ability_unlocked_sub"), new Color(0.38f, 0.92f, 1f, 1f), 3.0f);
        onShrineUsed?.Invoke(player);
        CoopNet.BroadcastEvent(CoopNetEvent.Create(CoopNetEventKind.ShrineClaimed, SaveGameManager.GetPersistentId(transform), (int)abilityToUnlock));
        SaveGameManager.NotifyShrineClaimed(this);
    }

    private static string FormatAbilityLocalized(ShrineAbility ability)
    {
        return L.Get($"ability.{ability}");
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!unlockOnTouch || other == null) return;

        PlayerController player = other.GetComponentInParent<PlayerController>();
        if (player != null) Interact(player);
    }

    private void ApplyToPlayer(PlayerController player)
    {
        if (player == null) return;

        PlayerArrowShooter shooter = player.GetComponent<PlayerArrowShooter>();

        switch (abilityToUnlock)
        {
            case ShrineAbility.Dash:
                player.DashUnlocked = grantUnlockState;
                break;
            case ShrineAbility.DoubleJump:
                player.DoubleJumpEnabled = grantUnlockState;
                break;
            case ShrineAbility.WallJump:
                player.WallJumpUnlocked = grantUnlockState;
                break;
            case ShrineAbility.HeavyArrow:
                if (shooter != null)
                {
                    shooter.SetArrowTypeUnlocked(ArrowType.Heavy, grantUnlockState);
                    if (grantUnlockState) shooter.SetArrowType(ArrowType.Heavy);
                }
                break;
            case ShrineAbility.GrappleArrow:
                if (shooter != null)
                {
                    shooter.SetArrowTypeUnlocked(ArrowType.Grapple, grantUnlockState);
                    if (grantUnlockState) shooter.SetArrowType(ArrowType.Grapple);
                }
                break;
            case ShrineAbility.ArmorPiercingArrow:
                if (shooter != null)
                {
                    shooter.SetArrowTypeUnlocked(ArrowType.ArmorPiercing, grantUnlockState);
                    if (grantUnlockState) shooter.SetArrowType(ArrowType.ArmorPiercing);
                }
                break;
            case ShrineAbility.FireArrow:
                if (shooter != null)
                {
                    shooter.SetArrowTypeUnlocked(ArrowType.Fire, grantUnlockState);
                    if (grantUnlockState) shooter.SetArrowType(ArrowType.Fire);
                }
                break;
            case ShrineAbility.AllAbilities:
                player.DashUnlocked = grantUnlockState;
                player.DoubleJumpEnabled = grantUnlockState;
                player.WallJumpUnlocked = grantUnlockState;
                if (shooter != null)
                {
                    shooter.SetArrowTypeUnlocked(ArrowType.Heavy, grantUnlockState);
                    shooter.SetArrowTypeUnlocked(ArrowType.Grapple, grantUnlockState);
                    shooter.SetArrowTypeUnlocked(ArrowType.ArmorPiercing, grantUnlockState);
                    shooter.SetArrowTypeUnlocked(ArrowType.Fire, grantUnlockState);
                }
                break;
        }
    }

    private void UpdateVisual()
    {
        if (visualRenderer != null)
        {
            visualRenderer.color = _hasBeenUsed && oneTimeUse ? usedColor : availableColor;
        }
    }

    private void OnDrawGizmosSelected()
    {
        if (requireBothPlayersNearby)
        {
            Gizmos.color = new Color(0.25f, 0.88f, 1f, 0.85f);
            Gizmos.DrawWireSphere(transform.position, bothPlayersRange);
        }
    }
}
