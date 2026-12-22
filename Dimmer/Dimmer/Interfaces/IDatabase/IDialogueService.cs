namespace Dimmer.Interfaces.IDatabase;
public  interface IDialogueService
{
    Task<bool> ShowConfirmationAsync(string title, string message, string accept, string cancel);

    Task ShowAlertAsync(string title, string message, string accept);
    
}

public class DialogueService : IDialogueService
{
    public async Task<bool> ShowConfirmationAsync(string title, string message, string accept, string cancel)
    {
        return await MainThread.InvokeOnMainThreadAsync(
            () => Shell.Current.DisplayAlertAsync(title, message, accept, cancel));
    }
    public async Task ShowAlertAsync(string title, string message, string accept)
    {
        await Shell.Current.DisplayAlertAsync(title, message, accept);
        // Implementation of the alert dialog
        // This is a placeholder; actual implementation will depend on the UI framework being used.
        await Task.CompletedTask; // Simulate showing the alert
    }
}