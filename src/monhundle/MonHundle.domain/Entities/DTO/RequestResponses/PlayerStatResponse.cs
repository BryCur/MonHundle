using MonHundle.domain.Enums;

namespace MonHundle.domain.Entities.DTO;

public record PlayerStatResponse(
    GameModes GameMode,
    int FinishedGamesCount,
    int WinsCount,
    double? WinRate,
    int? CurrentStreak,
    int? BestStreak,
    List<TriesBucketDTO> WinsByTry,
    FavouriteOpeningDTO? FavouriteOpening
);