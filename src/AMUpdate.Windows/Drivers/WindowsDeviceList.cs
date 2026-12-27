using System.Globalization;
using AMUpdate.Core.Drivers;
using AMUpdate.Core.Logging;
using Windows.Devices.Enumeration;

namespace AMUpdate.Windows.Drivers;

/// <summary>Reads the devices from Windows, the same ones Device Manager shows. Only reads.</summary>
public sealed class WindowsDeviceList(IAppLog log) : IDeviceList
{
    // Windows' own names for what it knows about a device (DEVPKEY_Device_* in its developer files).
    private const string Description = "{a45c254e-df1c-4efd-8020-67d146a850e0} 2";
    private const string HardwareIds = "{a45c254e-df1c-4efd-8020-67d146a850e0} 3";
    private const string CompatibleIds = "{a45c254e-df1c-4efd-8020-67d146a850e0} 4";
    private const string Class = "{a45c254e-df1c-4efd-8020-67d146a850e0} 9";
    private const string FriendlyName = "{a45c254e-df1c-4efd-8020-67d146a850e0} 14";
    private const string DriverDate = "{a8b865dd-2e3d-4094-ad97-e593a70c75d6} 2";
    private const string DriverVersion = "{a8b865dd-2e3d-4094-ad97-e593a70c75d6} 3";
    private const string DriverProvider = "{a8b865dd-2e3d-4094-ad97-e593a70c75d6} 9";
    private const string ProblemCode = "{4340a6c5-93fa-4706-972c-7b648008a5a7} 3";
    private const string IsPresent = "{540b947e-8b40-45bc-a8a2-6a0b894cbda2} 5";

    private static readonly string[] Wanted =
        [Description, HardwareIds, CompatibleIds, Class, FriendlyName, DriverDate, DriverVersion, DriverProvider, ProblemCode, IsPresent];

    public async Task<IReadOnlyList<Device>> ReadAsync(CancellationToken cancellationToken = default)
    {
        var all = await DeviceInformation.FindAllAsync("", Wanted, DeviceInformationKind.Device).AsTask(cancellationToken).ConfigureAwait(false);
        var devices = all.Select(ReadOne).OfType<Device>().ToList();
        log.Info($"Windows lists {all.Count} devices, {devices.Count} of them connected and using a driver or missing one.");
        return devices;
    }

    // Switched off by the person in Device Manager, which isn't something going wrong.
    private const int SwitchedOff = 22;

    private static Device? ReadOne(DeviceInformation information)
    {
        var properties = information.Properties;
        if (Value(IsPresent) is false)
        {
            return null;
        }

        var version = Text(DriverVersion);
        var problem = Value(ProblemCode) is { } code ? Convert.ToInt32(code, CultureInfo.InvariantCulture) : 0;
        var name = Text(FriendlyName) ?? Text(Description) ?? information.Name;
        if (string.IsNullOrWhiteSpace(name) || (version is null && problem == 0))
        {
            return null;
        }

        return new Device(information.Id, name, Text(Class))
        {
            DriverVersion = version,
            DriverDate = Value(DriverDate) switch
            {
                DateTimeOffset date => DateOnly.FromDateTime(date.UtcDateTime),
                DateTime date => DateOnly.FromDateTime(date),
                _ => null,
            },
            Provider = Text(DriverProvider),
            Problem = problem == SwitchedOff ? 0 : problem,
            HardwareIds = [.. Value(HardwareIds) as string[] ?? [], .. Value(CompatibleIds) as string[] ?? []],
        };

        object? Value(string property) => properties.TryGetValue(property, out var value) ? value : null;

        string? Text(string property) => (Value(property) as string)?.Trim() is { Length: > 0 } text ? text : null;
    }
}
