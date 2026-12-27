using AMUpdate.Core.Platform;
using AMUpdate.Core.Programs;

namespace AMUpdate.Tests.Support;

/// <summary>A pretend list of installed programs, as Windows keeps it.</summary>
public sealed class FakeRegistry : IRegistryReader
{
    private readonly Dictionary<(RegistryRoot, bool, string), Dictionary<string, object>> _keys = [];

    public void Add(RegistryRoot root, bool use32Bit, string subKey, params (string Name, object Value)[] values) =>
        _keys[(root, use32Bit, $@"{InstalledProgramReader.UninstallKey}\{subKey}")] = values.ToDictionary(v => v.Name, v => v.Value);

    public object? GetValue(RegistryRoot root, string key, string name, bool use32BitView = false) =>
        _keys.TryGetValue((root, use32BitView, key), out var values) && values.TryGetValue(name, out var value) ? value : null;

    public IReadOnlyList<string> GetSubKeyNames(RegistryRoot root, string key, bool use32BitView = false) =>
        _keys.Keys.Where(k => k.Item1 == root && k.Item2 == use32BitView && k.Item3.StartsWith(key + @"\", StringComparison.Ordinal))
            .Select(k => k.Item3[(key.Length + 1)..])
            .ToList();

    public IReadOnlyList<string> GetValueNames(RegistryRoot root, string key, bool use32BitView = false) =>
        _keys.TryGetValue((root, use32BitView, key), out var values) ? values.Keys.ToList() : [];
}
