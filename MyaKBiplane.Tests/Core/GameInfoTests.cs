using System.Reflection;
using System.Text.RegularExpressions;
using MyaKBiplane.Shared;

namespace MyaKBiplane.Tests.Core;

/// <summary>
/// Проверки версии приложения из атрибута сборки.
/// </summary>
public sealed partial class GameInfoTests
{
    [Fact]
    public void Version_is_semver_without_source_revision()
    {
        Assert.Matches(VersionPattern(), GameInfo.Version);
        Assert.DoesNotContain('+', GameInfo.Version);
    }

    [Fact]
    public void Version_comes_from_assembly_informational_version()
    {
        var informational = typeof(GameInfo).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;
        var expected = informational?.Split('+')[0];

        Assert.Equal(expected, GameInfo.Version);
    }

    [GeneratedRegex(@"^\d+\.\d+\.\d+(-dev)?$")]
    private static partial Regex VersionPattern();
}
