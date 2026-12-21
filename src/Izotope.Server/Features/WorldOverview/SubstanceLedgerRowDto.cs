using System.Text.Json.Serialization;
using Izotope.Core.Constants;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>Сколько вещества создано и где оно лежит на системных счетах.</summary>
public sealed class SubstanceLedgerRowDto
{
    [JsonPropertyName("ledgerId")]
    public required string LedgerId { get; init; }

    [JsonPropertyName("name")]
    public required string Name { get; init; }

    /// <summary>precursor или compound.</summary>
    [JsonPropertyName("tier")]
    public required string Tier { get; init; }

    [JsonPropertyName("created")]
    public required QuantumMass Created { get; init; }

    [JsonPropertyName("free")]
    public required QuantumMass Free { get; init; }

    [JsonPropertyName("vault")]
    public required QuantumMass Vault { get; init; }

    [JsonPropertyName("entropy")]
    public required QuantumMass Entropy { get; init; }

    /// <summary>Для прекурсора: free + vault + entropy = эмиссия. Для соединения не считается.</summary>
    [JsonPropertyName("balanced")]
    public bool Balanced { get; init; }

    /// <summary>Рецепт и точная партия прекурсоров; null для яруса 0.</summary>
    [JsonPropertyName("recipe")]
    public SubstanceRecipeDto? Recipe { get; init; }

    /// <summary>Восемь осей характеристик живого реестра.</summary>
    [JsonPropertyName("traits")]
    public SubstanceTraitsDto Traits { get; init; } = new();

    /// <summary>Шлак (LedgerId 216).</summary>
    [JsonPropertyName("isSlag")]
    public bool IsSlag { get; init; }

    /// <summary>Можно ли расходовать вещество как материал (шлак — нет).</summary>
    [JsonPropertyName("spendable")]
    public bool Spendable { get; init; }
}
