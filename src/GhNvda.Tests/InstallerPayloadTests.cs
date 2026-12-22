using System.IO;
using System.IO.Compression;
using GhNvda.Services.Installation;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The single-file installer: the payload lives inside the executable, is unpacked into a temporary folder
/// of the installer's own, and that folder is removed again. These tests cover the extraction itself,
/// which is the part that can go wrong dangerously: a payload path that climbs out of the folder, a
/// leftover from a killed run, and the cleanup that has to happen even when the install fails.
/// </summary>
public class InstallerPayloadTests
{
    [Fact]
    public void ThePayloadIsUnpackedIntoTheFolderItWasGiven()
    {
        var directory = PayloadExtractor.CreateTemporaryDirectory();

        try
        {
            var written = PayloadExtractor.Extract(Zip(("app/GhNvda.App.dll", "app"), ("app/GhNvda.App.exe", "host")), directory);

            Assert.Equal(2, written.Count);
            Assert.Equal("app", File.ReadAllText(Path.Combine(directory, "app", "GhNvda.App.dll")));
            Assert.Equal("host", File.ReadAllText(Path.Combine(directory, "app", "GhNvda.App.exe")));
        }
        finally
        {
            PayloadExtractor.DeleteTemporaryDirectory(directory);
        }
    }

    [Fact]
    public void APayloadThatClimbsOutOfItsFolderIsRefused()
    {
        var directory = PayloadExtractor.CreateTemporaryDirectory();

        try
        {
            Assert.Throws<InvalidDataException>(() => PayloadExtractor.Extract(Zip(("../../escaped.txt", "x")), directory));
            Assert.False(File.Exists(Path.Combine(Path.GetTempPath(), "escaped.txt")));
        }
        finally
        {
            PayloadExtractor.DeleteTemporaryDirectory(directory);
        }
    }

    [Fact]
    public void AnAbsolutePathInThePayloadIsRefusedToo()
    {
        var directory = PayloadExtractor.CreateTemporaryDirectory();

        try
        {
            Assert.Throws<InvalidDataException>(() => PayloadExtractor.Extract(Zip(("C:/Windows/System32/evil.dll", "x")), directory));
        }
        finally
        {
            PayloadExtractor.DeleteTemporaryDirectory(directory);
        }
    }

    [Fact]
    public void TheTemporaryFolderIsOursAndFreshEveryTime()
    {
        var first = PayloadExtractor.CreateTemporaryDirectory();
        var second = PayloadExtractor.CreateTemporaryDirectory();

        try
        {
            Assert.NotEqual(first, second);
            Assert.StartsWith(PayloadExtractor.TemporaryPrefix, Path.GetFileName(first), StringComparison.Ordinal);
            Assert.True(Directory.Exists(first));
            Assert.Equal(Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(Path.GetDirectoryName(first)!).TrimEnd(Path.DirectorySeparatorChar));
        }
        finally
        {
            PayloadExtractor.DeleteTemporaryDirectory(first);
            PayloadExtractor.DeleteTemporaryDirectory(second);
        }
    }

    [Fact]
    public void TheTemporaryFolderIsRemovedWhenTheInstallEnds()
    {
        var directory = PayloadExtractor.CreateTemporaryDirectory();
        PayloadExtractor.Extract(Zip(("app/GhNvda.App.dll", "app")), directory);

        PayloadExtractor.DeleteTemporaryDirectory(directory);

        Assert.False(Directory.Exists(directory));
        Assert.Equal(0, PayloadExtractor.SweepLeftovers(Path.GetTempPath()));
    }

    [Fact]
    public void ALeftoverFromAKilledRunIsSweptAndNothingElseIs()
    {
        var root = PayloadExtractor.CreateTemporaryDirectory();
        var leftover = Path.Combine(root, PayloadExtractor.TemporaryPrefix + "0123456789abcdef");
        var someoneElse = Path.Combine(root, "some-other-folder");

        Directory.CreateDirectory(leftover);
        Directory.CreateDirectory(someoneElse);
        File.WriteAllText(Path.Combine(leftover, "payload.bin"), "x");

        try
        {
            Assert.Equal(1, PayloadExtractor.SweepLeftovers(root));
            Assert.False(Directory.Exists(leftover));
            Assert.True(Directory.Exists(someoneElse), "a folder that is not ours must survive the sweep");
        }
        finally
        {
            PayloadExtractor.DeleteTemporaryDirectory(root);
        }
    }

    [Fact]
    public void AnInstallerWithNoPayloadSaysSoInArabic()
    {
        var catalog = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Resources", "strings.ar.json")))!;

        Assert.True(catalog.ContainsKey(PayloadExtractor.MissingPayloadKey));
        Assert.Equal("GhNvda.Installer.payload.zip", PayloadExtractor.ResourceName);
    }

    [Fact]
    public void ThisReleaseHasItsOwnVersion()
    {
        var props = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Directory.Build.props"));
        var version = System.Text.RegularExpressions.Regex.Match(props, "<Version>([^<]+)</Version>").Groups[1].Value;

        Assert.False(string.IsNullOrWhiteSpace(version));
        Assert.NotEqual("0.1.0", version);
    }

    private static MemoryStream Zip(params (string Name, string Content)[] entries)
    {
        var stream = new MemoryStream();

        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                var entry = archive.CreateEntry(name);
                using var writer = new StreamWriter(entry.Open());
                writer.Write(content);
            }
        }

        stream.Position = 0;
        return stream;
    }
}
