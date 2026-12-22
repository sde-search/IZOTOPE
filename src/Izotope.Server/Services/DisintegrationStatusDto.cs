using System.Text.Json.Serialization;

namespace Izotope.Server.Services;

/// <summary>Статус механики «Расщепление»: устройство, источник, сырьё, выход и заказ.</summary>
public sealed class DisintegrationStatusDto
{
    [JsonPropertyName("entityId")]
    public required string EntityId { get; init; }

    [JsonPropertyName("hasDevice")]
    public bool HasDevice { get; init; }

    [JsonPropertyName("mode")]
    public string Mode { get; init; } = "none";

    [JsonPropertyName("device")]
    public DeviceDto? Device { get; init; }

    [JsonPropertyName("source")]
    public SourceDto? Source { get; init; }

    [JsonPropertyName("settings")]
    public SettingsDto Settings { get; init; } = new();

    [JsonPropertyName("input")]
    public InputDto Input { get; init; } = new();

    [JsonPropertyName("output")]
    public OutputDto Output { get; init; } = new();

    [JsonPropertyName("ratePerHour")]
    public string RatePerHour { get; init; } = "0";

    [JsonPropertyName("order")]
    public OrderDto? Order { get; init; }

    [JsonPropertyName("paused")]
    public bool Paused { get; init; }

    [JsonPropertyName("pauseReason")]
    public string? PauseReason { get; init; }

    [JsonPropertyName("canStart")]
    public bool CanStart { get; init; }

    [JsonPropertyName("blockedReasons")]
    public IReadOnlyList<string> BlockedReasons { get; init; } = [];

    [JsonPropertyName("preview")]
    public PreviewDto Preview { get; init; } = new();

    public sealed class DeviceDto
    {
        [JsonPropertyName("entityId")]
        public required string EntityId { get; init; }

        [JsonPropertyName("name")]
        public string Name { get; init; } = "";

        [JsonPropertyName("templateName")]
        public string TemplateName { get; init; } = "";

        [JsonPropertyName("blueprintId")]
        public string? BlueprintId { get; init; }

        [JsonPropertyName("propertyId")]
        public string? PropertyId { get; init; }

        [JsonPropertyName("hasMechanic")]
        public bool HasMechanic { get; init; }

        [JsonPropertyName("usefulMass")]
        public string UsefulMass { get; init; } = "0";

        [JsonPropertyName("efficiencyPermille")]
        public int EfficiencyPermille { get; init; }

        [JsonPropertyName("ratePerHour")]
        public string RatePerHour { get; init; } = "0";
    }

    public sealed class SourceDto
    {
        [JsonPropertyName("entityId")]
        public required string EntityId { get; init; }

        [JsonPropertyName("name")]
        public string Name { get; init; } = "";

        [JsonPropertyName("templateName")]
        public string TemplateName { get; init; } = "";

        [JsonPropertyName("distance")]
        public string Distance { get; init; } = "0";

        [JsonPropertyName("maxDistance")]
        public string MaxDistance { get; init; } = DisintegrationRules.SourceRadius.ToString(
            System.Globalization.CultureInfo.InvariantCulture);

        [JsonPropertyName("inRange")]
        public bool InRange { get; init; }
    }

    public sealed class SettingsDto
    {
        [JsonPropertyName("rate")]
        public long Rate { get; init; }

        [JsonPropertyName("yieldPermille")]
        public int YieldPermille { get; init; }

        [JsonPropertyName("inputSubstance")]
        public uint InputSubstance { get; init; }

        [JsonPropertyName("outputSubstance")]
        public uint OutputSubstance { get; init; }

        [JsonPropertyName("inputName")]
        public string InputName { get; init; } = "";

        [JsonPropertyName("outputName")]
        public string OutputName { get; init; } = "";
    }

    public sealed class InputDto
    {
        [JsonPropertyName("ledgerId")]
        public uint LedgerId { get; init; }

        [JsonPropertyName("name")]
        public string Name { get; init; } = "";

        [JsonPropertyName("available")]
        public string Available { get; init; } = "0";

        [JsonPropertyName("balance")]
        public string Balance { get; init; } = "0";

        [JsonPropertyName("installed")]
        public string Installed { get; init; } = "0";
    }

    public sealed class OutputDto
    {
        [JsonPropertyName("ledgerId")]
        public uint LedgerId { get; init; }

        [JsonPropertyName("name")]
        public string Name { get; init; } = "";

        [JsonPropertyName("balance")]
        public string Balance { get; init; } = "0";

        [JsonPropertyName("cargoAvailable")]
        public string CargoAvailable { get; init; } = "0";
    }

    public sealed class OrderDto
    {
        [JsonPropertyName("sourceEntityId")]
        public required string SourceEntityId { get; init; }

        [JsonPropertyName("initial")]
        public string Initial { get; init; } = "0";

        [JsonPropertyName("remaining")]
        public string Remaining { get; init; } = "0";

        [JsonPropertyName("processed")]
        public string Processed { get; init; } = "0";

        [JsonPropertyName("startedTurn")]
        public long StartedTurn { get; init; }

        [JsonPropertyName("lastTickTurn")]
        public long LastTickTurn { get; init; }

        [JsonPropertyName("paused")]
        public bool Paused { get; init; }

        [JsonPropertyName("pauseReason")]
        public string? PauseReason { get; init; }

        [JsonPropertyName("remainingSeconds")]
        public string RemainingSeconds { get; init; } = "0";
    }

    public sealed class PreviewDto
    {
        [JsonPropertyName("amount")]
        public string Amount { get; init; } = "0";

        [JsonPropertyName("output")]
        public string Output { get; init; } = "0";

        [JsonPropertyName("loss")]
        public string Loss { get; init; } = "0";

        [JsonPropertyName("seconds")]
        public string Seconds { get; init; } = "0";
    }
}
