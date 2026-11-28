using System.Security.Cryptography;
using System.Text;
using Twp.Core.Update;
using Twp.Desktop.Platform;

namespace Twp.Desktop.Tests;

/// <summary>Stage 2 / I5.3: putting a downloaded Laterna.exe in place never leaves the app without a working exe.</summary>
public class ExeSwapTests
{
    private sealed class Setup : IDisposable
    {
        public readonly DirectoryInfo Dir = Directory.CreateTempSubdirectory("laterna-swap");
        public string Exe => Path.Combine(Dir.FullName, "Laterna.exe");
        public string Old => Path.Combine(Dir.FullName, ExeSwap.OldName);
        public string New => Path.Combine(Dir.FullName, ExeSwap.NewName);
        public string Mark => Path.Combine(Dir.FullName, "update", "swapped.txt");
        public ReadyUpdate Update;

        public Setup()
        {
            File.WriteAllText(Exe, "old version");
            File.WriteAllText(Path.Combine(Dir.FullName, "LICENSE.txt"), "# Laterna Source-Available License\nold");
            var staged = Path.Combine(Dir.FullName, "Laterna-0.2.1.exe");
            File.WriteAllText(staged, "new version");
            var license = Path.Combine(Dir.FullName, "Laterna-0.2.1.LICENSE.txt");
            File.WriteAllText(license, "# Laterna Source-Available License\nnew");
            SemVer.TryParse("0.2.1", out var v);
            Update = new ReadyUpdate(v, staged, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("new version"))),
                new Dictionary<string, string> { ["LICENSE.txt"] = license });
        }

        public void Dispose() => Dir.Delete(true);
    }

    [Fact]
    public void TheNewFileTakesThePlaceTheLicenseFollowsAndTheOldOneGoesLater()
    {
        using var s = new Setup();
        Assert.True(ExeSwap.Replace(s.Update, s.Exe, s.Mark));
        Assert.Equal("new version", File.ReadAllText(s.Exe));
        Assert.Equal("# Laterna Source-Available License\nnew", File.ReadAllText(Path.Combine(s.Dir.FullName, "LICENSE.txt")));
        Assert.Equal("old version", File.ReadAllText(s.Old));               // the way back until the new version ran fine
        Assert.False(File.Exists(s.New));
        Assert.True(ExeSwap.CleanOld(s.Exe, s.Mark));
        Assert.False(File.Exists(s.Old));
        Assert.False(File.Exists(s.Mark));
    }

    [Fact]
    public void ACopyThatDiffersIsNotPutInPlace()
    {
        using var s = new Setup();
        File.WriteAllText(s.Update.ExePath, "changed after the check");
        Assert.False(ExeSwap.Replace(s.Update, s.Exe, s.Mark));
        Assert.Equal("old version", File.ReadAllText(s.Exe));
        Assert.False(File.Exists(s.Old));
        Assert.False(File.Exists(s.New));
    }

    [Fact]
    public void AMissingStagedFileLeavesEverythingAsItWas()
    {
        using var s = new Setup();
        File.Delete(s.Update.ExePath);
        Assert.False(ExeSwap.Replace(s.Update, s.Exe, s.Mark));
        Assert.Equal("old version", File.ReadAllText(s.Exe));
        Assert.False(File.Exists(s.Old));
    }

    [Fact] // review I5 round 2: Laterna.exe in a shared folder must not overwrite someone else's LICENSE.txt
    public void AForeignLicenseFileIsLeftAlone()
    {
        using var s = new Setup();
        File.WriteAllText(Path.Combine(s.Dir.FullName, "LICENSE.txt"), "MIT License\nsomething else");
        Assert.True(ExeSwap.Replace(s.Update, s.Exe, s.Mark));
        Assert.Equal("MIT License\nsomething else", File.ReadAllText(Path.Combine(s.Dir.FullName, "LICENSE.txt")));
    }

    [Fact]
    public void AnOldFileWeDidNotMakeIsNeverDeleted()
    {
        using var s = new Setup();
        File.WriteAllText(s.Old, "someone else's file");
        Assert.True(ExeSwap.CleanOld(s.Exe, s.Mark));                       // no marker: not ours
        Assert.Equal("someone else's file", File.ReadAllText(s.Old));
    }

    [Fact]
    public void ARunningExeCanBeReplaced()
    {
        // An open handle that allows renaming, as Windows keeps for a running exe: the rename still works.
        using var s = new Setup();
        using (new FileStream(s.Exe, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            Assert.True(ExeSwap.Replace(s.Update, s.Exe, s.Mark));
        Assert.Equal("new version", File.ReadAllText(s.Exe));
    }
}
