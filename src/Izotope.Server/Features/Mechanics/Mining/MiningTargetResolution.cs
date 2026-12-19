using Izotope.Core.Storage;

namespace Izotope.Server.Features.Mechanics.Mining;

/// <summary>Ближайшая разрешённая цель добычи и расстояние до неё.</summary>
internal readonly record struct MiningTargetResolution(
    WorldEntityRecord Target,
    long DistanceUnits,
    int DistanceFactorPermille,
    bool InRange);
