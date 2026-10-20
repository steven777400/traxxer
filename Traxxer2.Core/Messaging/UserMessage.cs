namespace Traxxer2.Core.Messaging;

/// <summary>A title/body pair destined for an alert dialog.</summary>
public sealed record UserMessage(string Title, string Body);
