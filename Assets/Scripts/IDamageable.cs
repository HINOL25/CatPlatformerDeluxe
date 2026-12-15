using UnityEngine;

/// <summary>
/// Wynik kierunkowego trafienia w obiekt implementujący <see cref="IDamageable"/>.
/// Używany m.in. przez ArrowProjectile do decyzji, czy strzała ma się odbić (Blocked), przelecieć (Ignored) czy zniknąć.
/// </summary>
public enum HitResult
{
    Ignored,
    Blocked,
    Damaged,
    Killed
}

/// <summary>
/// Wspólny interfejs dla przeciwników (np. ShieldedEnemy) oraz zniszczalnych obiektów reagujących na kierunkowe obrażenia.
///
/// JAK EDYTOWAĆ / ROZSZERZAĆ:
/// - Tworząc nowego przeciwnika lub zniszczalną skrzynkę, zaimplementuj ten interfejs (: MonoBehaviour, IDamageable),
///   a wszystkie strzały (ArrowProjectile) automatycznie będą potrafiły zadawać temu obiektowi obrażenia!
/// </summary>
public interface IDamageable
{
    /// <summary>
    /// Zadaje obiektowi kierunkowe obrażenia.
    /// </summary>
    /// <param name="damage">Bazowa wartość obrażeń.</param>
    /// <param name="hitPoint">Punkt trafienia w przestrzeni świata.</param>
    /// <param name="attackDirection">Kierunek lotu ataku (atakujący -> cel) w przestrzeni świata.</param>
    /// <param name="attacker">Opcjonalny obiekt źródłowy (np. strzała lub gracz).</param>
    HitResult TakeHit(float damage, Vector2 hitPoint, Vector2 attackDirection, GameObject attacker = null);
}
