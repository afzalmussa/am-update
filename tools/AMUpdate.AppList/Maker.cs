using System.IO.Enumeration;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using AMUpdate.Core.OwnList;
using AMUpdate.Core.Programs;

namespace AMUpdate.AppListTool;

/// <summary>Turns each rule into a line of the list, by asking its maker's website and checking the installer.</summary>
public sealed class Maker(HttpClient http, Func<string, string?> companyThatSigned, string? gitHubToken, Action<string> say)
{
    /// <param name="previous">Yesterday's list. A program whose version hasn't changed isn't downloaded again.</param>
    /// <returns>The list, and how many programs couldn't be looked up. Those keep yesterday's line, if they had one.</returns>
    public async Task<(AppList List, int Failed)> MakeAsync(RuleFile rules, AppList previous)
    {
        var lines = new List<AppListEntry>();
        var failed = 0;
        foreach (var rule in rules.Programs)
        {
            var before = previous.Programs.FirstOrDefault(p => p.Id == rule.Id);
            try
            {
                lines.Add(await LookUpAsync(rule, before));
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidDataException or JsonException or OperationCanceledException or IOException)
            {
                failed++;
                say($"::warning::{rule.Id}: {ex.Message}{(before is null ? "" : $" Keeping {before.Version}.")}");
                if (before is not null)
                {
                    lines.Add(before);
                }
            }
        }

        var graphics = new List<GraphicsEntry>();
        foreach (var rule in rules.Graphics)
        {
            try
            {
                var version = Rules.FindVersion(await http.GetStringAsync(rule.VersionPage), rule.VersionPattern)
                    ?? throw new InvalidDataException("The website doesn't have a version where the rule says it should be.");
                graphics.Add(new GraphicsEntry { Id = rule.Id, Maker = rule.Maker, Names = rule.Names, Version = version });
                say($"{rule.Id}: {version}.");
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidDataException or OperationCanceledException)
            {
                failed++;
                say($"::warning::{rule.Id}: {ex.Message}");
                graphics.AddRange(previous.Graphics.Where(g => g.Id == rule.Id));
            }
        }

        return (new AppList(DateTimeOffset.UtcNow, lines) { Graphics = graphics }, failed);
    }

    private async Task<AppListEntry> LookUpAsync(Rule rule, AppListEntry? before)
    {
        var (version, address) = rule.GitHub is null ? await FromPageAsync(rule) : await FromGitHubAsync(rule);
        if (before is not null && VersionOrder.Compare(version, before.Version) < 0)
        {
            throw new InvalidDataException($"The website now says {version}, which is older than {before.Version}.");
        }

        var line = new AppListEntry
        {
            Id = rule.Id,
            Name = rule.Name,
            Publisher = rule.Publisher,
            Version = version,
            Address = address,
            Sha256 = before?.Sha256 ?? "",
            Size = before?.Size ?? 0,
            Company = rule.Company,
            Arguments = rule.Arguments,
            Terms = rule.Terms,
        };
        if (before is not null && before.Address == address && before.Company == rule.Company)
        {
            say($"{rule.Id}: still {version}.");
            return line;
        }

        var file = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}{Path.GetExtension(new Uri(address).AbsolutePath)}");
        try
        {
            await using (var target = File.Create(file))
            await using (var source = await http.GetStreamAsync(address))
            {
                await source.CopyToAsync(target);
            }

            var company = companyThatSigned(file);
            if (company != rule.Company)
            {
                throw new InvalidDataException($"The installer is signed by {company ?? "nobody Windows trusts"} and should be signed by {rule.Company}.");
            }

            await using var finished = File.OpenRead(file);
            line = line with { Size = finished.Length, Sha256 = Convert.ToHexString(await SHA256.HashDataAsync(finished)) };
            say($"{rule.Id}: {version}, {line.Size:N0} bytes, signed by {company}.");
            return line;
        }
        finally
        {
            File.Delete(file);
        }
    }

    private async Task<(string Version, string Address)> FromPageAsync(Rule rule)
    {
        var version = Version(rule, await http.GetStringAsync(rule.VersionPage), rule.VersionPattern ?? "");
        return (version, rule.Installer.Replace("{version}", version, StringComparison.Ordinal));
    }

    private async Task<(string Version, string Address)> FromGitHubAsync(Rule rule)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{rule.GitHub}/releases/latest");
        if (gitHubToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", gitHubToken);
        }

        using var response = await http.SendAsync(request);
        response.EnsureSuccessStatusCode();
        using var release = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var version = Version(rule, release.RootElement.GetProperty("tag_name").GetString() ?? "", rule.VersionPattern ?? @"(\d+(?:\.\d+)+)");
        var files = release.RootElement.GetProperty("assets").EnumerateArray()
            .ToDictionary(a => a.GetProperty("name").GetString() ?? "", a => a.GetProperty("browser_download_url").GetString() ?? "");
        var matches = files.Where(f => FileSystemName.MatchesSimpleExpression(rule.Installer, f.Key)).ToList();
        return matches.Count == 1
            ? (version, matches[0].Value)
            : throw new InvalidDataException($"{matches.Count} files in release {version} are called {rule.Installer}. It has: {string.Join(", ", files.Keys)}.");
    }

    private static string Version(Rule rule, string text, string pattern) =>
        Rules.FindVersion(text, pattern) ?? throw new InvalidDataException($"The website doesn't have a version where the rule for {rule.Id} says it should be.");
}
