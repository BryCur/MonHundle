using MonHundle.domain.Entities.DAL;
using MonHundle.domain.Enums;

namespace MonHundle.domain.Rules;

public static class GameLifecycle
{
    private static readonly TimeSpan UnlimitedLifetime = TimeSpan.FromDays(7);
    
    public static bool IsExpired(GameSession game, DateTime nowUtc)
    {
        if (!Enum.TryParse(game.State, out GameStates state))
        {
            throw new ArgumentException($"Game state '{game.State}' is not a valid state.");
        }

        switch (state)
        {
            case GameStates.Win: return false;
            case GameStates.Expired: return true;
        }

        return game.GameMode switch
        {
            GameModes.Daily => game.StartTime.Date < nowUtc.Date,
            GameModes.Unlimited => nowUtc - game.StartTime >= UnlimitedLifetime,
            _ => throw new ArgumentOutOfRangeException(nameof(game), game.GameMode, $"Game {game.Id} was found in uncovered mode {game.GameMode}")
        };
    }
}