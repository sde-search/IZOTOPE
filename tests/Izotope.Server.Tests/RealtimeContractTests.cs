using System.Text.Json;
using Izotope.Server.DI;
using Izotope.Server.Realtime;

namespace Izotope.Server.Tests;

public class RealtimeContractTests
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static readonly HashSet<string> ForbiddenCoordinateProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        "x", "y", "currentX", "currentY", "targetX", "targetY", "originX", "originY",
    };

    [Fact]
    public void Realtime_event_envelope_uses_camel_case_and_schema_version_one()
    {
        var envelope = new RealtimeEventEnvelope
        {
            Stream = "entity:10",
            Seq = 7,
            Turn = 3,
            ServerUtc = DateTimeOffset.UnixEpoch,
            CausationId = "cmd-1",
            Type = RealtimeEventTypes.FuelUpdated,
            Payload = new FuelUpdatedPayload
            {
                EntityId = "10",
                AccountBalance101 = "100",
                InstalledCell101 = "10",
                Fill = "20",
                CargoProtium = "80",
                TankCapacity = "50",
                BurnPerHour = "4",
                HarvestPerHour = "0",
                InTransit = false,
                TotalMass = "500",
            },
        };

        var json = JsonSerializer.SerializeToElement(envelope, Json);
        Assert.Equal(1, json.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("entity:10", json.GetProperty("stream").GetString());
        Assert.Equal(7, json.GetProperty("seq").GetInt64());
        Assert.Equal("cmd-1", json.GetProperty("causationId").GetString());
        Assert.Equal(JsonValueKind.String, json.GetProperty("payload").GetProperty("fill").ValueKind);
        Assert.Equal(JsonValueKind.String, json.GetProperty("payload").GetProperty("accountBalance101").ValueKind);
        AssertNoRawCoordinates(json);
    }

    [Fact]
    public void All_realtime_payloads_have_no_raw_coordinate_fields()
    {
        var payloads = new object[]
        {
            new ClockTickPayload
            {
                Turn = 1,
                ServerUtc = DateTimeOffset.UnixEpoch,
                NextTickUtc = DateTimeOffset.UnixEpoch.AddHours(1),
                TickDurationMs = 12,
                ConservationBalanced = true,
            },
            new FuelUpdatedPayload
            {
                EntityId = "10",
                AccountBalance101 = "1",
                InstalledCell101 = "0",
                Fill = "1",
                CargoProtium = "0",
                TankCapacity = "10",
                BurnPerHour = "0",
                HarvestPerHour = "0",
                InTransit = false,
                TotalMass = "100",
            },
            new NavUpdatedPayload
            {
                EntityId = "10",
                CurrentGlyph = "⟨current⟩",
                TargetGlyph = "⟨target⟩",
                CourseMode = "target",
                InTransit = true,
                HeadingDeg = 90,
                RemainingHours = 3,
                RemainingDistance = "100",
                Speed = 42,
                MaxSpeed = 42,
                EstimatedHours = 3,
            },
            new AntennaUpdatedPayload
            {
                EntityId = "10",
                Mode = "receive",
                OfflineUntilTurn = 2,
                Online = false,
                CurrentTurn = 1,
            },
            new CargoDeltaPayload
            {
                EntityId = "10",
                Capacity = "1000",
                Used = "20",
                OverCapacity = false,
                Changes = [new CargoDeltaLine
                {
                    LedgerId = 101,
                    Name = "T1_Protium",
                    Delta = "+20",
                    Balance = "20",
                    Reason = "cargo",
                }],
            },
            new MechanicUpdatedPayload
            {
                EntityId = "10",
                MechanicKey = "ai",
                Turn = 1,
                AppliedEffects = 1,
                Status = "idle",
                Enabled = true,
                Keys = ["mining.t1"],
                Substances = new Dictionary<string, uint?> { ["mining.t1"] = 101 },
            },
            new LifecyclePayload
            {
                EntityId = "11",
                Action = "created",
                Turn = 1,
                BlueprintId = "bp",
                Category = "Base",
                DisplayName = "Станок",
                ParentEntityId = "10",
                ControllerPlayerId = "1001",
            },
            new WaveEmittedPayload
            {
                EntityId = "10",
                WaveId = 1,
                Kind = "scan_pulse",
                OriginGlyph = "⟨origin⟩",
                AngleStart = 0,
                AngleEnd = 360,
                SectorWidth = 360,
                Speed = 46,
                MaxRadius = 15000,
                CurrentRadius = 0,
                Turn = 1,
            },
            new EchoReceivedPayload
            {
                EntityId = "10",
                PlayerId = "1001",
                TargetEntityId = "20",
                Glyph = "⟨target⟩",
                NewDiscovery = true,
                Turn = 1,
            },
            new CommsMessagePayload
            {
                EntityId = "10",
                FromBearingDeg = 270,
                OriginGlyph = "⟨origin⟩",
                Message = "hello",
                Turn = 1,
            },
            new ClockPongDto { ClientSentUnixMs = 1, ServerUtcMs = 2 },
            new SubscribeResultDto
            {
                Subscribed = true,
                CurrentSeq = 5,
                ResyncRequired = false,
                MissedEvents = [],
            },
            new RealtimeTicketResponse
            {
                Ticket = "abc",
                ExpiresInSeconds = 30,
                HubUrl = "/hubs/game",
            },
            new TickBundleEnvelope
            {
                Turn = 1,
                ServerUtc = DateTimeOffset.UnixEpoch,
                NextTickUtc = DateTimeOffset.UnixEpoch.AddHours(1),
                TickDurationMs = 5,
                ConservationBalanced = true,
                Events = [],
            },
        };

        foreach (var payload in payloads)
            AssertNoRawCoordinates(JsonSerializer.SerializeToElement(payload, Json));
    }

    [Fact]
    public void Realtime_types_live_outside_features_and_ticket_endpoint_is_game_only()
    {
        var assembly = typeof(EndpointMapper).Assembly;
        var realtimeTypes = assembly.GetTypes()
            .Where(type => type.Namespace == "Izotope.Server.Realtime")
            .ToList();
        Assert.NotEmpty(realtimeTypes);
        Assert.DoesNotContain(realtimeTypes, type =>
            type.Namespace?.StartsWith("Izotope.Server.Features", StringComparison.Ordinal) == true);

        var gameMethods = EndpointMapper.Discover(assembly, EndpointHost.Game);
        var constructorMethods = EndpointMapper.Discover(assembly, EndpointHost.Constructors);
        Assert.Contains(gameMethods, method => method.Name == nameof(RealtimeEndpoints.MapRealtimeEndpoints));
        Assert.DoesNotContain(constructorMethods, method => method.Name == nameof(RealtimeEndpoints.MapRealtimeEndpoints));
    }

    [Fact]
    public void GameHub_exposes_required_rpc_methods()
    {
        var type = typeof(GameHub);
        Assert.NotNull(type.GetMethod(nameof(GameHub.PingClockAsync)));
        Assert.NotNull(type.GetMethod(nameof(GameHub.SubscribeEntityAsync)));
        Assert.NotNull(type.GetMethod(nameof(GameHub.UnsubscribeEntityAsync)));
    }

    private static void AssertNoRawCoordinates(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                Assert.False(
                    ForbiddenCoordinateProperties.Contains(property.Name),
                    $"Raw coordinate property leaked: {property.Name}");
                AssertNoRawCoordinates(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
                AssertNoRawCoordinates(item);
        }
    }
}
