using Muster.Features.Update;
using Muster.Shared;

namespace Muster.Tests.Update;

public class FileSwapTests
{
    static string Read(string dir, string name) => File.ReadAllText(Path.Combine(dir, name));

    [Test]
    public async Task Apply_renames_existing_files_to_old_and_moves_the_new_ones_in()
    {
        using var install = TempDir.Create();
        using var stage = TempDir.Create();
        install.Write("muster.exe", "old exe");
        stage.Write("muster.exe", "new exe");
        stage.Write("e_sqlite3.dll", "new sqlite");

        FileSwap.Apply(
        [
            new SwapItem(Path.Combine(stage.Path, "muster.exe"), Path.Combine(install.Path, "muster.exe")),
            new SwapItem(Path.Combine(stage.Path, "e_sqlite3.dll"), Path.Combine(install.Path, "e_sqlite3.dll")),
        ]);

        await Assert.That(Read(install.Path, "muster.exe")).IsEqualTo("new exe");
        await Assert.That(Read(install.Path, "muster.exe.old")).IsEqualTo("old exe");
        await Assert.That(Read(install.Path, "e_sqlite3.dll")).IsEqualTo("new sqlite");
        await Assert.That(File.Exists(Path.Combine(install.Path, "e_sqlite3.dll.old"))).IsFalse();
    }

    [Test]
    public async Task Apply_replaces_a_leftover_old_file_from_the_last_update()
    {
        using var install = TempDir.Create();
        using var stage = TempDir.Create();
        install.Write("muster.exe", "current");
        install.Write("muster.exe.old", "ancient");
        stage.Write("muster.exe", "new exe");

        FileSwap.Apply([new SwapItem(Path.Combine(stage.Path, "muster.exe"), Path.Combine(install.Path, "muster.exe"))]);

        await Assert.That(Read(install.Path, "muster.exe.old")).IsEqualTo("current");
    }

    [Test]
    public async Task Apply_rolls_every_rename_back_when_a_later_step_fails()
    {
        using var install = TempDir.Create();
        using var stage = TempDir.Create();
        install.Write("muster.exe", "old exe");
        install.Write("e_sqlite3.dll", "old sqlite");
        stage.Write("muster.exe", "new exe");
        // the second source is missing, so its move fails after the first file already swapped

        var error = await Assert.That(() => FileSwap.Apply(
        [
            new SwapItem(Path.Combine(stage.Path, "muster.exe"), Path.Combine(install.Path, "muster.exe")),
            new SwapItem(Path.Combine(stage.Path, "e_sqlite3.dll"), Path.Combine(install.Path, "e_sqlite3.dll")),
        ])).Throws<MusterException>();

        await Assert.That(error!.Message).Contains("rolled back");
        await Assert.That(Read(install.Path, "muster.exe")).IsEqualTo("old exe");
        await Assert.That(Read(install.Path, "e_sqlite3.dll")).IsEqualTo("old sqlite");
        await Assert.That(Directory.GetFiles(install.Path, "*.old")).IsEmpty();
    }

    [Test]
    public async Task Apply_adds_a_file_that_did_not_exist_before_and_rollback_removes_it()
    {
        using var install = TempDir.Create();
        using var stage = TempDir.Create();
        stage.Write("extra.dll", "brand new");
        stage.Write("muster.exe", "new exe");
        File.Delete(Path.Combine(stage.Path, "muster.exe"));

        await Assert.That(() => FileSwap.Apply(
        [
            new SwapItem(Path.Combine(stage.Path, "extra.dll"), Path.Combine(install.Path, "extra.dll")),
            new SwapItem(Path.Combine(stage.Path, "muster.exe"), Path.Combine(install.Path, "muster.exe")),
        ])).Throws<MusterException>();

        await Assert.That(Directory.GetFiles(install.Path)).IsEmpty();
    }

    [Test]
    public async Task DeleteLeftovers_removes_muster_old_files_and_nothing_else()
    {
        using var install = TempDir.Create();
        install.Write("muster.exe.old", "x");
        install.Write("muster.old", "x");
        install.Write("e_sqlite3.dll.old", "x");
        install.Write("libe_sqlite3.so.old", "x");
        install.Write("notes.old", "keep");
        install.Write("muster.exe", "keep");

        FileSwap.DeleteLeftovers(install.Path);

        var left = Directory.GetFiles(install.Path).Select(f => Path.GetFileName(f)!).Order().ToArray();
        await Assert.That(left).IsEquivalentTo(new[] { "muster.exe", "notes.old" });
    }
}
