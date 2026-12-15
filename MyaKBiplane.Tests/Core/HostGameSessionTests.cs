using System.Text.Json;
using MyaKBiplane.Core.Simulation;
using MyaKBiplane.Game;
using MyaKBiplane.Shared.Contracts;

namespace MyaKBiplane.Tests.Core;

/// <summary>
/// Проверки хоста P2P-матча: классы аппаратов, пауза и реванш.
/// </summary>
public sealed class HostGameSessionTests
{
    private static readonly int[] ZeroScores = [0, 0];

    [Theory]
    [InlineData(PlaneKind.Biplane, PlaneKind.Pterodactyl)]
    [InlineData(PlaneKind.Pterodactyl, PlaneKind.Biplane)]
    [InlineData(PlaneKind.Pterodactyl, PlaneKind.Pterodactyl)]
    [InlineData(PlaneKind.Biplane, PlaneKind.Biplane)]
    public void Start_uses_kind_chosen_by_each_player(
        PlaneKind hostKind,
        PlaneKind guestKind)
    {
        var session = new HostGameSession(hostKind, guestKind, seed: 42);
        session.Start();

        using var hostSnapshot = JsonDocument.Parse(session.CreateSnapshotPairJson().Host);
        using var guestSnapshot = JsonDocument.Parse(session.CreateSnapshotPairJson().Guest);

        var hostPlanes = hostSnapshot.RootElement.GetProperty("planes").EnumerateArray().ToArray();
        var guestPlanes = guestSnapshot.RootElement.GetProperty("planes").EnumerateArray().ToArray();

        Assert.Equal(PlaneKindNames.ToName(hostKind), hostPlanes[0].GetProperty("kind").GetString());
        Assert.Equal(PlaneKindNames.ToName(guestKind), hostPlanes[1].GetProperty("kind").GetString());
        Assert.Equal(PlaneKindNames.ToName(hostKind), guestPlanes[0].GetProperty("kind").GetString());
        Assert.Equal(PlaneKindNames.ToName(guestKind), guestPlanes[1].GetProperty("kind").GetString());
        Assert.Equal(1, guestSnapshot.RootElement.GetProperty("yourSlot").GetInt32());
    }

    [Fact]
    public void Rematch_can_start_with_new_aircraft_kinds()
    {
        var session = new HostGameSession(PlaneKind.Biplane, PlaneKind.Pterodactyl, seed: 13);
        session.Start();

        Assert.True(session.TogglePause(slot: 0));
        Assert.True(session.SetKind(0, PlaneKind.Pterodactyl));
        Assert.Equal(PlaneKind.Pterodactyl, session.HostKind);
        Assert.Equal(PlaneKind.Pterodactyl, session.GuestKind);

        Assert.True(session.TogglePause(slot: 0));
        Assert.True(session.OfferRematch(slot: 0));
        Assert.True(session.OfferRematch(slot: 1));
        Assert.Equal("playing", session.Status);

        using var snapshot = JsonDocument.Parse(session.CreateSnapshotJson(0));
        var planes = snapshot.RootElement.GetProperty("planes").EnumerateArray().ToArray();
        Assert.All(planes, plane =>
            Assert.Equal(PlaneKindNames.ToName(PlaneKind.Pterodactyl),
                plane.GetProperty("kind").GetString()));
    }

    [Fact]
    public void Rematch_kind_change_respects_same_kind_restriction()
    {
        var session = new HostGameSession(
            PlaneKind.Biplane,
            PlaneKind.Pterodactyl,
            seed: 17,
            settings: new RoomSettings { AllowSameKind = false });
        session.Start();

        Assert.True(session.TogglePause(slot: 0));
        Assert.True(session.SetKind(0, PlaneKind.Pterodactyl));
        Assert.Equal(PlaneKind.Pterodactyl, session.HostKind);
        Assert.Equal(PlaneKind.Biplane, session.GuestKind);

        Assert.False(session.SetKind(0, PlaneKind.Pterodactyl));
        Assert.False(session.SetKind(1, PlaneKind.Pterodactyl));
        Assert.Equal(PlaneKind.Biplane, session.GuestKind);
    }

    [Fact]
    public void Kind_change_is_ignored_during_play()
    {
        var session = new HostGameSession(PlaneKind.Biplane, PlaneKind.Pterodactyl, seed: 19);
        session.Start();

        Assert.False(session.SetKind(0, PlaneKind.Pterodactyl));
        Assert.Equal(PlaneKind.Biplane, session.HostKind);
    }

    [Fact]
    public void Pause_stops_simulation_until_resumed()
    {
        var session = new HostGameSession(PlaneKind.Biplane, PlaneKind.Pterodactyl, seed: 7);
        session.Start();
        session.SetInput(0, new InputState { Thrust = 1f, Turn = 1f });

        for (var i = 0; i < 30; i++)
        {
            session.Update(1f / 60f);
        }

        Assert.True(session.TogglePause(slot: 1));
        Assert.Equal("paused", session.Status);
        Assert.Equal(1, session.PausedBySlot);

        using var before = JsonDocument.Parse(session.CreateSnapshotJson(0));
        var beforeX = before.RootElement.GetProperty("planes")[0].GetProperty("x").GetSingle();

        for (var i = 0; i < 30; i++)
        {
            session.Update(1f / 60f);
        }

        using var after = JsonDocument.Parse(session.CreateSnapshotJson(0));
        var afterX = after.RootElement.GetProperty("planes")[0].GetProperty("x").GetSingle();
        Assert.Equal(beforeX, afterX);

        Assert.True(session.TogglePause(slot: 0));
        Assert.Equal("playing", session.Status);
    }

    [Fact]
    public void Rematch_starts_when_both_players_agree()
    {
        var session = new HostGameSession(PlaneKind.Biplane, PlaneKind.Pterodactyl, seed: 11);
        session.Start();

        Assert.True(session.OfferRematch(slot: 1));
        Assert.Equal(1, session.RematchOfferSlot);
        Assert.Equal("playing", session.Status);

        Assert.True(session.OfferRematch(slot: 0));
        Assert.Null(session.RematchOfferSlot);
        Assert.Equal("playing", session.Status);

        using var snapshot = JsonDocument.Parse(session.CreateSnapshotJson(0));
        var scores = snapshot.RootElement.GetProperty("scores").EnumerateArray().Select(x => x.GetInt32()).ToArray();
        Assert.Equal(ZeroScores, scores);
    }
}
