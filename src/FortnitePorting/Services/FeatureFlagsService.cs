using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using Serilog;

namespace FortnitePorting.Services;

public partial class FeatureFlagEntry(Type targetType, object? defaultValue) : ObservableObject
{
    public Type TargetType { get; } = targetType;
    public object? DefaultValue { get; } = defaultValue;

    [ObservableProperty] private object? _value = defaultValue;
}

public class FeatureFlagsService(APIService api) : IService
{
    private Dictionary<string, string> _flags = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<(string Key, Type Type, object? DefaultValue), FeatureFlagEntry> _entries = new();

    public IReadOnlyDictionary<string, string> Flags => _flags;

    public Task Initialize() => RefreshAsync();

    public async Task RefreshAsync()
    {
        try
        {
            var response = await api.FortnitePorting.FeatureFlags();
            if (response?.Flags is not { } flags)
                return;

            _flags = new Dictionary<string, string>(flags, StringComparer.OrdinalIgnoreCase);

            await TaskService.RunDispatcherAsync(() =>
            {
                foreach (var ((key, type, defaultValue), entry) in _entries)
                    entry.Value = TryConvert(key, type, out var converted) ? converted : defaultValue;
            });
        }
        catch (Exception e)
        {
            Log.Warning(e, "Failed to fetch feature flags");
        }
    }

    public FeatureFlagEntry GetEntry(string key, Type targetType, object? defaultValue = null)
    {
        var resolvedDefault = ConvertDefault(defaultValue, targetType);
        return _entries.GetOrAdd((key.ToLowerInvariant(), targetType, resolvedDefault), k =>
            new FeatureFlagEntry(k.Type, k.DefaultValue)
            {
                Value = TryConvert(k.Key, k.Type, out var converted) ? converted : k.DefaultValue
            });
    }
    
    public T Get<T>(string key, T defaultValue = default!) => TryGet<T>(key, out var value) ? value : defaultValue;

    public bool TryGet<T>(string key, out T value)
    {
        if (TryConvert(key, typeof(T), out var converted) && converted is T typed)
        {
            value = typed;
            return true;
        }

        value = default!;
        return false;
    }

    private bool TryConvert(string key, Type targetType, out object? value)
    {
        value = null;
        if (!_flags.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw))
            return false;

        return TryConvertString(raw, targetType, key, out value);
    }

    private static object? ConvertDefault(object? defaultValue, Type targetType)
    {
        if (defaultValue is null)
            return targetType.IsValueType ? Activator.CreateInstance(targetType) : null;

        if (targetType.IsInstanceOfType(defaultValue))
            return defaultValue;

        if (defaultValue is string raw && TryConvertString(raw, targetType, null, out var converted))
            return converted;

        return targetType.IsValueType ? Activator.CreateInstance(targetType) : null;
    }

    private static bool TryConvertString(string raw, Type targetType, string? key, out object? value)
    {
        value = null;
        try
        {
            var converter = TypeDescriptor.GetConverter(targetType);
            if (converter.CanConvertFrom(typeof(string)))
            {
                value = converter.ConvertFromInvariantString(raw);
                return value is not null;
            }
        }
        catch (Exception e)
        {
            Log.Debug(e, "Failed to convert feature flag {Key} to {TargetType}", key ?? "<default>", targetType.Name);
        }

        return false;
    }
}
