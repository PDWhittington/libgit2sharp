using LibGit2Sharp;

// Consumer-style usage of common library surfaces under PublishAot + self-contained.
// Intentionally does not root the entire LibGit2Sharp assembly.

var workDir = Path.Combine(Path.GetTempPath(), "libgit2sharp-trim-" + Guid.NewGuid().ToString("n"));
Directory.CreateDirectory(workDir);

try
{
    // Create with plain git so Init interop is not the only path we rely on,
    // then exercise open/config/stage/commit/lookup/diff.
    var psi = new System.Diagnostics.ProcessStartInfo("git", $"init \"{workDir}\"")
    {
        RedirectStandardOutput = true,
        RedirectStandardError = true,
    };
    using (var process = System.Diagnostics.Process.Start(psi)!)
    {
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException("git init failed: " + process.StandardError.ReadToEnd());
        }
    }

    using (var repo = new Repository(workDir))
    {
        repo.Config.Set("user.name", "trim-test");
        repo.Config.Set("user.email", "trim-test@example.com");

        var sig = new Signature("trim-test", "trim-test@example.com", DateTimeOffset.Now);
        File.WriteAllText(Path.Combine(workDir, "readme.txt"), "LibGit2Sharp trim/AOT smoke test");
        Commands.Stage(repo, "readme.txt");

        var commit = repo.Commit("initial", sig, sig);
        if (commit is null)
        {
            throw new InvalidOperationException("Commit returned null");
        }

        var lookedUp = repo.Lookup<Commit>(commit.Id);
        if (lookedUp is null || lookedUp.Id != commit.Id)
        {
            throw new InvalidOperationException("Lookup<Commit> failed");
        }

        var tip = repo.Head.Tip;
        if (tip is null || tip.Id != commit.Id)
        {
            throw new InvalidOperationException("Head.Tip mismatch");
        }

        using var changes = repo.Diff.Compare<TreeChanges>(commit.Tree, DiffTargets.WorkingDirectory);
        _ = changes.Count();

        // Touch version metadata (reflection of assembly attributes).
        _ = GlobalSettings.Version.ToString();
    }

    // Also exercise Init + empty Repository ctor paths used by many apps.
    var initDir = Path.Combine(Path.GetTempPath(), "libgit2sharp-init-" + Guid.NewGuid().ToString("n"));
    var inited = Repository.Init(initDir);
    using (var repo = new Repository(inited))
    {
        _ = repo.Info.Path;
    }

    _ = new Repository();

    Console.WriteLine("LibGit2Sharp trim/AOT smoke test passed");
}
finally
{
    try
    {
        if (Directory.Exists(workDir))
        {
            Directory.Delete(workDir, recursive: true);
        }
    }
    catch
    {
        // best-effort cleanup
    }
}
