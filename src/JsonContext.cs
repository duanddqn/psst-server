using System.Text.Json.Serialization;

namespace PsstServer;

[JsonSerializable(typeof(SecretRecord))]
[JsonSerializable(typeof(SecretMetaRecord))]
[JsonSerializable(typeof(HistoryEntryRecord))]
[JsonSerializable(typeof(SetSecretRequest))]
[JsonSerializable(typeof(SetTagsRequest))]
[JsonSerializable(typeof(RollbackRequest))]
[JsonSerializable(typeof(HistoryVersionResponse))]
[JsonSerializable(typeof(List<SecretMetaRecord>))]
[JsonSerializable(typeof(List<HistoryEntryRecord>))]
[JsonSerializable(typeof(VaultRecord))]
[JsonSerializable(typeof(List<VaultRecord>))]
[JsonSerializable(typeof(List<string>))]
[JsonSerializable(typeof(Dictionary<string, string>))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, UseStringEnumConverter = false)]
internal partial class AppJsonContext : JsonSerializerContext;
