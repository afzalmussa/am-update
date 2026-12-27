using System.Text.Json;
using System.Text.Json.Serialization;
using AMUpdate.Core.Logging;

namespace AMUpdate.Core.Pro;

/// <summary>A small file of AM Update's own. A damaged one is put to one side rather than lost or allowed to stop the app.</summary>
internal sealed class JsonFile<T>(string path, IAppLog log)
    where T : class, new()
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public T Read()
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) ?? new T() : new T();
        }
        catch (JsonException ex)
        {
            log.Warning($"{path} couldn't be understood, so it was put to one side and a new one started.", ex);
            Try(() => File.Move(path, path + ".old", overwrite: true));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Warning($"{path} couldn't be read.", ex);
        }

        return new T();
    }

    public void Write(T value) => Try(() =>
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
        var fresh = path + ".tmp";
        File.WriteAllText(fresh, JsonSerializer.Serialize(value, Options));
        File.Move(fresh, path, overwrite: true);
    });

    private void Try(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Warning($"{path} couldn't be saved.", ex);
        }
    }
}
