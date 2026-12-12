namespace MyaKBiplane.Core.Simulation;

/// <summary>
/// Навык бота: конкретные параметры поведения, выведенные из профиля сложности.
/// </summary>
/// <remarks>
/// <see cref="BotProfiles"/> хранит исходные коэффициенты BT Biplanes, но часть
/// из них неоднозначна. Здесь они переведены в понятные величины, которые
/// действительно влияют на бой: реакцию, разброс прицела, дальность огня,
/// упреждение, рывок и перезарядку. Все четыре уровня образуют строгую
/// лестницу от <see cref="BotDifficulty.Easy"/> к <see cref="BotDifficulty.Expert"/>.
/// </remarks>
/// <param name="ReactionSeconds">Средний интервал между решениями.</param>
/// <param name="AimErrorRadians">Разброс прицела: меньше — точнее.</param>
/// <param name="FireConeRadians">Допустимое отклонение носа от цели для выстрела.</param>
/// <param name="FireRange">Дальность, с которой бот открывает огонь.</param>
/// <param name="LeadSeconds">Упреждение цели по её скорости.</param>
/// <param name="DashChance">Вероятность рывка у птеродактиля в ближнем бою.</param>
/// <param name="BoostRange">Дистанция, после которой биплан включает ускорение; 0 — не включает.</param>
/// <param name="ReloadAt">Остаток патронов, при котором бот уходит на перезарядку.</param>
/// <param name="EjectHealth">Здоровье, ниже которого бот катапультируется.</param>
public readonly record struct BotSkill(
    float ReactionSeconds,
    float AimErrorRadians,
    float FireConeRadians,
    float FireRange,
    float LeadSeconds,
    double DashChance,
    float BoostRange,
    int ReloadAt,
    float EjectHealth);

/// <summary>
/// Таблица навыков бота для каждой сложности.
/// </summary>
public static class BotSkills
{
    /// <summary>Профиль навыка для заданной сложности.</summary>
    /// <param name="difficulty">Сложность бота.</param>
    /// <returns>Параметры поведения бота.</returns>
    public static BotSkill Get(BotDifficulty difficulty) => difficulty switch
    {
        // Arno: думает медленно, мажет, стреляет в упор и не ускоряется.
        BotDifficulty.Easy => new(
            ReactionSeconds: 0.20f,
            AimErrorRadians: 0.16f,
            FireConeRadians: 0.28f,
            FireRange: 620f,
            LeadSeconds: 0.05f,
            DashChance: 0.02d,
            BoostRange: 0f,
            ReloadAt: 1,
            EjectHealth: 32f),

        // Hans: базовый уровень — средняя реакция и заметный разброс.
        BotDifficulty.Normal => new(
            ReactionSeconds: 0.12f,
            AimErrorRadians: 0.08f,
            FireConeRadians: 0.20f,
            FireRange: 680f,
            LeadSeconds: 0.12f,
            DashChance: 0.06d,
            BoostRange: 700f,
            ReloadAt: 2,
            EjectHealth: 30f),

        // FiFi: быстрый и точный, использует ускорение и рывок.
        BotDifficulty.Hard => new(
            ReactionSeconds: 0.07f,
            AimErrorRadians: 0.04f,
            FireConeRadians: 0.14f,
            FireRange: 740f,
            LeadSeconds: 0.18f,
            DashChance: 0.12d,
            BoostRange: 640f,
            ReloadAt: 2,
            EjectHealth: 28f),

        // STINKOR: предельная точность, дальнее упреждение и частый рывок.
        BotDifficulty.Expert => new(
            ReactionSeconds: 0.04f,
            AimErrorRadians: 0.02f,
            FireConeRadians: 0.09f,
            FireRange: 800f,
            LeadSeconds: 0.23f,
            DashChance: 0.18d,
            BoostRange: 600f,
            ReloadAt: 2,
            EjectHealth: 26f),

        _ => throw new ArgumentOutOfRangeException(nameof(difficulty))
    };
}
