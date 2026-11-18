using Traxxer2.Core.Abstractions;

namespace Traxxer2.Services;

/// <summary>Shows alerts on the current window's page. Does nothing if no window is available yet.</summary>
public sealed class MauiDialogService : IDialogService
{
    public async Task ShowAlertAsync(string title, string message, string cancel = "OK")
    {
        var page = Application.Current?.Windows.FirstOrDefault()?.Page;
        if (page is null)
            return;

        await page.DisplayAlertAsync(title, message, cancel);
    }

    public async Task<bool> ShowConfirmationAsync(string title, string message, string accept, string cancel = "Cancel")
    {
        var page = Application.Current?.Windows.FirstOrDefault()?.Page;
        if (page is null)
            return false;

        return await page.DisplayAlertAsync(title, message, accept, cancel);
    }

    public async Task<string?> ShowActionSheetAsync(string title, string cancel, params string[] options)
    {
        var page = Application.Current?.Windows.FirstOrDefault()?.Page;
        if (page is null)
            return null;

        var choice = await page.DisplayActionSheetAsync(title, cancel, null, options);
        return choice == cancel ? null : choice;
    }
}
