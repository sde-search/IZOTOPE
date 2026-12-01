namespace Izotope.Server.Features.Scan;

/// <summary>
/// Когда контур вообще слушает. Режимы совпадают с таблицей ship_antenna.
/// </summary>
public static class ScanListening
{
    public static bool Hears(string mode, bool online) =>
        online && mode is "receive" or "radar-passive" or "radar-active";

    public static bool Exposes(string mode) =>
        mode is "transmit" or "radar-active";
}
