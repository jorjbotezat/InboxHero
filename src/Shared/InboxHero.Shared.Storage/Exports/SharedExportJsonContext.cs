namespace InboxHero.Shared.Exports;

/// <summary>
/// Source-generated JSON context for shared export snapshots serialized to Redis.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(ExportJobSnapshot))]
[JsonSerializable(typeof(ExportJobStatus))]
internal sealed partial class SharedExportJsonContext : JsonSerializerContext;
