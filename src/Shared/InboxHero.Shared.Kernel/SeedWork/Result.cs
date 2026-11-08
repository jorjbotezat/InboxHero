namespace InboxHero.Shared.Kernel.SeedWork;

public sealed record class Success<T>(T Value);
public sealed record class Failure(string Error);

public union Result<T>(Success<T>, Failure);
