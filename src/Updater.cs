using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

// Check for updates: the only network access LegionDim makes, and only when chosen from the menu.
// Reads the latest GitHub release; an installed copy can download its installer, check it against
// the release's SHA256SUMS.txt, and run it (setup then closes this copy and starts the new one).
internal static class Updater
{
    internal const string Repository = "motormaroon/LegionDim";
    // Not const so tests can point it at local files.
    internal static string LatestUrl = "https://api.github.com/repos/" + Repository + "/releases/latest";
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\LegionDim-4B0CBC97-3013-41DA-8D67-18FD2EC5EC24_is1";
    internal const string SumsName = "SHA256SUMS.txt";

    internal sealed class Release
    {
        internal Version Version;
        internal string Tag, Page, Notes, SetupName, SetupUrl, SumsUrl;
    }

    internal static Version Current { get { return new Version(LegionDim.Version); } }

    // True when this EXE is the one setup installed (not a portable or development copy).
    internal static bool IsInstalledCopy
    {
        get
        {
            if (Settings.Portable) return false;
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(UninstallKey))
                {
                    string location = key == null ? null : key.GetValue("InstallLocation") as string;
                    if (string.IsNullOrEmpty(location)) return false;
                    return string.Equals(Path.GetFullPath(location).TrimEnd('\\'), Path.GetFullPath(LegionDim.Folder).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { return false; }
        }
    }

    private static System.Net.WebClient Client()
    {
        System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
        var client = new System.Net.WebClient();
        client.Headers[System.Net.HttpRequestHeader.UserAgent] = "LegionDim-update-check";
        return client;
    }

    internal static Release Latest()
    {
        string json;
        try
        {
            using (var client = Client())
            {
                client.Headers[System.Net.HttpRequestHeader.Accept] = "application/vnd.github+json";
                json = client.DownloadString(LatestUrl);
            }
        }
        catch (System.Net.WebException e)
        {
            var response = e.Response as System.Net.HttpWebResponse;
            if (response != null && response.StatusCode == System.Net.HttpStatusCode.NotFound)
                throw new IOException("No published release was found on GitHub.");
            throw new IOException("GitHub could not be reached: " + e.Message);
        }
        var data = (Dictionary<string, object>)new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(json);
        object body;
        var release = new Release { Tag = data["tag_name"] as string, Page = data["html_url"] as string };
        if (data.TryGetValue("body", out body)) release.Notes = ShortNotes(body as string);
        Version parsed;
        if (release.Tag == null || !Version.TryParse(release.Tag.TrimStart('v', 'V'), out parsed))
            throw new IOException("The latest release has an unexpected tag: " + release.Tag);
        release.Version = parsed;
        foreach (object entry in (object[])data["assets"])
        {
            var asset = (Dictionary<string, object>)entry;
            string name = asset["name"] as string, url = asset["browser_download_url"] as string;
            if (name == null || url == null) continue;
            if (string.Equals(name, SumsName, StringComparison.OrdinalIgnoreCase)) release.SumsUrl = url;
            else if (name.StartsWith("LegionDim-Setup-", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                release.SetupName = name;
                release.SetupUrl = url;
            }
        }
        return release;
    }

    // The release notes as plain lines for a message box: Markdown markers removed, at most about
    // 12 lines and 700 characters.
    internal static string ShortNotes(string markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown)) return null;
        var lines = new List<string>();
        int length = 0;
        foreach (string raw in markdown.Replace("\r", "").Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("**Full Changelog**")) continue;
            if (line.StartsWith("- ") || line.StartsWith("* ")) line = "\u2022 " + line.Substring(2);
            line = line.Replace("**", "").Replace("`", "");
            if (lines.Count == 12 || length + line.Length > 700) { lines.Add("\u2026"); break; }
            lines.Add(line);
            length += line.Length;
        }
        return lines.Count == 0 ? null : string.Join("\r\n", lines);
    }

    // Downloads the release's installer to %TEMP%\LegionDim-update and returns its path, once its
    // SHA-256 matches the release's SHA256SUMS.txt.
    internal static string DownloadSetup(Release release)
    {
        if (release.SetupUrl == null || release.SumsUrl == null)
            throw new IOException("The release has no installer or no " + SumsName + ".");
        string expected = null;
        using (var client = Client())
        {
            foreach (string line in client.DownloadString(release.SumsUrl).Split('\n'))
            {
                string[] parts = line.Trim().Split(new[] { ' ', '\t' }, 2, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 2 && string.Equals(parts[1].Trim().TrimStart('*'), release.SetupName, StringComparison.OrdinalIgnoreCase))
                    expected = parts[0].ToLowerInvariant();
            }
            if (expected == null) throw new IOException(SumsName + " has no entry for " + release.SetupName + ".");
            string folder = Path.Combine(Path.GetTempPath(), "LegionDim-update");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, Path.GetFileName(release.SetupName));
            client.DownloadFile(release.SetupUrl, path);
            string actual;
            using (var sha = System.Security.Cryptography.SHA256.Create())
            using (var file = File.OpenRead(path))
                actual = BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant();
            if (actual != expected)
            {
                File.Delete(path);
                throw new IOException("The downloaded installer failed its checksum check and was deleted.");
            }
            return path;
        }
    }
}
