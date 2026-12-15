/// <summary>
/// Interfejs dla obiektów świata (Checkpoint, AbilityShrine, InteractableSwitch),
/// z którymi gracz może wejść w interakcję przyciskiem Interakcji (E / Enter / Y na kontrolerze).
///
/// JAK EDYTOWAĆ / ROZSZERZAĆ:
/// - Dodaj ': MonoBehaviour, IInteractable' do dowolnego nowego skryptu (np. NPC, skrzynia, portal),
///   a PlayerController.HandleInteract() automatycznie wykryje go w promieniu 'interactRadius'.
/// </summary>
public interface IInteractable
{
    string InteractionPrompt { get; }
    bool CanInteract(PlayerController player);
    void Interact(PlayerController player);
}
