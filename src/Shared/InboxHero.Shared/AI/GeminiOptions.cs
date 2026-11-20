namespace InboxHero.Shared.AI;

public sealed class GeminiOptions
{
    public const string SectionName = "Gemini";

    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "gemini-3.8-flash";
    public string[] FallbackModels { get; set; } = ["gemini-3.8-flash-lite", "gemini-2.5-flash-lite"];
    public string EmbeddingModel { get; set; } = "text-embedding-004";
    public int EmbeddingDimensions { get; set; } = 768;
    public int RequestTimeoutSeconds { get; set; } = 45;
}
