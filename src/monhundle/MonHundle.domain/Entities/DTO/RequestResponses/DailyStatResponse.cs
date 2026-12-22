namespace MonHundle.domain.Entities.DTO;

public record DailyStatResponse(
    DateOnly Day,
    int PlayerTries,
    DailyCommunityStatsDTO? Community
);