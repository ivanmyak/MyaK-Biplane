using MyaKBiplane.Core.Simulation;
using MyaKBiplane.Shared.Contracts;

namespace MyaKBiplane.Game;

/// <summary>
/// Преобразует сетевой ввод в ввод симуляции.
/// </summary>
public static class InputStateExtensions
{
    /// <summary>
    /// Создаёт <see cref="PlayerInput"/> из сетевого состояния ввода.
    /// </summary>
    /// <param name="input">Ввод, полученный от клиента.</param>
    /// <returns>Ввод для <see cref="GameWorld.Step"/>.</returns>
    public static PlayerInput ToPlayerInput(this InputState input) => new()
    {
        Thrust = input.Thrust,
        Turn = input.Turn,
        MoveX = input.MoveX,
        MoveY = input.MoveY,
        AimX = input.AimX,
        AimY = input.AimY,
        Fire = input.Fire,
        Ability = input.Ability,
        Reload = input.Reload,
        Eject = input.Eject,
        Parachute = input.Parachute
    };
}
