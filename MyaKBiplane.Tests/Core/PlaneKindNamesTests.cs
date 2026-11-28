using MyaKBiplane.Core.Simulation;
using MyaKBiplane.Game;

namespace MyaKBiplane.Tests.Core;

/// <summary>
/// Проверки сетевых имён классов аппаратов.
/// </summary>
public sealed class PlaneKindNamesTests
{
    [Theory]
    [InlineData(PlaneKind.Biplane, "biplane")]
    [InlineData(PlaneKind.Pterodactyl, "pterodactyl")]
    public void ToName_returns_contract_name(PlaneKind kind, string expected)
    {
        Assert.Equal(expected, PlaneKindNames.ToName(kind));
    }

    [Theory]
    [InlineData("biplane", PlaneKind.Biplane)]
    [InlineData("Pterodactyl", PlaneKind.Pterodactyl)]
    [InlineData("BIPLANE", PlaneKind.Biplane)]
    public void TryParse_accepts_contract_names(string name, PlaneKind expected)
    {
        Assert.True(PlaneKindNames.TryParse(name, out var kind));
        Assert.Equal(expected, kind);
    }

    [Theory]
    [InlineData("")]
    [InlineData("dragon")]
    [InlineData("99")]
    public void TryParse_rejects_unknown_values(string name)
    {
        Assert.False(PlaneKindNames.TryParse(name, out _));
    }
}
