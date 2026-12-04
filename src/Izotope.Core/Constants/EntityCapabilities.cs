namespace Izotope.Core.Constants;

/// <summary>
/// Флаги возможностей сущности (композиционный подход вместо проверок по строкам template_name).
/// </summary>
[Flags]
public enum EntityCapabilities
{
    None           = 0,
    IsVisibleOnMap = 1 << 0,
    CanMove        = 1 << 1,
    HasAntenna     = 1 << 2,
    CanReceiveChat = 1 << 3,
    IsStarSource   = 1 << 4,
    IsExtractable  = 1 << 5,
}
