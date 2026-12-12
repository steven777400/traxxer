using Microsoft.Maui.Storage;

namespace Traxxer2.Core.Tests.Fakes;

/// <summary>In-memory <see cref="IPreferences"/> for unit tests.</summary>
sealed class FakePreferences : IPreferences
{
    readonly Dictionary<(string? SharedName, string Key), object?> _values = [];

    public bool ContainsKey(string key, string? sharedName = null) =>
        _values.ContainsKey((sharedName, key));

    public void Remove(string key, string? sharedName = null) =>
        _values.Remove((sharedName, key));

    public void Clear(string? sharedName = null)
    {
        foreach (var entry in _values.Keys.Where(k => k.SharedName == sharedName).ToArray())
            _values.Remove(entry);
    }

    public void Set<T>(string key, T value, string? sharedName = null) =>
        _values[(sharedName, key)] = value;

    public T Get<T>(string key, T defaultValue, string? sharedName = null) =>
        _values.TryGetValue((sharedName, key), out var value) && value is T typed
            ? typed
            : defaultValue;
}
