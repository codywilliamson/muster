namespace Muster.Tests;

// an app that exited without checkpointing leaves db, -wal and -shm behind with nobody holding them.
// copying the three files out from under a held writer gives exactly that, with the newest rows only in the wal
static class LeftoverSidecars
{
    static readonly string[] SUFFIXES = ["", "-wal", "-shm"];

    public static void Copy(string heldDbPath, string targetDbPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(targetDbPath)!);
        foreach (var suffix in SUFFIXES)
        {
            File.WriteAllBytes(targetDbPath + suffix, DirSnapshot.ReadShared(heldDbPath + suffix));
        }
    }
}
