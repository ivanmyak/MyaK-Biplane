namespace MyaKBiplane.Core.Simulation;

/// <summary>
/// Коэффициенты ИИ из BT Biplanes.
/// </summary>
/// <remarks>
/// Значения взяты из ресурса <c>r</c> файла <c>bluetoothb.jar</c>: там для каждого
/// из четырёх opponents хранится по семь байт, которые читаются в полях
/// <c>ag, ah, ai, aj, ak, al, am</c> класса <c>e</c>.
/// Исходник: https://github.com/therealpinkie/bt_biplanes_src
/// </remarks>
public readonly record struct BotProfile(
    int Ag,
    int Ah,
    int Ai,
    int Aj,
    int Ak,
    int Al,
    int Am);

/// <summary>
/// Таблица профилей сложности, соответствующих opponents оригинальной игры.
/// </summary>
public static class BotProfiles
{
    /// <summary>Возвращает профиль для заданной сложности.</summary>
    public static BotProfile Get(BotDifficulty difficulty) => difficulty switch
    {
        BotDifficulty.Easy => new(8, 65, 0, 5, 20, 15, 2),
        BotDifficulty.Normal => new(4, 45, 60, 8, 15, 10, 1),
        BotDifficulty.Hard => new(2, 30, 30, 10, 10, 0, 0),
        BotDifficulty.Expert => new(1, 30, 30, 10, 10, 0, 0),
        _ => throw new ArgumentOutOfRangeException(nameof(difficulty))
    };
}
