namespace PsstServer;

record SecretRecord(
    string Name,
    string Value,
    List<string> Tags,
    string CreatedAt,
    string UpdatedAt);

record SecretMetaRecord(
    string Name,
    List<string> Tags,
    string CreatedAt,
    string UpdatedAt);

record HistoryEntryRecord(
    int Version,
    List<string> Tags,
    string ArchivedAt);

record SetSecretRequest(string Value, List<string>? Tags);
record SetTagsRequest(List<string> Tags);
record RollbackRequest(int Version);
record HistoryVersionResponse(string Value);
record VaultRecord(string Name, string CreatedAt);
