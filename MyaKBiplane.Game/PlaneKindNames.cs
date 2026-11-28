using MyaKBiplane.Core.Simulation;

namespace MyaKBiplane.Game;

/// <summary>
/// Преобразует классы аппаратов в сетевые имена и обратно.
/// </summary>
/// <remarks>
/// Имена <c>biplane</c> и <c>pterodactyl</c> входят в контракты снимков,
/// кодов комнат и P2P-приглашений, поэтому разбор и форматирование живут
/// в одном месте.
/// </remarks>
public static class PlaneKindNames
{
    /// <summary>
    /// Возвращает сетевое имя класса аппарата.
    /// </summary>
    /// <param name="kind">Класс аппарата.</param>
    /// <returns><c>biplane</c> или <c>pterodactyl</c>.</returns>
    public static string ToName(PlaneKind kind) =>
        kind == PlaneKind.Biplane ? "biplane" : "pterodactyl";

    /// <summary>
    /// Разбирает сетевое имя класса аппарата без учёта регистра.
    /// </summary>
    /// <param name="name">Сетевое имя или имя члена перечисления.</param>
    /// <param name="kind">Разобранный класс аппарата.</param>
    /// <returns>
    /// Значение <see langword="true" />, если имя распознано; иначе
    /// <see langword="false" />.
    /// </returns>
    public static bool TryParse(string? name, out PlaneKind kind) =>
        Enum.TryParse(name, ignoreCase: true, out kind) && Enum.IsDefined(kind);
}
