namespace MyaKBiplane.Core.Math;

/// <summary>
/// Детерминированный генератор случайных чисел для событий матча.
/// </summary>
/// <remarks>
/// Алгоритм xorshift32 не зависит от платформы и библиотек, поэтому хост и
/// любой повтор того же матча с тем же зерном получают одинаковую
/// последовательность значений. Состояние меняется только вызовами методов.
/// </remarks>
public sealed class DeterministicRandom
{
    private uint _state;

    /// <summary>
    /// Создаёт генератор с заданным зерном.
    /// </summary>
    /// <param name="seed">Целое зерно.</param>
    public DeterministicRandom(int seed)
    {
        // Перемешиваем зерно, чтобы близкие значения (0, 1, 2) давали
        // разные последовательности и не вырождались в ноль.
        _state = unchecked(((uint)seed * 747796405u) + 2891336453u);

        if (_state == 0u)
        {
            _state = 0x6D2B79F5u;
        }
    }

    /// <summary>
    /// Возвращает следующее беззнаковое 32-битное число.
    /// </summary>
    /// <returns>Случайное значение.</returns>
    public uint NextUInt()
    {
        var state = _state;
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        _state = state;
        return state;
    }

    /// <summary>
    /// Возвращает число в диапазоне от 0 включительно до 1 не включительно.
    /// </summary>
    /// <returns>Дробное значение.</returns>
    public float NextFloat() => (NextUInt() >> 8) / 16777216f;

    /// <summary>
    /// Возвращает случайное число в заданном диапазоне.
    /// </summary>
    /// <param name="min">Нижняя граница включительно.</param>
    /// <param name="max">Верхняя граница включительно.</param>
    /// <returns>Случайное значение.</returns>
    public float NextRange(float min, float max) => min + ((max - min) * NextFloat());
}
