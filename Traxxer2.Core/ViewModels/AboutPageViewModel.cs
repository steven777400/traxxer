using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Maui.ApplicationModel;
using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Messaging;
using Traxxer2.Core.Navigation;

namespace Traxxer2.Core.ViewModels;

/// <summary>
/// View model for the About page, opened from the menu. Exposes the app's version, brief description, AI-generated
/// notice, and links to the GitHub repository, privacy policy, and contact email. Knows nothing about MAUI controls;
/// navigation goes through <see cref="INavigationService"/> and external links through <see cref="ILauncher"/>.
/// Must be used from the UI thread.
/// </summary>
public sealed partial class AboutPageViewModel : ObservableObject
{
    static readonly Uri GitHubUri = new(AboutMessages.GitHubUrl);
    static readonly Uri PrivacyPolicyUri = new(AboutMessages.PrivacyPolicyUrl);
    static readonly Uri ContactEmailUri = new($"mailto:{AboutMessages.ContactEmail}");

    readonly INavigationService _navigation;
    readonly ILauncher _launcher;
    readonly IDialogService _dialogs;

    bool _isNavigating;

    public AboutPageViewModel(
        INavigationService navigation,
        IAppInfo appInfo,
        ILauncher launcher,
        IDialogService dialogs)
    {
        ArgumentNullException.ThrowIfNull(navigation);
        ArgumentNullException.ThrowIfNull(appInfo);
        ArgumentNullException.ThrowIfNull(launcher);
        ArgumentNullException.ThrowIfNull(dialogs);

        _navigation = navigation;
        _launcher = launcher;
        _dialogs = dialogs;

        AppName = string.IsNullOrWhiteSpace(appInfo.Name) ? "Traxxer" : appInfo.Name;
        VersionText = FormatVersion(appInfo.VersionString, appInfo.BuildString);
    }

    /// <summary>The application display name.</summary>
    public string AppName { get; }

    /// <summary>Formatted version string, for example "Version 2026.12.11 (build 1021742)".</summary>
    public string VersionText { get; }

    /// <summary>Brief summary of what the app does.</summary>
    public string Description => AboutMessages.Description;

    /// <summary>Statement noting that the app is AI generated.</summary>
    public string AiGeneratedNotice => AboutMessages.AiGeneratedNotice;

    /// <summary>Display URL for the project's GitHub page.</summary>
    public string GitHubUrl => AboutMessages.GitHubUrl;

    /// <summary>Display URL for the privacy policy.</summary>
    public string PrivacyPolicyUrl => AboutMessages.PrivacyPolicyUrl;

    /// <summary>Contact email address.</summary>
    public string ContactEmail => AboutMessages.ContactEmail;

    /// <summary>Map data attribution text.</summary>
    public string Attribution => AboutMessages.Attribution;

    /// <summary>Closes the About page, returning to the page it was opened from.</summary>
    [RelayCommand]
    async Task CloseAsync()
    {
        if (_isNavigating)
            return;

        _isNavigating = true;
        try
        {
            await _navigation.NavigateToAsync(AppRoutes.Back);
        }
        finally
        {
            _isNavigating = false;
        }
    }

    /// <summary>Opens the project's GitHub repository in an external app.</summary>
    [RelayCommand]
    Task OpenGitHubAsync() => OpenUriAsync(GitHubUri, GitHubUrl);

    /// <summary>Opens the privacy policy page in an external app.</summary>
    [RelayCommand]
    Task OpenPrivacyPolicyAsync() => OpenUriAsync(PrivacyPolicyUri, PrivacyPolicyUrl);

    /// <summary>Opens the contact email address in an email app.</summary>
    [RelayCommand]
    Task OpenContactEmailAsync() => OpenUriAsync(ContactEmailUri, ContactEmail);

    async Task OpenUriAsync(Uri uri, string displayTarget)
    {
        bool opened;
        try
        {
            opened = await _launcher.TryOpenAsync(uri);
        }
        catch
        {
            opened = false;
        }

        if (!opened)
        {
            var message = AboutMessages.LinkOpenFailed(displayTarget);
            await _dialogs.ShowAlertAsync(message.Title, message.Body);
        }
    }

    static string FormatVersion(string? version, string? build)
    {
        var hasVersion = !string.IsNullOrWhiteSpace(version);
        var hasBuild = !string.IsNullOrWhiteSpace(build);

        return (hasVersion, hasBuild) switch
        {
            (true, true) => $"Version {version} (build {build})",
            (true, false) => $"Version {version}",
            (false, true) => $"Build {build}",
            _ => "Version unknown",
        };
    }
}
