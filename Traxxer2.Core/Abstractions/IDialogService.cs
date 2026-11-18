namespace Traxxer2.Core.Abstractions;

public interface IDialogService
{
    Task ShowAlertAsync(string title, string message, string cancel = "OK");

    /// <summary>Asks for confirmation before a destructive action; returns false when cancelled.</summary>
    Task<bool> ShowConfirmationAsync(string title, string message, string accept, string cancel = "Cancel") =>
        Task.FromResult(false);

    /// <summary>Asks the user to pick one of <paramref name="options"/>; returns the chosen one, or null when cancelled.</summary>
    Task<string?> ShowActionSheetAsync(string title, string cancel, params string[] options) =>
        Task.FromResult<string?>(null);
}
