using BattleLibrary.Domain.Accounts;
using BattleLibrary.Domain.Games;
using Xunit;

namespace BattleLibrary.Tests;

public class GameSessionControlTests
{
    private static readonly Guid Host = Guid.CreateVersion7();
    private static readonly Guid Friend = Guid.CreateVersion7();
    private static readonly GameSession Session = new() { CreatedByUserId = Host };

    private static GameParticipant Player(Guid userId) => new() { UserId = userId };
    private static GameParticipant Guest(string name) => new() { GuestName = name };

    [Fact]
    public void Player_controls_own_seat() =>
        Assert.True(Session.CanControl(Player(Friend), Friend));

    [Fact]
    public void Player_cannot_control_another_players_seat() =>
        Assert.False(Session.CanControl(Player(Friend), Host));

    [Fact]
    public void Host_controls_guest_seats() =>
        Assert.True(Session.CanControl(Guest("Alex"), Host));

    [Fact]
    public void Non_host_cannot_control_guest_seats() =>
        Assert.False(Session.CanControl(Guest("Alex"), Friend));

    [Fact]
    public void Guest_display_name_is_the_guest_name()
    {
        var guest = Guest("Alex");
        Assert.True(guest.IsGuest);
        Assert.Equal("Alex", guest.DisplayName);
    }

    [Fact]
    public void Player_display_name_is_the_username()
    {
        var player = new GameParticipant { UserId = Friend, User = new User { Username = "sam" } };
        Assert.False(player.IsGuest);
        Assert.Equal("sam", player.DisplayName);
    }
}
