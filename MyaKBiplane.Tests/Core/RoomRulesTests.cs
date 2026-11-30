using MyaKBiplane.Core.Simulation;
using MyaKBiplane.Game;
using MyaKBiplane.Shared.Contracts;

namespace MyaKBiplane.Tests.Core;

/// <summary>
/// Проверки пользовательских правил матча.
/// </summary>
public sealed class RoomRulesTests
{
    /// <summary>
    /// Запрет катапультирования из настроек комнаты доходит до симуляции и удерживает лётчика.
    /// </summary>
    [Fact]
    public void Ejection_DisallowedByRoomSettings_KeepsPilotInPlane()
    {
        var settings = new RoomSettings { AllowEjection = false };
        var rules = settings.ToMatchRules();

        Assert.False(rules.AllowEjection);

        var world = new GameWorld(seed: 7, rules: rules);
        world.Reset(PlaneKind.Biplane, PlaneKind.Pterodactyl);
        TestSetup.ReadyPlane(world, 0);

        for (var step = 0; step < 10; step++)
        {
            world.Step(new PlayerInput { Eject = true }, default, 1f / 60f);
        }

        Assert.Equal(PilotState.InPlane, world.Pilot(0).State);
    }
}
