using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;
using Serilog;

namespace FortnitePorting.Services;

public class FeatureFlagsService(APIService api) : IService
{
    private Dictionary<string, string> _flags = new(StringComparer.OrdinalIgnoreCase);

    public async Task Initialize()
    {
        try
        {
            var response = await api.FortnitePorting.FeatureFlags();
            if (response?.Flags is { } flags)
                _flags = flags;

        }
        catch (Exception e)
        {
            Log.Warning(e, "Failed to fetch feature flags");
        }
    }

    public T Get<T>(string key, T defaultValue = default!) => TryGet<T>(key, out var value) ? value : defaultValue;

    public bool TryGet<T>(string key, out T value)
    {
        value = default!;
        
        if (!_flags.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw))
            return false;

        try
        {
            var converter = TypeDescriptor.GetConverter(typeof(T));
            if (converter.CanConvertFrom(typeof(string)) && converter.ConvertFromInvariantString(raw) is T converted)
            {
                value = converted;
                return true;
            }
        }
        catch
        {
            // ignored
        }

        return false;
    }
}
