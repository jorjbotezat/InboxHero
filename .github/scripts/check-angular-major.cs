#:property TargetFramework=net11.0
#:property Nullable=enable
#:property ImplicitUsings=enable
#:property TreatWarningsAsErrors=true

using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

using InboxHero.Scripts.CheckAngularMajor;

bool isDryRun = args.Contains("--dry-run", StringComparer.OrdinalIgnoreCase);

using HttpClient client = new();
client.DefaultRequestHeaders.UserAgent.ParseAdd("InboxHero-AngularMajorWatch/1.0");

await AngularMajorWatcher.ExecuteAsync(client, isDryRun);

namespace InboxHero.Scripts.CheckAngularMajor
{
    internal static partial class AngularMajorWatcher
    {
        private const string PackageJsonPath = "src/Web/InboxHero.Web/package.json";

        public static async Task ExecuteAsync(HttpClient client, bool isDryRun)
        {
            (string currentRaw, int currentMajor) = await LoadInstalledVersionAsync();
            (string latestVersion, int latestMajor) = await QueryNpmLatestVersionAsync(client);

            Console.WriteLine($"Angular: current={currentRaw} (v{currentMajor}), latest={latestVersion} (v{latestMajor})");

            if (latestMajor <= currentMajor)
            {
                return;
            }

            string issueTitle = $"chore(deps): Angular {latestMajor} major upgrade available";
            string issueBody = FormatUpgradeChecklist(currentRaw, currentMajor, latestVersion, latestMajor);

            await CreateIssueIfMissingAsync(issueTitle, issueBody, isDryRun);
        }

        private static async Task<(string RawVersion, int Major)> LoadInstalledVersionAsync()
        {
            await using FileStream stream = File.OpenRead(PackageJsonPath);
            using JsonDocument manifest = await JsonDocument.ParseAsync(stream);

            string currentRaw = manifest.RootElement.TryGetProperty("dependencies", out JsonElement deps)
                && deps.TryGetProperty("@angular/core", out JsonElement core)
                ? core.GetString() ?? string.Empty
                : string.Empty;

            Match match = FirstIntegerRegex().Match(currentRaw);
            if (!match.Success)
            {
                throw new InvalidOperationException(
                    $"Unable to parse @angular/core version from {PackageJsonPath}: {currentRaw}");
            }

            int currentMajor = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            return (currentRaw, currentMajor);
        }

        private static async Task<(string LatestVersion, int Major)> QueryNpmLatestVersionAsync(HttpClient client)
        {
            Uri endpoint = ResolveRegistryEndpoint();
            using HttpResponseMessage response = await client.GetAsync(endpoint);
            response.EnsureSuccessStatusCode();

            await using Stream payload = await response.Content.ReadAsStreamAsync();
            using JsonDocument metadata = await JsonDocument.ParseAsync(payload);

            string latestVersion = metadata.RootElement.TryGetProperty("version", out JsonElement versionElement)
                ? versionElement.GetString() ?? string.Empty
                : string.Empty;

            Match match = LeadingMajorRegex().Match(latestVersion);
            if (!match.Success)
            {
                throw new InvalidOperationException($"Unable to parse latest @angular/core version: {latestVersion}");
            }

            int latestMajor = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            return (latestVersion, latestMajor);
        }

        private static Uri ResolveRegistryEndpoint()
        {
            string? overrideUrl = Environment.GetEnvironmentVariable("ANGULAR_REGISTRY_URL");
            if (!string.IsNullOrWhiteSpace(overrideUrl))
            {
                return new Uri(overrideUrl, UriKind.Absolute);
            }

            return new UriBuilder(Uri.UriSchemeHttps, "registry.npmjs.org") { Path = "@angular/core/latest" }.Uri;
        }

        private static string FormatUpgradeChecklist(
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
                $"- **Package manifest:** `{PackageJsonPath}`",
                string.Empty,
                "### Upgrade Checklist",
                $"- [ ] Review the [Angular Update Guide](https://angular.dev/update-guide) for v{currentMajor} -> v{latestMajor} breaking changes",
                "- [ ] Update `@angular/*`, `@angular-devkit/*`, `@angular/material`, `@angular/cdk`, and `angular-auth-oidc-client` together in `src/Web/InboxHero.Web`",
                "- [ ] Verify compatible TypeScript, RxJS, ESLint, and Vitest versions",
                "- [ ] Run `npm --prefix src/Web/InboxHero.Web run build`, `npm --prefix src/Web/InboxHero.Web run test`, and `npm --prefix src/Web/InboxHero.Web run lint`",
                "- [ ] Smoke-test the SPA via Aspire (`InboxHero.Web`) and verify SonarCloud quality gate");

        private static async Task CreateIssueIfMissingAsync(string issueTitle, string issueBody, bool isDryRun)
        {
            string existingJson = await RunGitHubCliAsync(
                ["issue", "list", "--state", "all", "--search", issueTitle, "--json", "title", "--limit", "100"]);

            using JsonDocument existingDoc = JsonDocument.Parse(existingJson);
            if (existingDoc.RootElement.ValueKind == JsonValueKind.Array
                && existingDoc.RootElement.EnumerateArray().Any(item =>
                    item.TryGetProperty("title", out JsonElement titleProp)
                    && string.Equals(titleProp.GetString(), issueTitle, StringComparison.Ordinal)))
            {
                Console.WriteLine($"Issue already exists: {issueTitle}");
                return;
            }

            if (isDryRun)
            {
                Console.WriteLine($"[dry-run] Would create issue: {issueTitle}");
                Console.WriteLine(issueBody);
                return;
            }

            await RunGitHubCliAsync(["issue", "create", "--title", issueTitle, "--label", "enhancement", "--body", issueBody]);
            Console.WriteLine($"Created issue: {issueTitle}");
        }

        private static string LocateGhBinary()
        {
            string? configured = Environment.GetEnvironmentVariable("GH_PATH");
            if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured))
            {
                return Path.GetFullPath(configured);
            }

            string binaryName = OperatingSystem.IsWindows() ? "gh.exe" : "gh";
            foreach (string folder in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                string fullCandidate = Path.Combine(folder.Trim(), binaryName);
                if (File.Exists(fullCandidate))
                {
                    return Path.GetFullPath(fullCandidate);
                }
            }

            throw new FileNotFoundException($"Could not locate '{binaryName}' on PATH.");
        }

        private static async Task<string> RunGitHubCliAsync(string[] cliArgs)
        {
            ProcessStartInfo info = new(LocateGhBinary(), cliArgs)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };

            using Process proc = Process.Start(info)
                ?? throw new InvalidOperationException("Failed to start gh process.");

            Task<string> outTask = proc.StandardOutput.ReadToEndAsync();
            Task<string> errTask = proc.StandardError.ReadToEndAsync();
            await proc.WaitForExitAsync();

            string output = await outTask;
            string error = await errTask;
            if (proc.ExitCode != 0)
            {
                throw new InvalidOperationException($"gh exited with code {proc.ExitCode}: {error.Trim()}");
            }

            return output;
        }

        [GeneratedRegex(@"(\d+)", RegexOptions.None, 5000)]
        private static partial Regex FirstIntegerRegex();

        [GeneratedRegex(@"^(\d+)\.", RegexOptions.None, 5000)]
        private static partial Regex LeadingMajorRegex();
    }
}
