namespace Izotope.Server.Features.Blueprints;

/// <summary>
/// Запрос на установку/замену модуля или материала в слот корабля (POST /api/blueprints/install).
/// </summary>
public sealed class BlueprintInstallRequest
{
    /// Идентификатор чертежа, который устанавливается (модуль или материал).
    public required string BlueprintId { get; init; }

    /// Путь к целевому слоту: "hull.frame" или "scanner.optics".
    /// Пустая строка = корневой слот (замена всего корабля).
    public string SlotPath { get; init; } = "";

    /// Для материального слота: LedgerId вещества.
    public uint? LedgerId { get; init; }

    /// Для материального слота: масса в квантах (UInt128 как строка).
    public string? Mass { get; init; }

    /// Для модульного слота: ID вложенного чертежа.
    public string? ModuleBlueprintId { get; init; }
}