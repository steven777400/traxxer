namespace Traxxer2.Core.Abstractions;

public interface IDialogService
{
    Task ShowAlertAsync(string title, string message, string cancel = "OK");
}
