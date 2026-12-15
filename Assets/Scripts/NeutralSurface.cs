using UnityEngine;

/// <summary>
/// Oznacza twardą/neutralną ścianę, w którą strzały NIE mogą się wbijać.
/// Uwaga: Ponieważ ArrowProjectile domyślnie wymaga komponentu ArrowStickySurface do wbicia strzały,
/// NeutralSurface służy dodatkowo do:
/// 1) wyraźnego wizualnego odróżnienia ścian blokujących (neutralTint),
/// 2) kontrolowania, czy strzała przebijająca (Armor-Piercing) może przelecieć przez tę ścianę (canBePierced).
///
/// JAK EDYTOWAĆ:
/// - Dodaj ten komponent do ściany, która ma blokować zwykłe strzały, ale pozwalać (lub zabraniać) przelotu strzały Armor-Piercing.
/// - Odznacz 'Can Be Pierced', jeśli nawet strzała przebijająca ma się na tej ścianie zatrzymywać.
/// - Odznacz 'Apply Neutral Tint', jeśli używasz własnej tekstury i nie chcesz narzucać koloru z kodu.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class NeutralSurface : MonoBehaviour
{
    [Header("Zachowanie powierzchni")]
    [Tooltip("Jeśli true, strzały przebijające (Armor-Piercing) mogą przelecieć przez tę ścianę.")]
    [SerializeField] private bool canBePierced = true;

    [Tooltip("Opcjonalny ciemny kolor nakładany na Awake, aby odróżnić ścianę neutralną od powierzchni do wbijania strzał.")]
    [SerializeField] private bool applyNeutralTint = true;
    [SerializeField] private Color neutralTint = new Color(0.26f, 0.28f, 0.34f, 1f);

    public bool CanBePierced => canBePierced;

    private void Reset()
    {
        SpriteRenderer sr = GetComponent<SpriteRenderer>();
        if (sr != null && applyNeutralTint)
        {
            sr.color = neutralTint;
        }
    }

    private void Awake()
    {
        if (applyNeutralTint)
        {
            SpriteRenderer sr = GetComponent<SpriteRenderer>();
            if (sr != null)
            {
                sr.color = neutralTint;
            }
        }
    }
}
