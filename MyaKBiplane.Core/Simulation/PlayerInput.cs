namespace MyaKBiplane.Core.Simulation;

/// <summary>
/// Состояние ввода игрока за один кадр.
/// </summary>
/// <remarks>
/// Для биплана используются <see cref="Thrust"/> и <see cref="Turn"/>.
/// Для птеродактиля — <see cref="MoveX"/>, <see cref="MoveY"/> и <see cref="AimX"/>/<see cref="AimY"/>.
/// </remarks>
public struct PlayerInput
{
    /// <summary>Возвращает или задаёт тягу вперёд/назад для биплана в диапазоне -1..1.</summary>
    public float Thrust { get; set; }

    /// <summary>Возвращает или задаёт поворот биплана в диапазоне -1..1.</summary>
    public float Turn { get; set; }

    /// <summary>
    /// Возвращает или задаёт горизонтальное перемещение птеродактиля в диапазоне -1..1.
    /// </summary>
    public float MoveX { get; set; }

    /// <summary>
    /// Возвращает или задаёт вертикальное перемещение птеродактиля в диапазоне -1..1.
    /// </summary>
    public float MoveY { get; set; }

    /// <summary>Возвращает или задаёт координату прицела по X в мировых единицах.</summary>
    public float AimX { get; set; }

    /// <summary>Возвращает или задаёт координату прицела по Y в мировых единицах.</summary>
    public float AimY { get; set; }

    /// <summary>Возвращает или задаёт значение, указывающее, удерживается ли кнопка огня.</summary>
    public bool Fire { get; set; }

    /// <summary>
    /// Возвращает или задаёт значение, указывающее, нажата ли кнопка специальной способности.
    /// </summary>
    public bool Ability { get; set; }

    /// <summary>
    /// Возвращает или задаёт значение, указывающее, запрошена ли ручная перезарядка биплана.
    /// </summary>
    public bool Reload { get; set; }

    /// <summary>
    /// Возвращает или задаёт значение, указывающее, нужно ли покинуть аппарат или
    /// забраться обратно, если аппарат рядом.
    /// </summary>
    public bool Eject { get; set; }

    /// <summary>
    /// Возвращает или задаёт значение, указывающее, нужно ли раскрыть или сложить
    /// парашют при свободном падении.
    /// </summary>
    public bool Parachute { get; set; }
}
