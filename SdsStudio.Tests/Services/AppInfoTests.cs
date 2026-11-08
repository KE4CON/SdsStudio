using System.Reflection;
using System.Xml.Linq;
using SdsStudio.Services;

namespace SdsStudio.Tests.Services;

/// <summary>The GPL v3 notice every host shows (Preferences → About, sds --version, the station server).</summary>
public class AppInfoTests
{
    [Fact]
    public void Notice_names_the_license_warranty_copyright_and_source()
    {
        var text = AppInfo.FullNotice(typeof(AppInfo).Assembly);
        var lines = text.Split('\n');
        Assert.Equal(3, lines.Length);
        Assert.StartsWith("SDS Studio ", lines[0]);
        Assert.Equal(AppInfo.Copyright, lines[1]);
        Assert.Contains("GNU General Public License version 3", lines[2]);
        Assert.Contains("ABSOLUTELY NO WARRANTY", lines[2]);
        Assert.Contains(AppInfo.LicenseUrl, lines[2]);
        Assert.Contains(AppInfo.SourceUrl, lines[2]);
        Assert.Contains("LICENSE", lines[2]);
    }

    [Fact]
    public void Copyright_matches_the_assembly_metadata()
    {
        // Directory.Build.props sets <Copyright>; AppInfo must say the same thing.
        var attr = typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyCopyrightAttribute>();
        Assert.Equal(AppInfo.Copyright, attr?.Copyright);
    }

    [Fact]
    public void The_license_file_is_gpl_v3_and_is_copied_beside_every_program()
    {
        var root = FindRepoRoot();
        Assert.Contains("GNU GENERAL PUBLIC LICENSE", File.ReadLines(Path.Combine(root, "LICENSE")).First());
        Assert.Contains("Version 3, 29 June 2007", File.ReadAllText(Path.Combine(root, "LICENSE")));

        var targets = XDocument.Load(Path.Combine(root, "Directory.Build.targets"));
        var license = targets.Descendants("None").Single(e => (string?)e.Attribute("Link") == "LICENSE");
        Assert.Equal("PreserveNewest", (string?)license.Attribute("CopyToPublishDirectory"));
        // The test project references the hosts, so their LICENSE item lands in this output folder.
        Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "LICENSE")), "LICENSE was not copied to the build output");
    }

    [Fact]
    public async Task Cli_version_succeeds()
    {
        Assert.Equal(0, await Cli.RunAsync(new[] { "--version" }));
    }

    private static string FindRepoRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "SdsStudio.slnx"))) return d.FullName;
        throw new InvalidOperationException("SdsStudio.slnx not found above " + AppContext.BaseDirectory);
    }
}
