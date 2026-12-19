namespace InboxHero.AppHost.Tests;

internal static class TestEnvironmentHelper
{
    public static async Task<Dictionary<string, object>> EvaluateEnvironmentAsync(IResource resource)
    {
        var env = new Dictionary<string, object>(StringComparer.Ordinal);
        var context = new EnvironmentCallbackContext(
            new DistributedApplicationExecutionContext(DistributedApplicationOperation.Run),
            resource,
            env,
            TestContext.Current.CancellationToken);

        foreach (var annotation in resource.Annotations.OfType<EnvironmentCallbackAnnotation>())
        {
            await annotation.Callback(context);
        }

        return env;
    }
}
