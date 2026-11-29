#:property TargetFramework=net11.0
#:property Nullable=enable
#:property ImplicitUsings=enable
#:property TreatWarningsAsErrors=true

using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

using InboxHero.Scripts.MajorUpgradeWatch;

bool dryRun = args.Any(arg => string.Equals(arg, "--dry-run", StringComparison.OrdinalIgnoreCase));

using HttpClient httpClient = new();
httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("InboxHero-MajorUpgradeWatch/1.0");

await MajorUpgradeWatcher.CheckAngularAsync(httpClient, dryRun);
await MajorUpgradeWatcher.CheckDotNetAsync(httpClient, dryRun);

namespace InboxHero.Scripts.MajorUpgradeWatch
{
    internal sealed record DotNetReleaseInfo(
        int Major,
        string Channel,
        string LatestRelease,
        string SupportPhase,
        string ReleaseType);

    internal static partial class MajorUpgradeWatcher
    {
        private const string AngularPackagePath = "src/Web/InboxHero.Web/package.json";
        private const string DotNetPropsPath = "Directory.Build.props";

        public static async Task CheckAngularAsync(HttpClient httpClient, bool dryRun)
        {
            (string currentRaw, int currentMajor) = await ReadCurrentAngularVersionAsync();
            (string latestVersion, int latestMajor) = await FetchLatestAngularVersionAsync(httpClient);

            Console.WriteLine($"Angular: current={currentRaw} (v{currentMajor}), latest={latestVersion} (v{latestMajor})");
            if (latestMajor <= currentMajor)
            {
                return;
            }

            string title = $"chore(deps): Angular {latestMajor} major upgrade available";
            string body = BuildAngularIssueBody(currentRaw, currentMajor, latestVersion, latestMajor);

            await EnsureIssueAsync(title, body, dryRun);
        }

        public static async Task CheckDotNetAsync(HttpClient httpClient, bool dryRun)
        {
            (string currentTfm, int currentMajor) = await ReadCurrentDotNetVersionAsync();
            DotNetReleaseInfo latest = await FetchLatestDotNetGaReleaseAsync(httpClient);

            Console.WriteLine(
                $".NET: current={currentTfm} (v{currentMajor}), latest GA={latest.LatestRelease} (channel {latest.Channel}, {latest.SupportPhase})");
            if (latest.Major <= currentMajor)
            {
                return;
            }

            string title = $"chore(deps): .NET {latest.Major} major upgrade available";
            string body = BuildDotNetIssueBody(currentTfm, currentMajor, latest);

            await EnsureIssueAsync(title, body, dryRun);
        }

        private static Uri BuildEndpointUri(string envVarName, string host, string path)
        {
            string? overrideUrl = Environment.GetEnvironmentVariable(envVarName);
            if (!string.IsNullOrWhiteSpace(overrideUrl))
            {
                return new Uri(overrideUrl, UriKind.Absolute);
            }

            return new UriBuilder(Uri.UriSchemeHttps, host) { Path = path }.Uri;
        }

        private static async Task<(string RawVersion, int Major)> ReadCurrentAngularVersionAsync()
        {
            string json = await File.ReadAllTextAsync(AngularPackagePath);
            using JsonDocument doc = JsonDocument.Parse(json);

            string currentRaw = doc.RootElement.TryGetProperty("dependencies", out JsonElement deps)
                && deps.TryGetProperty("@angular/core", out JsonElement core)
                ? core.GetString() ?? string.Empty
                : string.Empty;

            Match match = FirstIntegerRegex().Match(currentRaw);
            if (!match.Success)
            {
                throw new InvalidOperationException(
                    $"Unable to parse @angular/core version from {AngularPackagePath}: {currentRaw}");
            }

            int currentMajor = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            return (currentRaw, currentMajor);
        }

        private static async Task<(string LatestVersion, int Major)> FetchLatestAngularVersionAsync(HttpClient httpClient)
        {
            Uri registryUri = BuildEndpointUri("ANGULAR_REGISTRY_URL", "registry.npmjs.org", "@angular/core/latest");
            using HttpResponseMessage response = await httpClient.GetAsync(registryUri);
            response.EnsureSuccessStatusCode();

            await using Stream stream = await response.Content.ReadAsStreamAsync();
            using JsonDocument doc = await JsonDocument.ParseAsync(stream);

            string latestVersion = doc.RootElement.TryGetProperty("version", out JsonElement versionProp)
                ? versionProp.GetString() ?? string.Empty
                : string.Empty;

            Match match = LeadingMajorRegex().Match(latestVersion);
            if (!match.Success)
            {
                throw new InvalidOperationException($"Unable to parse latest @angular/core version: {latestVersion}");
            }

            int latestMajor = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            return (latestVersion, latestMajor);
        }

        private static async Task<(string Tfm, int Major)> ReadCurrentDotNetVersionAsync()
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

        private static async Task<DotNetReleaseInfo> FetchLatestDotNetGaReleaseAsync(HttpClient httpClient)
        {
            Uri releasesUri = BuildEndpointUri(
                "DOTNET_RELEASES_URL",
                "dotnetcli.blob.core.windows.net",
                "dotnet/release-metadata/releases-index.json");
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
            string supportPhase = GetStringProperty(entry, "support-phase");
            if (!string.Equals(supportPhase, "active", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(supportPhase, "maintenance", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            string channel = GetStringProperty(entry, "channel-version");
            Match match = ChannelVersionRegex().Match(channel);
            if (!match.Success)
            {
                return null;
            }

            int major = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            string latestRelease = GetStringProperty(entry, "latest-release");
            string releaseType = GetStringProperty(entry, "release-type");

            return new DotNetReleaseInfo(major, channel, latestRelease, supportPhase, releaseType);
        }

        private static string GetStringProperty(JsonElement element, string propertyName) =>
            element.TryGetProperty(propertyName, out JsonElement prop) ? prop.GetString() ?? string.Empty : string.Empty;

        private static string BuildAngularIssueBody(
            string currentRaw,
            int currentMajor,
            string latestVersion,
            int latestMajor) =>
            string.Join(
                '\n',
                "A new major version of Angular is available.",
                string.Empty,
                $"- **Current version:** `{currentRaw}` (Angular {currentMajor})",
                $"- **Latest version:** `{latestVersion}` (Angular {latestMajor})",
                $"- **Package manifest:** `{AngularPackagePath}`",
                string.Empty,
                "### Upgrade Checklist",
                $"- [ ] Review the [Angular Update Guide](https://angular.dev/update-guide) for v{currentMajor} -> v{latestMajor} breaking changes",
                "- [ ] Update `@angular/*`, `@angular-devkit/*`, `@angular/material`, `@angular/cdk`, and `angular-auth-oidc-client` together in `src/Web/InboxHero.Web`",
                "- [ ] Verify compatible TypeScript, RxJS, ESLint, and Vitest versions",
                "- [ ] Run `npm --prefix src/Web/InboxHero.Web run build`, `npm --prefix src/Web/InboxHero.Web run test`, and `npm --prefix src/Web/InboxHero.Web run lint`",
                "- [ ] Smoke-test the SPA via Aspire (`InboxHero.Web`) and verify SonarCloud quality gate");

        private static string BuildDotNetIssueBody(string currentTfm, int currentMajor, DotNetReleaseInfo latest)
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

        private static async Task EnsureIssueAsync(string title, string body, bool dryRun)
        {
            if (await IssueExistsAsync(title))
            {
                Console.WriteLine($"Issue already exists: {title}");
                return;
            }

            if (dryRun)
            {
                Console.WriteLine($"[dry-run] Would create issue: {title}");
                Console.WriteLine(body);
                return;
            }

            await RunGhAsync(["issue", "create", "--title", title, "--label", "enhancement", "--body", body]);
            Console.WriteLine($"Created issue: {title}");
        }

        private static async Task<bool> IssueExistsAsync(string title)
        {
            string output = await RunGhAsync(
                ["issue", "list", "--state", "all", "--search", title, "--json", "title", "--limit", "100"]);

            using JsonDocument doc = JsonDocument.Parse(output);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                return false;
            }

            return doc.RootElement.EnumerateArray()
                .Any(issue => string.Equals(GetStringProperty(issue, "title"), title, StringComparison.Ordinal));
        }

        private static string ResolveGhExecutablePath()
        {
            string? explicitPath = Environment.GetEnvironmentVariable("GH_PATH");
            if (!string.IsNullOrWhiteSpace(explicitPath) && File.Exists(explicitPath))
            {
                return Path.GetFullPath(explicitPath);
            }

            string exeName = OperatingSystem.IsWindows() ? "gh.exe" : "gh";
            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;

            foreach (string dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                string candidate = Path.Combine(dir.Trim(), exeName);
                if (File.Exists(candidate))
                {
                    return Path.GetFullPath(candidate);
                }
            }

            throw new FileNotFoundException($"Could not locate '{exeName}' on PATH.");
        }

        private static async Task<string> RunGhAsync(string[] arguments)
        {
            ProcessStartInfo startInfo = new(ResolveGhExecutablePath())
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };

            foreach (string arg in arguments)
            {
                startInfo.ArgumentList.Add(arg);
            }

            using Process process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Failed to start gh process.");

            Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync();
            Task<string> stderrTask = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();

            string stdout = await stdoutTask;
            string stderr = await stderrTask;
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException(
                    $"gh exited with code {process.ExitCode}: {stderr.Trim()}");
            }

            return stdout;
        }

        [GeneratedRegex(@"(\d+)", RegexOptions.None, 5000)]
        private static partial Regex FirstIntegerRegex();

        [GeneratedRegex(@"^(\d+)\.", RegexOptions.None, 5000)]
        private static partial Regex LeadingMajorRegex();

        [GeneratedRegex(@"<TargetFramework>net(\d+)\.(\d+)</TargetFramework>", RegexOptions.None, 5000)]
        private static partial Regex TargetFrameworkRegex();

        [GeneratedRegex(@"^(\d+)\.(\d+)$", RegexOptions.None, 5000)]
        private static partial Regex ChannelVersionRegex();
    }
}
