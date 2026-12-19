using Akuma.Core.Cleaning;

namespace Akuma.Core.Tests;

public class HandleDeleteTests
{
    [Fact]
    public void DeletesOnlyInsideTheRootAndThroughALinkNever()
    {
        var baseDir = Path.Combine(Path.GetTempPath(), "akuma-hd-" + Guid.NewGuid());
        var root = Path.Combine(baseDir, "root");
        var outside = Path.Combine(baseDir, "outside");
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(outside);
        try
        {
            var precious = Path.Combine(outside, "precious.txt");
            File.WriteAllText(precious, "keep");
            var junk = Path.Combine(root, "junk.tmp");
            File.WriteAllText(junk, "x");
            File.SetAttributes(junk, FileAttributes.ReadOnly);
            var rootFinal = HandleDelete.FinalPath(root)!;

            Assert.False(HandleDelete.TryDelete(precious, rootFinal));   // outside the root
            Assert.True(File.Exists(precious));
            Assert.True(HandleDelete.TryDelete(junk, rootFinal));         // inside, read-only too
            Assert.False(File.Exists(junk));

            // a junction inside the root that leads outside: neither entered nor followed
            var link = Path.Combine(root, "link");
            var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{outside}\"")
                { CreateNoWindow = true, UseShellExecute = false })!;
            p.WaitForExit();
            if (Directory.Exists(link))
            {
                Assert.False(HandleDelete.Inside(link, rootFinal));
                Assert.False(HandleDelete.TryDelete(Path.Combine(link, "precious.txt"), rootFinal));
                Assert.True(File.Exists(precious));
                var result = Cleaner.Clean(new CleanTarget("t", [root], TimeSpan.Zero, false), DateTime.UtcNow.AddMinutes(1));
                Assert.True(File.Exists(precious));
            }
        }
        finally
        {
            try { foreach (var f in Directory.EnumerateFiles(baseDir, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); } catch { }
            try { var l = Path.Combine(root, "link"); if (Directory.Exists(l)) Directory.Delete(l); } catch { }
            try { Directory.Delete(baseDir, true); } catch { }
        }
    }
}
