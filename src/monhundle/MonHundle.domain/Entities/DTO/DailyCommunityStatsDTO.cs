namespace MonHundle.domain.Entities.DTO;

public record DailyCommunityStatsDTO(
    int PlayerCount,
    List<TriesBucketDTO> TriesDistribution,
    double Percentile
);