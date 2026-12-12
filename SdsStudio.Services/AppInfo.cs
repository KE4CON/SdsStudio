using System.Reflection;
using SdsStudio.Services.Updates;

namespace SdsStudio.Services;

/// <summary>
/// The program's name, copyright and GNU GPL v3 notice, shared by every host (desktop Preferences
/// tab, <c>sds --version</c>, the station server's start-up text) so the wording is the same
/// everywhere. GPL v3 section 5(d) asks interactive programs to show these "Appropriate Legal
/// Notices"; the full license is the LICENSE file shipped with every installer.
/// </summary>
public static class AppInfo
{
    /// <summary>Product name shown to the user.</summary>
    public const string ProductName = "SDS Studio";

    /// <summary>Copyright line — the same text as the assemblies' Copyright attribute.</summary>
    public const string Copyright = "Copyright © 2026 James Rospopo, KE4CON";

    /// <summary>Where the full license text can be read online.</summary>
    public const string LicenseUrl = "https://www.gnu.org/licenses/gpl-3.0.html";

    /// <summary>Where the source code is published (GPL v3 section 6).</summary>
    public const string SourceUrl = "https://github.com/KE4CON/SdsStudio";

    /// <summary>The always-current web manual (every guide, searchable, PDFs to download), published from
    /// docs/ by .github/workflows/pages.yml on every push to main (KE4CON Engineering Standard 1.3.0,
    /// "Manuals on the web"). Opened by Help → User Manual (online).</summary>
    public const string ManualUrl = "https://ke4con.github.io/SdsStudio/";

    /// <summary>The Change Log section of the web manual (its fixed anchor), for Help → What's new.</summary>
    public const string WhatsNewUrl = ManualUrl + "#cl-1";

    /// <summary>The short warranty-and-license notice, without the name/version/copyright lines.</summary>
    public const string LicenseNotice =
        "SDS Studio is free software: you can redistribute it and/or modify it under the terms of " +
        "the GNU General Public License version 3 (GPL v3). It comes with ABSOLUTELY NO WARRANTY. " +
        "The full license is in the LICENSE file installed with the program and at " + LicenseUrl + ". " +
        "Source code: " + SourceUrl + ".";

    /// <summary>"SDS Studio 1.2.3" for the given (or entry) assembly; "0.0.0-dev" for local builds.</summary>
    public static string NameAndVersion(Assembly? assembly = null) =>
        $"{ProductName} {UpdateChecker.GetCurrentVersion(assembly)}";

    /// <summary>Name and version, copyright, then the license notice — one per line.</summary>
    public static string FullNotice(Assembly? assembly = null) =>
        $"{NameAndVersion(assembly)}\n{Copyright}\n{LicenseNotice}";
}
