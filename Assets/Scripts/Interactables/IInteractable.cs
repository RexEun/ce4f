namespace GahyeonCon.Interactables
{
    public interface IInteractable
    {
        string GetPromptText();
        bool CanInteract();
        void Interact();
    }
}
