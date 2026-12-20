namespace MyaKBiplane.Core.Simulation;

/// <summary>
/// Режим тренировочного полёта против бота.
/// </summary>
public enum TrainingMode
{
    /// <summary>Обычный матч без обучения.</summary>
    None,

    /// <summary>Обычное обучение: управление, затем бой с ботом и уничтожение противника.</summary>
    Normal,

    /// <summary>Экспертное обучение: управление, затем три задания по стрельбе по лётчику.</summary>
    Expert
}

/// <summary>
/// Фаза вводного этапа обучения управлению.
/// </summary>
public enum TrainingIntroPhase
{
    /// <summary>Вводное обучение не идёт.</summary>
    None,

    /// <summary>Показано информационное окно; мир ждёт подтверждения игрока.</summary>
    Prompt,

    /// <summary>Окно подтверждено; игрок должен выполнить задание этапа.</summary>
    Action
}

/// <summary>
/// Этап обучения управлению перед боем с ботом.
/// </summary>
/// <remarks>
/// Каждый этап состоит из информационного окна и следующего за ним задания:
/// мир остановлен, пока окно не подтверждено, а затем этап завершается только
/// после выполнения ключевого действия из окна.
/// </remarks>
public enum TrainingIntroStage
{
    /// <summary>Вводное обучение не идёт.</summary>
    None,

    /// <summary>Как управлять аппаратом.</summary>
    Controls,

    /// <summary>Как стрелять.</summary>
    Fire,

    /// <summary>Как перезаряжаться.</summary>
    Reload,

    /// <summary>Как ускоряться или делать рывок.</summary>
    Boost,

    /// <summary>Как катапультироваться и открывать парашют.</summary>
    EjectParachute,

    /// <summary>Как вернуться к маяку и возродиться.</summary>
    Respawn
}

/// <summary>
/// Этап обычного обучения после обучения управлению.
/// </summary>
public enum TrainingNormalStage
{
    /// <summary>Обучение не идёт или ещё идёт вводное обучение.</summary>
    None,

    /// <summary>Попадания по аппарату противника.</summary>
    AerialTargets,

    /// <summary>Бот атакует игрока до повреждённого состояния.</summary>
    BotAttack,

    /// <summary>Катапультирование, парашют и возврат к башне-маяку.</summary>
    EjectReturn,

    /// <summary>Уничтожение аппарата противника.</summary>
    DestroyEnemy,

    /// <summary>Обычное обучение успешно завершено.</summary>
    Completed
}
