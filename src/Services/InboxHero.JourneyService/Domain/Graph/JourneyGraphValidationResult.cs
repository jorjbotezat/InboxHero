namespace InboxHero.JourneyService.Domain.Graph;

public sealed record JourneyGraphValidationResult(bool IsValid, IReadOnlyList<string> Errors)
{
    public static JourneyGraphValidationResult Valid() => new(true, []);
    public static JourneyGraphValidationResult Invalid(IReadOnlyList<string> errors) => new(false, errors);
}
