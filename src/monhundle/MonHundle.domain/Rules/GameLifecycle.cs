using MonHundle.domain.Entities;
using MonHundle.domain.Entities.DAL;
using MonHundle.domain.Enums;

namespace MonHundle.domain.Rules;

public static class GameLifecycle
{
    private static readonly TimeSpan UnlimitedLifetime = TimeSpan.FromDays(7);
    
    public static bool IsExpired(GameSession game, DateTime nowUtc)
    {

        switch (game.State)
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
    
    /**
     * <summary> Identify the state of the game after the guess </summary>
     * <param name="game"> game data object, reflects the game state before the guess</param>
     * <param name="guess"> guess provided by the player </param>
     *
     * <returns> the state after the guess </returns>
     */
    public static GameStates GetGameStateAfterGuess(GameSession game, GuessableMonster guess)
    {
        return game.AnswerMonsterId == guess.GetId() ? GameStates.Win : GameStates.Ongoing;
    }

    /**
     * <summary> verify the game is in a state where it can accept guesses</summary>
     * <param name="game"> game data object</param>
     * <param name="nowUtc"> time of verification to consider</param>
     * <returns>true if the game can accept new guesses</returns> 
     */
    public static bool CanAcceptGuess(GameSession game, DateTime nowUtc)
    {
        return game.State == GameStates.Ongoing && !IsExpired(game, nowUtc);
    }

    /**
     * <summary> Checks the expiration status of a gameSession and sets the state to expired if necessary.
     * Boolean result indicate whether the state has been altered on not</summary>
     * <param name="game"> game data object</param>
     * <param name="nowUtc"> time of verification to consider</param>
     * <returns>true if the game state has been set to expired, false otherwise</returns>
     */
    public static bool ApplyExpiration(GameSession game, DateTime nowUtc)
    {
        if (game.State != GameStates.Ongoing || !IsExpired(game, nowUtc))
        {
            return false;
        }

        game.State = GameStates.Expired;
        return true;
    }
}