namespace Izotope.Naming;

/// <summary>
/// Тип сущности, определяющий формат сгенерированного имени:
/// - Star: 1 слово
/// - Planet: 1 слово + цифра
/// - Civilization: 2 слова
/// - Player: 3 слова
/// </summary>
public enum NameKind
{
    Star,
    Planet,
    Civilization,
    Player,
}
