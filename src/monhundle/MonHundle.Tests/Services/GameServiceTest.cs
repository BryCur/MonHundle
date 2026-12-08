
using System.Security.Authentication;
using Microsoft.Extensions.Logging.Abstractions;
using MonHundle.domain.Entities;
using MonHundle.domain.Entities.Criterias;
using MonHundle.domain.Entities.DAL;
using MonHundle.domain.Entities.DAL.JsonStructs;
using MonHundle.domain.Entities.DTO;
using MonHundle.domain.Enums;
using MonHundle.domain.Exceptions;
using MonHundle.domain.Interfaces.DataAccess;
using MonHundle.domain.Interfaces.Services;
using MonHundle.domain.Services;
using Moq;

namespace MonHundle.Tests.Services;


public class GameServiceTest
{
    private readonly Mock<IMonsterService> _monsterServiceMock = new ();
    private readonly Mock<IGameDataAccess> _gameDataAccessMock = new ();
    private readonly NullLogger<GameService> _loggerMock = new ();
    
    private readonly Player _currentPlayer = new ()
    {
        Id = 1,
        PlayerUid = Guid.NewGuid()
    };
    
    [Fact]
    public async Task CreateUnlimitedGame_should_create_a_new_unlimited_game_by_default()
    {
        GameService service = new GameService(_loggerMock, _monsterServiceMock.Object, _gameDataAccessMock.Object);
        
        Game game = await service.CreateUnlimitedGameSessionWithRandomMonster(_currentPlayer);
        
        Assert.NotNull(game);
        Assert.NotEqual(Guid.Empty, game.Id);
        Assert.Equal(_currentPlayer.PlayerUid, game.PlayerId);
        Assert.Equal(GameModes.Unlimited, game.GameMode);
        _monsterServiceMock.Verify(s => s.getRandomMonster(), Times.Once);
        _gameDataAccessMock.Verify(s => s.CreateGame(game), Times.Once);
    }
    
    [Fact]
    public async Task CreateGame_should_create_a_new_of_specified_mode()
    {
        GameService service = new GameService(_loggerMock, _monsterServiceMock.Object, _gameDataAccessMock.Object);
        GuessableMonster defaultMonster = GetDefaultGuessableMonster();
        
        Game game = await service.CreateGame(GameModes.Daily, _currentPlayer, defaultMonster);
        
        Assert.NotNull(game);
        Assert.NotEqual(Guid.Empty, game.Id);
        Assert.Equal(_currentPlayer.PlayerUid, game.PlayerId);
        Assert.Equal(GameModes.Daily, game.GameMode);
        Assert.Equal(game.Answer.GetCode(), defaultMonster.GetCode());
        _gameDataAccessMock.Verify(s => s.CreateGame(game), Times.Once);
    }

    [Fact]
    public async Task MakeGuess_should_update_the_game()
    {
        GameSession currentGame = new GameSession()
        {
            Id = 1,
            GameUid = Guid.NewGuid(),
            PlayerId = _currentPlayer.Id!.Value,
            AnswerMonsterId = 1,
            State = GameStates.Ongoing,
            GameGuesses = [],
        };
        GuessableMonster guess = GetDefaultGuessableMonster();
        GameSession? gameAfterGuess = null;
        
        GameGuessStruct addedGuess = new GameGuessStruct()
        {
            MonsterCode = guess.GetCode(),
            Criterias = new GameCriteriaStruct(guess.GetCriterias()),
            Comparisons = new GameComparisonStruct(guess.compareTo(guess)),
        };
        
        _gameDataAccessMock.Setup(mock => mock.GetGame(currentGame.GameUid, _currentPlayer.Id!.Value))
            .ReturnsAsync(currentGame);
        _gameDataAccessMock.Setup(mock => mock.SaveGame(It.IsAny<GameSession>()))
            .Callback<GameSession>(gameParam => gameAfterGuess = gameParam); // intercept the parameter from the saveGame
        _monsterServiceMock.Setup(mock => mock.getMonsterFromId(currentGame.AnswerMonsterId))
            .ReturnsAsync(guess);
        
        GameService service = new GameService(_loggerMock, _monsterServiceMock.Object, _gameDataAccessMock.Object);
        
        (MonsterGuessDTO guessResult, GameStates stateAfterGuess) = await service.MakeGuess(currentGame.GameUid, guess, _currentPlayer);

        _gameDataAccessMock.Verify(mock => mock.SaveGame(It.IsAny<GameSession>()), Times.Once);
        Assert.NotNull(gameAfterGuess);
        Assert.Contains(addedGuess, gameAfterGuess.GameGuesses);
        Assert.Equal(guessResult.MonsterCode, guess.GetCode());
        Assert.Equal(GameStates.Win, stateAfterGuess);
        Assert.NotNull(gameAfterGuess.EndTime);
        Assert.Equal(gameAfterGuess.LastUpdate, gameAfterGuess.EndTime);
    }
    
    [Fact]
    public async Task MakeGuess_continue_game_if_not_right_answer()
    {
        GameSession currentGame = new GameSession()
        {
            Id = 1,
            GameUid = Guid.NewGuid(),
            PlayerId = _currentPlayer.Id!.Value,
            AnswerMonsterId = 2,
            State = GameStates.Ongoing,
            GameGuesses = [],
        };
        GuessableMonster guess = GetDefaultGuessableMonster();
        
        _gameDataAccessMock.Setup(mock => mock.GetGame(currentGame.GameUid, _currentPlayer.Id!.Value))
            .ReturnsAsync(currentGame);
        _monsterServiceMock.Setup(mock => mock.getMonsterFromId(currentGame.AnswerMonsterId))
            .ReturnsAsync(guess);
        
        GameService service = new GameService(_loggerMock, _monsterServiceMock.Object, _gameDataAccessMock.Object);
        (MonsterGuessDTO guessResult, GameStates stateAfterGuess) = await service.MakeGuess(currentGame.GameUid, guess, _currentPlayer);
        
        Assert.NotNull(guessResult);
        Assert.Equal(GameStates.Ongoing, stateAfterGuess);
        Assert.Null(currentGame.EndTime);
    }

    [Fact]
    public async Task MakeGuess_should_throw_exception_if_player_not_valid()
    {
        GameSession currentGame = new GameSession()
        {
            Id = 1,
            GameUid = Guid.NewGuid(),
            PlayerId = _currentPlayer.Id!.Value,
            AnswerMonsterId = 2,
            State = GameStates.Ongoing,
            GameGuesses = [],
        };
        GuessableMonster guess = GetDefaultGuessableMonster();
        
        GameService service = new GameService(_loggerMock, _monsterServiceMock.Object, _gameDataAccessMock.Object);

        await Assert.ThrowsAsync<AuthenticationException>(async () => await service.MakeGuess(
            currentGame.GameUid, guess, new Player() {Id = null, PlayerUid = Guid.Empty}));
    }
    
    [Fact]
    public async Task ResumeGame_should_throw_if_player_as_no_id_on_resume_game()
    {
        var badPlayer = new Player()
        {
            Id = null,
            PlayerUid = Guid.NewGuid()
        };
        
        GameService service = new GameService( _loggerMock, _monsterServiceMock.Object, _gameDataAccessMock.Object);
        
        await Assert.ThrowsAsync<AuthenticationException>(async () => await service.ResumeGame(Guid.NewGuid(), badPlayer));
    }
    
    [Fact]
    public async Task GetDailyGameForPlayerAtDate_should_throw_if_player_as_no_id()
    {
        var badPlayer = new Player()
        {
            Id = null,
            PlayerUid = Guid.NewGuid()
        };

        GameService service = new GameService( _loggerMock, _monsterServiceMock.Object, _gameDataAccessMock.Object);

        await Assert.ThrowsAsync<AuthenticationException>(async () => await service.GetDailyGameForPlayerAtDate(DateTime.UtcNow, badPlayer));
    }

    [Fact]
    public async Task GetDailyGameForPlayerAtDate_returns_null_when_no_session_exists()
    {
        _gameDataAccessMock.Setup(mock => mock.GetDailyGameForPlayerAtDate(It.IsAny<DateTime>(), _currentPlayer.Id!.Value))
            .ReturnsAsync((GameSession?)null);

        GameService service = new GameService(_loggerMock, _monsterServiceMock.Object, _gameDataAccessMock.Object);

        Game? game = await service.GetDailyGameForPlayerAtDate(DateTime.UtcNow, _currentPlayer);

        Assert.Null(game);
        _monsterServiceMock.Verify(mock => mock.getMonsterFromId(It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task GetDailyGameForPlayerAtDate_returns_the_mapped_game_when_a_session_exists()
    {
        GameSession session = new GameSession()
        {
            Id = 1,
            GameUid = Guid.NewGuid(),
            PlayerId = _currentPlayer.Id!.Value,
            AnswerMonsterId = 1,
            GameMode = GameModes.Daily,
            State = GameStates.Ongoing,
            GameGuesses = [],
        };
        GuessableMonster answer = GetDefaultGuessableMonster();

        _gameDataAccessMock.Setup(mock => mock.GetDailyGameForPlayerAtDate(It.IsAny<DateTime>(), _currentPlayer.Id!.Value))
            .ReturnsAsync(session);
        _monsterServiceMock.Setup(mock => mock.getMonsterFromId(session.AnswerMonsterId))
            .ReturnsAsync(answer);

        GameService service = new GameService(_loggerMock, _monsterServiceMock.Object, _gameDataAccessMock.Object);

        Game? game = await service.GetDailyGameForPlayerAtDate(DateTime.UtcNow, _currentPlayer);

        Assert.NotNull(game);
        Assert.Equal(session.GameUid, game.Id);
        Assert.Equal(GameModes.Daily, game.GameMode);
        Assert.Equal(GameStates.Ongoing, game.State);
        Assert.Same(answer, game.Answer);
    }

    [Fact]
    public async Task ResumeGame_returns_the_mapped_game()
    {
        GameSession session = new GameSession()
        {
            Id = 1,
            GameUid = Guid.NewGuid(),
            PlayerId = _currentPlayer.Id!.Value,
            AnswerMonsterId = 1,
            GameMode = GameModes.Unlimited,
            State = GameStates.Ongoing,
            GameGuesses = [],
        };
        GuessableMonster answer = GetDefaultGuessableMonster();

        _gameDataAccessMock.Setup(mock => mock.GetGame(session.GameUid, _currentPlayer.Id!.Value))
            .ReturnsAsync(session);
        _monsterServiceMock.Setup(mock => mock.getMonsterFromId(session.AnswerMonsterId))
            .ReturnsAsync(answer);

        GameService service = new GameService(_loggerMock, _monsterServiceMock.Object, _gameDataAccessMock.Object);

        Game? game = await service.ResumeGame(session.GameUid, _currentPlayer);

        Assert.NotNull(game);
        Assert.Equal(session.GameUid, game.Id);
        Assert.Equal(_currentPlayer.PlayerUid, game.PlayerId);
        Assert.Equal(GameModes.Unlimited, game.GameMode);
        Assert.Same(answer, game.Answer);
        // a playable game is not written back on resume
        _gameDataAccessMock.Verify(mock => mock.SaveGame(It.IsAny<GameSession>()), Times.Never);
    }

    // ---------- game lifecycle enforcement ----------

    [Fact]
    public async Task MakeGuess_refuses_a_won_game_without_saving_it()
    {
        GameSession wonGame = SessionFor(GameModes.Unlimited, GameStates.Win, DateTime.UtcNow.AddHours(-1));
        _gameDataAccessMock.Setup(mock => mock.GetGame(wonGame.GameUid, _currentPlayer.Id!.Value))
            .ReturnsAsync(wonGame);

        GameService service = new GameService(_loggerMock, _monsterServiceMock.Object, _gameDataAccessMock.Object);

        await Assert.ThrowsAsync<GameClosedException>(() =>
            service.MakeGuess(wonGame.GameUid, GetDefaultGuessableMonster(), _currentPlayer));
        Assert.Equal(GameStates.Win, wonGame.State);
        Assert.Empty(wonGame.GameGuesses);
        _gameDataAccessMock.Verify(mock => mock.SaveGame(It.IsAny<GameSession>()), Times.Never);
    }

    [Fact]
    public async Task MakeGuess_refuses_a_game_past_its_lifetime_and_persists_the_expiration()
    {
        // yesterday's daily, still Ongoing in database
        GameSession staleDaily = SessionFor(GameModes.Daily, GameStates.Ongoing, DateTime.UtcNow.AddDays(-2));
        _gameDataAccessMock.Setup(mock => mock.GetGame(staleDaily.GameUid, _currentPlayer.Id!.Value))
            .ReturnsAsync(staleDaily);

        GameService service = new GameService(_loggerMock, _monsterServiceMock.Object, _gameDataAccessMock.Object);

        await Assert.ThrowsAsync<GameClosedException>(() =>
            service.MakeGuess(staleDaily.GameUid, GetDefaultGuessableMonster(), _currentPlayer));
        Assert.Empty(staleDaily.GameGuesses);
        _gameDataAccessMock.Verify(mock => mock.SaveGame(
            It.Is<GameSession>(gs => gs.GameUid == staleDaily.GameUid && gs.State == GameStates.Expired)), Times.Once);
    }

    [Fact]
    public async Task MakeGuess_refuses_an_already_expired_game_without_saving_it_again()
    {
        GameSession expiredGame = SessionFor(GameModes.Unlimited, GameStates.Expired, DateTime.UtcNow.AddDays(-10));
        _gameDataAccessMock.Setup(mock => mock.GetGame(expiredGame.GameUid, _currentPlayer.Id!.Value))
            .ReturnsAsync(expiredGame);

        GameService service = new GameService(_loggerMock, _monsterServiceMock.Object, _gameDataAccessMock.Object);

        await Assert.ThrowsAsync<GameClosedException>(() =>
            service.MakeGuess(expiredGame.GameUid, GetDefaultGuessableMonster(), _currentPlayer));
        _gameDataAccessMock.Verify(mock => mock.SaveGame(It.IsAny<GameSession>()), Times.Never);
    }

    [Fact]
    public async Task ResumeGame_returns_null_for_a_game_past_its_lifetime_and_persists_the_expiration()
    {
        GameSession staleUnlimited = SessionFor(GameModes.Unlimited, GameStates.Ongoing, DateTime.UtcNow.AddDays(-8));
        _gameDataAccessMock.Setup(mock => mock.GetGame(staleUnlimited.GameUid, _currentPlayer.Id!.Value))
            .ReturnsAsync(staleUnlimited);

        GameService service = new GameService(_loggerMock, _monsterServiceMock.Object, _gameDataAccessMock.Object);

        Game? game = await service.ResumeGame(staleUnlimited.GameUid, _currentPlayer);

        Assert.Null(game);
        _gameDataAccessMock.Verify(mock => mock.SaveGame(
            It.Is<GameSession>(gs => gs.GameUid == staleUnlimited.GameUid && gs.State == GameStates.Expired)), Times.Once);
        _monsterServiceMock.Verify(mock => mock.getMonsterFromId(It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task ResumeGame_returns_null_for_an_already_expired_game_without_saving_it_again()
    {
        GameSession expiredGame = SessionFor(GameModes.Daily, GameStates.Expired, DateTime.UtcNow.AddDays(-3));
        _gameDataAccessMock.Setup(mock => mock.GetGame(expiredGame.GameUid, _currentPlayer.Id!.Value))
            .ReturnsAsync(expiredGame);

        GameService service = new GameService(_loggerMock, _monsterServiceMock.Object, _gameDataAccessMock.Object);

        Game? game = await service.ResumeGame(expiredGame.GameUid, _currentPlayer);

        Assert.Null(game);
        _gameDataAccessMock.Verify(mock => mock.SaveGame(It.IsAny<GameSession>()), Times.Never);
    }

    [Fact]
    public async Task ResumeGame_still_returns_a_won_game_however_old()
    {
        // a finished daily must stay viewable, e.g. to show the result again
        GameSession wonDaily = SessionFor(GameModes.Daily, GameStates.Win, DateTime.UtcNow.AddDays(-3));
        GuessableMonster answer = GetDefaultGuessableMonster();
        _gameDataAccessMock.Setup(mock => mock.GetGame(wonDaily.GameUid, _currentPlayer.Id!.Value))
            .ReturnsAsync(wonDaily);
        _monsterServiceMock.Setup(mock => mock.getMonsterFromId(wonDaily.AnswerMonsterId))
            .ReturnsAsync(answer);

        GameService service = new GameService(_loggerMock, _monsterServiceMock.Object, _gameDataAccessMock.Object);

        Game? game = await service.ResumeGame(wonDaily.GameUid, _currentPlayer);

        Assert.NotNull(game);
        Assert.Equal(GameStates.Win, game.State);
        _gameDataAccessMock.Verify(mock => mock.SaveGame(It.IsAny<GameSession>()), Times.Never);
    }

    private GameSession SessionFor(GameModes mode, GameStates state, DateTime startTime) => new()
    {
        Id = 1,
        GameUid = Guid.NewGuid(),
        PlayerId = _currentPlayer.Id!.Value,
        AnswerMonsterId = 1,
        GameMode = mode,
        State = state,
        StartTime = startTime,
        LastUpdate = startTime,
        GameGuesses = [],
    };

    private GuessableMonster GetDefaultGuessableMonster()
    {
        return new GuessableMonster(
            1,
            "test_monster",
            new MonsterCriteria(
                new CriteriaNumber(1),
                new CriteriaNumber(1),
                new CriteriaObject<Classifications>(Classifications.Amphibian),
                new CriteriaSet<Weaknesses>(new HashSet<Weaknesses>()),
                new CriteriaSet<Diets>(new HashSet<Diets>()),
                new CriteriaSet<Afflictions>(new HashSet<Afflictions>()),
                new CriteriaSet<Habitats>(new HashSet<Habitats>())
            )
        );
    }
}