namespace MonHundle.domain.Entities.DTO;

public record DailyCommunityStatsDTO(
    int PlayerCount,
    List<TriesCountDTO> TriesDistribution,
    double Percentile
);