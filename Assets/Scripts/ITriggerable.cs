/// <summary>
/// Wspólny interfejs dla obiektów świata (MovingPlatform, VerticalDoor, CoinPickup),
/// które mogą być włączane i wyłączane przez dowolny trigger (PressurePlate, InteractableSwitch,
/// ArrowToggleTrigger, DualPlayerArrowTrigger).
///
/// JAK EDYTOWAĆ / ROZSZERZAĆ:
/// - Zaimplementuj SetTriggered(bool active) w każdym nowym mechanizmie (np. most zwodzony, wiatrak, spawner),
///   aby móc nim sterować z dowolnej płyty naciskowej, dźwigni czy tarczy strzeleckiej bez pisania dodatkowego kodu.
/// </summary>
public interface ITriggerable
{
    void SetTriggered(bool active);
}
