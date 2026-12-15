using MyaKBiplane.Core.Balance;
using MyaKBiplane.Core.Simulation;
using MyaKBiplane.Game;
using MyaKBiplane.Shared.Contracts;

namespace MyaKBiplane.Tests.Core;

/// <summary>
/// Проверки пользовательских правил комнаты: лимит уничтожений,
/// одинаковые аппараты и запрет катапультирования.
/// </summary>
public sealed class RoomSettingsTests
{
    /// <summary>
    /// Настройки по умолчанию совпадают со стандартными правилами игры.
    /// </summary>
    [Fact]
    public void Defaults_MatchStandardGame()
    {
        var settings = RoomSettings.Default;

        Assert.True(settings.IsDefault);
        Assert.Equal(GameBalance.ScoreToWin, settings.ScoreToWin);
        Assert.True(settings.AllowSameKind);
        Assert.True(settings.AllowEjection);
        Assert.Equal(RoomSettings.DefaultGravityScale, settings.GravityScale);
    }

    /// <summary>
    /// Недопустимый лимит уничтожений приводится к границам.
    /// </summary>
    [Theory]
    [InlineData(-5, RoomSettings.MinScoreToWin)]
    [InlineData(3, 3)]
    [InlineData(999, RoomSettings.MaxScoreToWin)]
    public void Normalized_ClampsScoreToWin(int requested, int expected)
    {
        var settings = new RoomSettings { ScoreToWin = requested }.Normalized();

        Assert.Equal(expected, settings.ScoreToWin);
    }

    /// <summary>
    /// Недопустимый множитель гравитации приводится к границам.
    /// </summary>
    [Theory]
    [InlineData(0.05f, RoomSettings.MinGravityScale)]
    [InlineData(0.5f, 0.5f)]
    [InlineData(5f, RoomSettings.MaxGravityScale)]
    public void Normalized_ClampsGravityScale(float requested, float expected)
    {
        var settings = new RoomSettings { GravityScale = requested }.Normalized();

        Assert.Equal(expected, settings.GravityScale);
    }

    /// <summary>
    /// Нечисловой множитель гравитации сбрасывается к стандартному.
    /// </summary>
    [Fact]
    public void Normalized_ResetsNonFiniteGravityScale()
    {
        var settings = new RoomSettings { GravityScale = float.NaN }.Normalized();

        Assert.Equal(RoomSettings.DefaultGravityScale, settings.GravityScale);
    }

    /// <summary>
    /// Множитель гравитации одинаково влияет на аппараты, лётчика и копьё.
    /// </summary>
    [Fact]
    public void ToBalance_AppliesGravityScale()
    {
        var balance = new RoomSettings { GravityScale = 0.5f }.ToBalance();

        Assert.Equal(0.5f, balance.GravityScale);
        Assert.Equal(GameBalance.Default.Biplane.Gravity * 0.5f, balance.EffectiveBiplaneGravity, 3);
        Assert.Equal(GameBalance.PilotGravity * 0.5f, balance.EffectivePilotGravity, 3);
        Assert.Equal(GameBalance.AbandonedGravity * 0.5f, balance.EffectiveAbandonedGravity, 3);
        Assert.Equal(
            GameBalance.Default.Pterodactyl.SpearGravity * 0.5f,
            balance.EffectiveSpearGravity,
            3);
    }

    /// <summary>
    /// Запрет одинаковых аппаратов меняет класс только совпавшего выбора.
    /// </summary>
    [Theory]
    [InlineData(true, PlaneKind.Biplane, PlaneKind.Biplane, PlaneKind.Biplane)]
    [InlineData(false, PlaneKind.Biplane, PlaneKind.Biplane, PlaneKind.Pterodactyl)]
    [InlineData(false, PlaneKind.Biplane, PlaneKind.Pterodactyl, PlaneKind.Pterodactyl)]
    [InlineData(false, PlaneKind.Pterodactyl, PlaneKind.Biplane, PlaneKind.Biplane)]
    public void ResolveGuestKind_AppliesSameKindRule(
        bool allowSameKind,
        PlaneKind hostKind,
        PlaneKind requestedKind,
        PlaneKind expectedKind)
    {
        var settings = new RoomSettings { AllowSameKind = allowSameKind };

        Assert.Equal(expectedKind, settings.ResolveGuestKind(hostKind, requestedKind));
    }

    /// <summary>
    /// Своё количество уничтожений завершает матч раньше стандартного лимита.
    /// </summary>
    [Fact]
    public void CustomScoreToWin_FinishesMatchEarly()
    {
        const int scoreToWin = 2;
        var rules = new MatchRules { ScoreToWin = scoreToWin };
        var world = new GameWorld(seed: 31, rules: rules);
        world.Reset(PlaneKind.Biplane, PlaneKind.Pterodactyl, secondIsBot: false);

        for (var kill = 0; kill < scoreToWin; kill++)
        {
            var target = world.ActivePlane(1);
            Assert.NotNull(target);
            target!.ProtectionRemaining = 0f;
            world.ApplyDamage(target, 0, GameBalance.MaxHealth, target.Position);
            Assert.Equal(kill + 1, world.Score(0));

            if (world.Status == MatchStatus.Finished)
            {
                break;
            }

            for (var step = 0; step < 180 && world.ActivePlane(1) is null; step++)
            {
                world.Step(default, default, 1f / 60f);
            }
        }

        Assert.Equal(MatchStatus.Finished, world.Status);
        Assert.Equal(0, world.WinnerSlot);
        Assert.Equal(scoreToWin, world.Score(0));
    }

    /// <summary>
    /// При запрете катапультирования лётчик остаётся в аппарате.
    /// </summary>
    [Fact]
    public void EjectionDisabled_KeepsPilotInPlane()
    {
        var rules = new MatchRules { AllowEjection = false };
        var world = new GameWorld(seed: 25, rules: rules);
        world.Reset(PlaneKind.Biplane, PlaneKind.Pterodactyl, secondIsBot: false);
        var plane = TestSetup.ReadyPlane(world, 0);
        TestSetup.ReadyPlane(world, 1);

        world.Step(new PlayerInput { Eject = true }, default, 1f / 60f);

        Assert.Same(plane, world.ActivePlane(0));
        Assert.False(plane.IsAbandoned);
        Assert.Equal(PilotState.InPlane, world.Pilot(0).State);
        Assert.DoesNotContain(world.Events, gameEvent => gameEvent.Type == GameEventType.Eject);
    }

    /// <summary>
    /// Свой цвет команды сохраняется в настройках и переопределяет стандартный.
    /// </summary>
    [Fact]
    public void TeamColor_Preset_IsPreserved()
    {
        var color = TeamColors.Presets[2];
        var settings = new RoomSettings { TeamColor = color.ToUpperInvariant() }.Normalized();

        Assert.Equal(color, settings.TeamColor);
        Assert.False(settings.IsDefault);
    }

    /// <summary>
    /// Неизвестный цвет команды сбрасывается к стандартному, чтобы в разметку
    /// не попал произвольный ввод.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#123456")]
    [InlineData("red")]
    public void Normalized_ResetsUnknownTeamColor(string? requested)
    {
        var settings = new RoomSettings { TeamColor = requested! }.Normalized();

        Assert.Equal(TeamColors.Default, settings.TeamColor);
        Assert.True(settings.IsDefault);
    }

    /// <summary>
    /// Цвета первой версии выбора открываются в новых комнатах без ошибки.
    /// </summary>
    [Theory]
    [InlineData("#e8a33d", TeamColors.Yellow)]
    [InlineData("#e64980", TeamColors.Red)]
    [InlineData("#0ca678", TeamColors.Cyan)]
    [InlineData("#64748b", TeamColors.Black)]
    public void Legacy_TeamColor_IsMappedToPreset(string legacy, string expected)
    {
        var settings = new RoomSettings { TeamColor = legacy }.Normalized();

        Assert.Equal(expected, settings.TeamColor);
    }

    /// <summary>
    /// Все пресеты — корректные шестизначные цвета и не повторяются.
    /// </summary>
    [Fact]
    public void Presets_AreUniqueHexColors()
    {
        Assert.All(TeamColors.Presets, preset =>
        {
            Assert.Matches("^#[0-9a-f]{6}$", preset);
            Assert.Equal(preset, TeamColors.Normalize(preset));
        });
        Assert.Equal(
            TeamColors.Presets.Count,
            TeamColors.Presets.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    /// <summary>
    /// Хост P2P-матча передаёт настройки комнаты в состояние матча.
    /// </summary>
    [Fact]
    public void HostSession_PublishesRoomSettings()
    {
        var settings = new RoomSettings
        {
            ScoreToWin = 4,
            AllowSameKind = false,
            AllowEjection = false,
            GravityScale = 0.5f
        };
        var session = new HostGameSession(
            PlaneKind.Biplane,
            PlaneKind.Pterodactyl,
            seed: 5,
            settings: settings);

        Assert.Equal(4, session.Settings.ScoreToWin);
        Assert.False(session.Settings.AllowEjection);
        Assert.Equal(0.5f, session.Settings.GravityScale);

        session.Start();
        var hostInfo = session.BuildInfo("ABC123", 0);
        var guestInfo = session.BuildInfo("ABC123", 1);

        Assert.Equal(4, hostInfo.Settings.ScoreToWin);
        Assert.False(hostInfo.Settings.AllowSameKind);
        Assert.False(guestInfo.Settings.AllowEjection);
        Assert.Equal(0.5f, guestInfo.Settings.GravityScale);
    }

    /// <summary>
    /// Цвет команды доезжает до гостя через информацию о комнате.
    /// </summary>
    [Fact]
    public void HostSession_PublishesTeamColor()
    {
        var color = TeamColors.Presets[4];
        var session = new HostGameSession(
            PlaneKind.Biplane,
            PlaneKind.Pterodactyl,
            seed: 7,
            settings: new RoomSettings { TeamColor = color });

        var guestInfo = session.BuildInfo("ABC123", 1);

        Assert.Equal(color, guestInfo.Settings.TeamColor);
    }

    /// <summary>
    /// Локальная сессия с ботом тоже уважает пользовательский лимит.
    /// </summary>
    [Fact]
    public void GameSession_AppliesRoomSettings()
    {
        var session = new GameSession(
            PlaneKind.Biplane,
            seed: 6,
            settings: new RoomSettings { ScoreToWin = 3 });

        Assert.Equal(3, session.Settings.ScoreToWin);
    }
}
