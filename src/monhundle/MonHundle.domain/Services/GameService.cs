
using System.Security.Authentication;
using Microsoft.Extensions.Logging;
using MonHundle.domain.Entities;
using MonHundle.domain.Entities.DAL;
using MonHundle.domain.Entities.DAL.JsonStructs;
using MonHundle.domain.Entities.DAL.Mappers;
using MonHundle.domain.Entities.DTO;
using MonHundle.domain.Enums;
using MonHundle.domain.Exceptions;
using MonHundle.domain.Interfaces.DataAccess;
using MonHundle.domain.Interfaces.Services;
using MonHundle.domain.Rules;

namespace MonHundle.domain.Services;

public class GameService : IGameService
{
    private readonly ILogger<GameService> _logger;
    private readonly IGameDataAccess _gameDataAccess;
    private readonly IMonsterService _monsterService;

    public GameService(ILogger<GameService> logger, IMonsterService monsterService, IGameDataAccess gameDataAccess)
    {
        _logger = logger;
        _monsterService = monsterService ?? throw new ArgumentNullException(nameof(monsterService));
        _gameDataAccess = gameDataAccess ?? throw new ArgumentNullException(nameof(gameDataAccess));
    }
    
    /**
     * <summary> Initiate a new game session with a unique identifier owned by the userId. Also save the new game in database </summary>
     * <param name="player"> Player starting the game </param>
     * <returns> "bare" Game object with a newly created identifier </returns>
     */
    public async Task<Game> CreateUnlimitedGameSessionWithRandomMonster(Player player)
    {
        Game game = new Game
        {
            Id = Guid.NewGuid(), 
            Answer = await _monsterService.getRandomMonster(),
            GameMode = GameModes.Unlimited,
            PlayerId = player.PlayerUid,
            StartTime = DateTime.UtcNow,
        };
        
        await _gameDataAccess.CreateGame(game);
        _logger.LogInformation("Created game (unlimited mode) {gameId} for {playerId}", game.Id, player.PlayerUid);
        return game;
    }
    
    public async Task<Game> CreateGame(GameModes mode, Player player, GuessableMonster monster)
    {
        Game game = new Game
        {
            Id = Guid.NewGuid(), 
            Answer = monster,
            GameMode = mode,
            PlayerId = player.PlayerUid,
            StartTime = DateTime.UtcNow,
        };
        
        await _gameDataAccess.CreateGame(game);
        _logger.LogInformation(
            "Created game ({modeStr} mode) {gameId} for {playerId}",
            mode.ToString(), game.Id, player.PlayerUid
        );
        return game;
    }

    /**
     * <summary>Used to make a game progress, by comparing the guess to the answer and saving the new state</summary>
     * <param name="gameId"> Unique identifier of the game to update </param>
     * <param name="guess"> Monster data of the guess made </param>
     * <param name="player"> player who made the guess </param>
     * <returns>Structure containing the necessary information to update client on the game state</returns>
     */
    public async Task<(MonsterGuessDTO, GameStates)> MakeGuess(Guid gameId, GuessableMonster guess, Player player)
    {
        if (!player.Id.HasValue)
        {
            _logger.LogWarning("Attempted to make guess for {gameId} but game owner not provided", gameId);
            throw new AuthenticationException("no game owner provided");
        }
        
        GameSession game = await _gameDataAccess.GetGame(gameId, player.Id.Value);
        DateTime now = DateTime.UtcNow;
        if (!GameLifecycle.CanAcceptGuess(game, now))
        {
            await ApplyExpiration(game, now);
            throw new GameClosedException($"attempted to make guess for {gameId} but game cannot accept any more guess");
        }
        
        GuessableMonster answerMonster = await _monsterService.getMonsterFromId(game.AnswerMonsterId);
        MonsterComparisonResult comparisonResult = answerMonster.compareTo(guess);

        GameStates stateAfterGuess = GameLifecycle.GetGameStateAfterGuess(game, guess);
        
        await SaveNewGuess(game, guess, comparisonResult, stateAfterGuess);

        // create response obj
        MonsterGuessDTO monsterGuessDto = new MonsterGuessDTO(
            guess.GetCode(), 
            MonsterCriteriaDTO.ToDto(guess.GetCriterias()), 
            comparisonResult
        );
        
        
        return (monsterGuessDto, stateAfterGuess);
    }

    public async Task<Game?> ResumeGame(Guid gameId, Player player)
    {
        if (!player.Id.HasValue)
        {
            _logger.LogWarning("Attempted to resume game {gameId} but game owner not provided", gameId);
            throw new AuthenticationException("no game owner provided");
        }
        
        GameSession gameData = await _gameDataAccess.GetGame(gameId, player.Id.Value);
        DateTime now = DateTime.UtcNow;
        if (!GameLifecycle.CanAcceptGuess(gameData, now))
        {
            await ApplyExpiration(gameData, now);
            if (gameData.State == GameStates.Expired)
            {
                return null;
            }
        }

        GuessableMonster answer = await _monsterService.getMonsterFromId(gameData.AnswerMonsterId);

        return GameSessionMapper.ToDto(gameData, player, answer);
    }

    /**
     * <summary>
     * Update the game object in database with the following:
     * - add the new guess
     * - update the state if guess is right
     * </summary>
     * <param name="game"> game data object, reflects the game state before the guess</param>
     * <param name="guess"> guess provided by the player </param>
     * <param name="comparisonResult"> structure containing the result of the comparison of all criterias </param>
     * <param name="stateAfterGuess"> new state of the game </param>
     */
    private async Task SaveNewGuess(GameSession game, GuessableMonster guess, MonsterComparisonResult comparisonResult, GameStates stateAfterGuess)
    {
        DateTime now = DateTime.UtcNow;
        game.LastUpdate = now;
        game.State = stateAfterGuess;
        game.GameGuesses.Add(new GameGuessStruct() {
            MonsterCode = guess.GetCode(), 
            Criterias = new GameCriteriaStruct(guess.GetCriterias()),
            Comparisons = new GameComparisonStruct(comparisonResult),
        });

        if (stateAfterGuess == GameStates.Win)
        {
            game.EndTime = now;
        }
        
        await _gameDataAccess.SaveGame(game);
    }

    public async Task<Game?> GetDailyGameForPlayerAtDate(DateTime date, Player player)
    {
        if (!player.Id.HasValue)
        {
            _logger.LogWarning("Attempted to get daily game for date {gameDate} but game owner not provided", date.Date);
            throw new AuthenticationException("no game owner provided");
        }
        
        GameSession? session = await _gameDataAccess.GetDailyGameForPlayerAtDate(date, player.Id.Value);
        
        if (session == null)
        {
            return null;
        }
        
        GuessableMonster answer = await _monsterService.getMonsterFromId(session.AnswerMonsterId);
        
        return GameSessionMapper.ToDto(session, player, answer);
    }

    private async Task ApplyExpiration(GameSession game, DateTime nowUtc)
    {
        if (GameLifecycle.ApplyExpiration(game, nowUtc))
        {
            await _gameDataAccess.SaveGame(game);
        }
    }
}