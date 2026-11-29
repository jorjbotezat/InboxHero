#:property TargetFramework=net11.0
#:property Nullable=enable
#:property ImplicitUsings=enable
#:property TreatWarningsAsErrors=true

using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

using InboxHero.Scripts.CheckDotNetMajor;

bool dryRun = args.Any(arg => string.Equals(arg, "--dry-run", StringComparison.OrdinalIgnoreCase));

using HttpClient httpClient = new();
httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("InboxHero-DotNetMajorWatch/1.0");

await DotNetMajorWatcher.RunAsync(httpClient, dryRun);

namespace InboxHero.Scripts.CheckDotNetMajor
{
    internal sealed record DotNetReleaseInfo(
        int Major,
        string Channel,
        string LatestRelease,
        string SupportPhase,
        string ReleaseType);

    internal static partial class DotNetMajorWatcher
    {
        private const string DotNetPropsPath = "Directory.Build.props";

        public static async Task RunAsync(HttpClient httpClient, bool dryRun)
        {
            (string currentTfm, int currentMajor) = await ReadCurrentVersionAsync();
            DotNetReleaseInfo latest = await FetchLatestGaReleaseAsync(httpClient);

            Console.WriteLine(
                $".NET: current={currentTfm} (v{currentMajor}), latest GA={latest.LatestRelease} (channel {latest.Channel}, {latest.SupportPhase})");

            if (latest.Major <= currentMajor)
            {
                return;
            }

            string title = $"chore(deps): .NET {latest.Major} major upgrade available";
            if (await HasExistingIssueAsync(title))
            {
                Console.WriteLine($"Issue already exists: {title}");
                return;
            }

            string body = BuildIssueBody(currentTfm, currentMajor, latest);
            if (dryRun)
            {
                Console.WriteLine($"[dry-run] Would create issue: {title}");
                Console.WriteLine(body);
                return;
            }

            await InvokeGhAsync(["issue", "create", "--title", title, "--label", "enhancement", "--body", body]);
            Console.WriteLine($"Created issue: {title}");
        }

        private static async Task<(string Tfm, int Major)> ReadCurrentVersionAsync()
        {
            string propsContent = await File.ReadAllTextAsync(DotNetPropsPath);
            Match match = TargetFrameworkRegex().Match(propsContent);
            if (!match.Success)
            {
                throw new InvalidOperationException($"Unable to parse TargetFramework from {DotNetPropsPath}");
            }

            int currentMajor = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            string currentTfm = $"net{match.Groups[1].Value}.{match.Groups[2].Value}";
            return (currentTfm, currentMajor);
        }

        private static async Task<DotNetReleaseInfo> FetchLatestGaReleaseAsync(HttpClient httpClient)
        {
            string? overrideUrl = Environment.GetEnvironmentVariable("DOTNET_RELEASES_URL");
            Uri releasesUri = !string.IsNullOrWhiteSpace(overrideUrl)
                ? new Uri(overrideUrl, UriKind.Absolute)
                : new UriBuilder(Uri.UriSchemeHttps, "dotnetcli.blob.core.windows.net")
                {
                    Path = "dotnet/release-metadata/releases-index.json",
                }.Uri;

            using HttpResponseMessage response = await httpClient.GetAsync(releasesUri);
            response.EnsureSuccessStatusCode();

            await using Stream stream = await response.Content.ReadAsStreamAsync();
            using JsonDocument doc = await JsonDocument.ParseAsync(stream);

            if (!doc.RootElement.TryGetProperty("releases-index", out JsonElement index)
                || index.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidOperationException("No GA .NET releases found in releases-index.json");
            }

            DotNetReleaseInfo? latest = index.EnumerateArray()
                .Select(ParseGaRelease)
                .OfType<DotNetReleaseInfo>()
                .OrderByDescending(r => r.Major)
                .FirstOrDefault();

            return latest ?? throw new InvalidOperationException("No GA .NET releases found in releases-index.json");
        }

        private static DotNetReleaseInfo? ParseGaRelease(JsonElement entry)
        {
            string supportPhase = ReadString(entry, "support-phase");
            if (!string.Equals(supportPhase, "active", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(supportPhase, "maintenance", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            string channel = ReadString(entry, "channel-version");
            Match match = ChannelVersionRegex().Match(channel);
            if (!match.Success)
            {
                return null;
            }

            int major = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            return new DotNetReleaseInfo(
                major,
                channel,
                ReadString(entry, "latest-release"),
                supportPhase,
                ReadString(entry, "release-type"));
        }

        private static string ReadString(JsonElement element, string propertyName) =>
            element.TryGetProperty(propertyName, out JsonElement prop) ? prop.GetString() ?? string.Empty : string.Empty;

        private static string BuildIssueBody(string currentTfm, int currentMajor, DotNetReleaseInfo latest)
        {
            string releaseTypeLabel = string.IsNullOrWhiteSpace(latest.ReleaseType)
                ? "GA"
                : latest.ReleaseType.ToUpperInvariant();

            return string.Join(
                '\n',
                "A new GA major version of .NET is available.",
                string.Empty,
                $"- **Current TargetFramework:** `{currentTfm}` (.NET {currentMajor})",
                $"- **Latest GA release:** `{latest.LatestRelease}` (channel `{latest.Channel}`, {releaseTypeLabel} / {latest.SupportPhase})",
                $"- **Configuration file:** `{DotNetPropsPath}`",
                string.Empty,
                "### Upgrade Checklist",
                $"- [ ] Review [.NET {latest.Major} breaking changes](https://learn.microsoft.com/en-us/dotnet/core/compatibility/{latest.Channel})",
                "- [ ] Update `<TargetFramework>` in `Directory.Build.props` and SDK version in `global.json` / CI workflows",
                "- [ ] Upgrade `Microsoft.EntityFrameworkCore*`, `Npgsql*`, `Aspire*`, and `Microsoft.Extensions.*` packages in `Directory.Packages.props`",
                "- [ ] Build and test `InboxHero.Backend.slnf` in Release mode (`dotnet test InboxHero.Backend.slnf -c Release`)",
                "- [ ] Verify Dockerfiles, Aspire AppHost, and SonarCloud quality gate");
        }

        private static async Task<bool> HasExistingIssueAsync(string title)
        {
            string json = await InvokeGhAsync(
                ["issue", "list", "--state", "all", "--search", title, "--json", "title", "--limit", "100"]);

            using JsonDocument doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Array
                && doc.RootElement.EnumerateArray()
                    .Any(issue => string.Equals(ReadString(issue, "title"), title, StringComparison.Ordinal));
        }

        private static async Task<string> InvokeGhAsync(string[] arguments)
        {
            ProcessStartInfo startInfo = new(ResolveGhExecutablePath(), arguments)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };

            using Process process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Failed to start gh process.");

            string[] streams = await Task.WhenAll(
                process.StandardOutput.ReadToEndAsync(),
                process.StandardError.ReadToEndAsync());
            await process.WaitForExitAsync();

            return process.ExitCode == 0
                ? streams[0]
                : throw new InvalidOperationException($"gh exited with code {process.ExitCode}: {streams[1].Trim()}");
        }

        private static string ResolveGhExecutablePath()
        {
            string? explicitPath = Environment.GetEnvironmentVariable("GH_PATH");
            if (!string.IsNullOrWhiteSpace(explicitPath) && File.Exists(explicitPath))
            {
                return Path.GetFullPath(explicitPath);
            }

            string exeName = OperatingSystem.IsWindows() ? "gh.exe" : "gh";
            string? match = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
                .Select(dir => Path.Combine(dir.Trim(), exeName))
                .FirstOrDefault(File.Exists);

            return match is not null
                ? Path.GetFullPath(match)
                : throw new FileNotFoundException($"Could not locate '{exeName}' on PATH.");
        }

        [GeneratedRegex(@"<TargetFramework>net(\d+)\.(\d+)</TargetFramework>", RegexOptions.None, 5000)]
        private static partial Regex TargetFrameworkRegex();

        [GeneratedRegex(@"^(\d+)\.(\d+)$", RegexOptions.None, 5000)]
        private static partial Regex ChannelVersionRegex();
    }
}
