namespace MonHundle.domain.Entities.DTO;

public record TriesBucketDTO(
    int MinTries, 
    int? MaxTries, 
    int Count
);