namespace Izotope.Core.Constants;

/// <summary>
/// Зарезервированные системные EntityId для TigerBeetle.
/// ID 1–999 зарезервированы для системных нужд;
/// генерация игровых сущностей начинается с 1000.
/// </summary>
public static class SystemEntityIds
{
    /// <summary>Источник всей материи (Большой Взрыв).</summary>
    public static readonly EntityId BigBang = new(1);

    /// <summary>Нераспределённая фоновая материя космоса.</summary>
    public static readonly EntityId FreeSpace = new(2);

    /// <summary>Сейф синтеза — временное хранение компонентов при крафте.</summary>
    public static readonly EntityId SynthesisVault = new(3);

    /// <summary>Эмитент новых составных веществ при синтезе.</summary>
    public static readonly EntityId SynthesisMint = new(4);

    /// <summary>Приёмник энтропии (потери, распад, тепло).</summary>
    public static readonly EntityId EntropySink = new(5);

    /// <summary>Первый ID, доступный для генерации пользовательских сущностей.</summary>
    public const ulong FirstEntityId = 1000;
}