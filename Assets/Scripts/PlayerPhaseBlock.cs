using UnityEngine;

/// <summary>
/// Blok lub bariera zależna od konkretnego gracza (inspiracja: Fireboy & Watergirl z GDD):
/// obsługuje ZARÓWNO platformy, na które może wejść tylko jeden z kotów (Kuro lub Shiro),
/// JAK I collision boxy (bariery/bramki), które blokują drogę jednemu graczowi, a przepuszczają drugiego!
///
/// JAK DZIAŁA:
/// - Na starcie (i po zmianie trybu) wyszukuje wszystkich PlayerController na scenie i ustawia dla każdego z nich
///   Physics2D.IgnoreCollision(thisCollider, playerCollider, ignore) zgodnie z polami 'targetPlayer' i 'blockRole'.
/// - PlayerController.CheckGrounded() oraz CheckWalls() respektują Physics2D.GetIgnoreCollision(),
///   dzięki czemu gracz przelatujący przez cudzą platformę NIE myśli, że stoi na ziemi i NIE może się od niej odbić!
/// - Implementuje ITriggerable: jeśli zaznaczysz 'swapPlayerOnTrigger', dźwignia lub tarcza strzelecka
///   może w trakcie gry zamieniać blok Kuro <-> Shiro!
///
/// JAK EDYTOWAĆ:
/// - Wybierz 'Target Player': Player1_Kuro (Czarny kot) lub Player2_Shiro (Biały kot).
/// - Wybierz 'Block Role':
///   * PlatformForTarget -> TYLKO wybrany gracz może na to wejść (solidne dla niego, drugi spada na wylot).
///   * PassThroughForTarget -> TYLKO wybrany gracz może przez to przejść (przenikalne dla niego, blokuje drogę drugiemu!).
///   * BlockTargetOnly -> Blokuje drogę TYLKO wybranemu graczowi (solidne dla niego, drugi przechodzi swobodnie).
/// - Ustaw 'Arrow Collision Rule', czy strzały mogą przelatywać przez tę barierę (np. 'BlockNonPassableOwnerArrows' albo 'NeverBlock').
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class PlayerPhaseBlock : MonoBehaviour, ITriggerable
{
    public enum TargetPlayer
    {
        Player1_Kuro = 1,
        Player2_Shiro = 2
    }

    public enum BlockRole
    {
        [Tooltip("Platforma: TYLKO wybrany gracz może na nią wejść/stanąć; drugi gracz przelatuje przez nią.")]
        PlatformForTarget,
        [Tooltip("Bariera przepuszczająca: TYLKO wybrany gracz może przez nią przejść; blokuje drogę drugiemu graczowi.")]
        PassThroughForTarget,
        [Tooltip("Bariera blokująca: blokuje drogę TYLKO wybranemu graczowi; drugi gracz przechodzi swobodnie.")]
        BlockTargetOnly
    }

    public enum ArrowRule
    {
        PassAllArrows,
        BlockAllArrows,
        SolidForBlockedPlayerArrowsOnly
    }

    [Header("Konfiguracja gracza i roli")]
    [Tooltip("Który gracz jest właścicielem tego bloku/bariery (1 = Kuro/P1, 2 = Shiro/P2).")]
    [SerializeField] private TargetPlayer targetPlayer = TargetPlayer.Player1_Kuro;

    [Tooltip("Określa, czy obiekt jest platformą dla właściciela, barierą przepuszczającą właściciela, czy barierą blokującą właściciela.")]
    [SerializeField] private BlockRole blockRole = BlockRole.PlatformForTarget;

    [Tooltip("Zasada kolizji strzał z tym obiektem (domyślnie strzały przelatują przez bariery fazowe).")]
    [SerializeField] private ArrowRule arrowRule = ArrowRule.PassAllArrows;

    [Header("Opcjonalne przełączanie triggerem (ITriggerable)")]
    [Tooltip("Jeśli true, aktywacja triggerem zamienia właściciela bloku (Kuro <-> Shiro).")]
    [SerializeField] private bool swapPlayerOnTrigger = true;

    [Header("Wygląd (automatyczne kolory Kuro / Shiro)")]
    [SerializeField] private SpriteRenderer visualRenderer;
    [SerializeField] private bool applyRoleColors = true;
    [SerializeField] private Color kuroPlatformColor = new Color(0.16f, 0.22f, 0.34f, 1f);
    [SerializeField] private Color shiroPlatformColor = new Color(0.92f, 0.89f, 0.78f, 1f);
    [SerializeField] private Color kuroBarrierColor = new Color(0.20f, 0.45f, 0.88f, 0.48f);
    [SerializeField] private Color shiroBarrierColor = new Color(1f, 0.88f, 0.48f, 0.48f);

    private Collider2D _collider;
    private TargetPlayer _initialTargetPlayer;

    public TargetPlayer CurrentTargetPlayer => targetPlayer;
    public BlockRole Role => blockRole;

    private void Reset()
    {
        int groundLayer = LayerMask.NameToLayer("Ground");
        if (groundLayer >= 0 && gameObject.layer == 0)
        {
            gameObject.layer = groundLayer;
        }

        visualRenderer = GetComponent<SpriteRenderer>();
        ApplyVisualColor();
    }

    private void Awake()
    {
        _collider = GetComponent<Collider2D>();
        if (visualRenderer == null) visualRenderer = GetComponent<SpriteRenderer>();
        _initialTargetPlayer = targetPlayer;
        ApplyVisualColor();
    }

    private void Start()
    {
        RefreshPlayerCollisions();
    }

    private void OnValidate()
    {
        if (visualRenderer == null) visualRenderer = GetComponent<SpriteRenderer>();
        ApplyVisualColor();
    }

    /// <summary>
    /// Zwraca true, jeśli ten blok/bariera jest SOLIDNY (blokuje ruch lub pozwala na stanie) dla podanego gracza.
    /// </summary>
    public bool IsSolidForPlayer(PlayerController player)
    {
        if (player == null) return true;
        bool isTarget = player.PlayerNumber == (int)targetPlayer;

        switch (blockRole)
        {
            case BlockRole.PlatformForTarget:
                return isTarget;
            case BlockRole.PassThroughForTarget:
                return !isTarget;
            case BlockRole.BlockTargetOnly:
                return isTarget;
            default:
                return true;
        }
    }

    /// <summary>
    /// Wywoływane przez ArrowProjectile, aby sprawdzić, czy strzała ma zderzać się z tą barierą.
    /// </summary>
    public bool ShouldBlockArrow(ArrowProjectile arrow)
    {
        switch (arrowRule)
        {
            case ArrowRule.PassAllArrows:
                return false;
            case ArrowRule.BlockAllArrows:
                return true;
            case ArrowRule.SolidForBlockedPlayerArrowsOnly:
                return arrow != null && arrow.OwnerPlayer != null && IsSolidForPlayer(arrow.OwnerPlayer);
            default:
                return false;
        }
    }

    public void SetTriggered(bool active)
    {
        if (!swapPlayerOnTrigger)
        {
            gameObject.SetActive(active);
            return;
        }

        targetPlayer = active
            ? (_initialTargetPlayer == TargetPlayer.Player1_Kuro ? TargetPlayer.Player2_Shiro : TargetPlayer.Player1_Kuro)
            : _initialTargetPlayer;

        ApplyVisualColor();
        RefreshPlayerCollisions();
    }

    /// <summary>
    /// Aktualizuje macierz ignorowania kolizji ze wszystkimi graczami na scenie.
    /// </summary>
    public void RefreshPlayerCollisions()
    {
        if (_collider == null) _collider = GetComponent<Collider2D>();
        if (_collider == null) return;

        PlayerController[] players = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        for (int i = 0; i < players.Length; i++)
        {
            PlayerController pc = players[i];
            if (pc == null) continue;

            bool ignore = !IsSolidForPlayer(pc);
            Collider2D[] playerCols = pc.GetComponentsInChildren<Collider2D>(true);
            for (int j = 0; j < playerCols.Length; j++)
            {
                if (playerCols[j] != null && !playerCols[j].isTrigger)
                {
                    Physics2D.IgnoreCollision(_collider, playerCols[j], ignore);
                }
            }
        }
    }

    private void ApplyVisualColor()
    {
        if (!applyRoleColors || visualRenderer == null) return;

        bool isKuro = targetPlayer == TargetPlayer.Player1_Kuro;
        if (blockRole == BlockRole.PlatformForTarget)
        {
            visualRenderer.color = isKuro ? kuroPlatformColor : shiroPlatformColor;
        }
        else
        {
            visualRenderer.color = isKuro ? kuroBarrierColor : shiroBarrierColor;
        }
    }
}
