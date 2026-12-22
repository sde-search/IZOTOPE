namespace Izotope.Server.Realtime;

/// <summary>Константы имён stream'ов и типов Real-Time событий.</summary>
public static class RealtimeEventTypes
{
    public const string ClockTick = "clock.tick";
    public const string FuelUpdated = "entity.fuel.updated";
    public const string NavUpdated = "entity.nav.updated";
    public const string AntennaUpdated = "entity.antenna.updated";
    public const string CargoDelta = "entity.cargo.delta";
    public const string MechanicUpdated = "entity.mechanic.updated";
    public const string EntityLifecycle = "entity.lifecycle";
    public const string WaveEmitted = "radar.wave.emitted";
    public const string EchoReceived = "radar.echo.received";
    public const string CommsMessageReceived = "comms.message.received";
    public const string RadarAlertReceived = "radar.alert.received";
    public const string RadarWavesSynced = "radar.waves.synced";
    public const string WorldOrbitsUpdated = "world.orbits.updated";
}
