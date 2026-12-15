using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Oznacza powierzchnię (np. drewnianą ścianę, korek, mech), w którą strzały graczy MOGĄ się wbijać i zostawać jako platformy.
///
/// JAK DZIAŁA:
/// - Skrypt ArrowProjectile sprawdza przy kolizji, czy trafiony obiekt posiada komponent ArrowStickySurface.
/// - Tylko jeśli ten komponent istnieje i ma włączoną opcję 'allowArrowsToStick', strzała wbija się w obiekt
///   (i może służyć jako jednostronna platforma do skakania).
/// - Na wszystkich pozostałych powierzchniach bez tego komponentu strzały NIE wbijają się (odbijają się i znikają).
///
/// JAK EDYTOWAĆ:
/// - Aby pozwolić strzałom wbijać się w dowolną ścianę lub platformę, dodaj ten skrypt do obiektu z Collider2D (Add Component -> ArrowStickySurface).
/// - Jeśli chcesz używać własnej grafiki bez automatycznego przyciemniania/barwienia, odznacz 'Apply Sticky Tint'.
/// - Możesz podpiąć dźwięk lub efekt cząsteczkowy pod zdarzenie 'On Arrow Stuck' w Inspektorze.
/// - Możesz też włączać/wyłączać możliwość wbijania strzał w trakcie gry przez metodę SetAllowArrowsToStick(bool) (np. z triggera).
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class ArrowStickySurface : MonoBehaviour
{
    [Header("Ustawienia wbijania strzał")]
    [Tooltip("Jeśli zaznaczone, strzały wbijają się w tę powierzchnię i zostają na niej.")]
    [SerializeField] private bool allowArrowsToStick = true;

    [Tooltip("Czy strzała z linką (Grapple) może zaczepić się o tę powierzchnię.")]
    [SerializeField] private bool allowGrappleAttach = true;

    [Tooltip("Jeśli zaznaczone, strzała przebijająca (Armor-Piercing) może przelecieć przez tę powierzchnię przed wbiciem.")]
    [SerializeField] private bool allowArmorPiercingThrough = true;

    [Header("Wygląd (opcjonalny wyróżnik wizualny)")]
    [Tooltip("Automatycznie nadaje obiektowi kolor drewna/korka na starcie, aby gracz odróżnił ściany do wbijania strzał.")]
    [SerializeField] private bool applyStickyTint = true;

    [Tooltip("Kolor stosowany na SpriteRendererze, gdy Apply Sticky Tint jest włączone.")]
    [SerializeField] private Color stickyTint = new Color(0.76f, 0.54f, 0.30f, 1f);

    [Header("Zdarzenia (Events)")]
    [Tooltip("Wywoływane w momencie wbicia się strzały w tę powierzchnię (można podpiąć dźwięk/cząsteczki).")]
    public UnityEvent<ArrowProjectile> onArrowStuck;

    public bool AllowArrowsToStick => allowArrowsToStick;
    public bool AllowGrappleAttach => allowGrappleAttach;
    public bool AllowArmorPiercingThrough => allowArmorPiercingThrough;

    private void Reset()
    {
        // Przy dodaniu komponentu w Edytorze ustawiamy warstwę Ground (jeśli obiekt był na Default),
        // żeby strzały i gracze poprawnie z nim kolidowali.
        int groundLayer = LayerMask.NameToLayer("Ground");
        if (groundLayer >= 0 && gameObject.layer == 0)
        {
            gameObject.layer = groundLayer;
        }

        ApplyVisualTint();
    }

    private void Awake()
    {
        ApplyVisualTint();
    }

    private void OnValidate()
    {
        ApplyVisualTint();
    }

    /// <summary>
    /// Pozwala dynamicznie włączać/wyłączać wbijanie strzał w trakcie rozgrywki (np. przez dźwignię).
    /// </summary>
    public void SetAllowArrowsToStick(bool allow)
    {
        allowArrowsToStick = allow;
    }

    /// <summary>
    /// Wywoływane przez ArrowProjectile w momencie wbicia strzały w tę powierzchnię.
    /// </summary>
    public void NotifyArrowStuck(ArrowProjectile arrow)
    {
        onArrowStuck?.Invoke(arrow);
    }

    private void ApplyVisualTint()
    {
        if (!applyStickyTint)
        {
            return;
        }

        SpriteRenderer sr = GetComponent<SpriteRenderer>();
        if (sr != null)
        {
            sr.color = stickyTint;
        }
    }
}
