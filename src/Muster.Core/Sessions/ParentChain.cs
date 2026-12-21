namespace Muster.Sessions;

// children are one level deep on the wire, so a grandchild is filed under the top of its chain
public static class ParentChain
{
    // a cycle or a chain this deep is bad data: stop there instead of looping
    const int MAX_DEPTH = 32;

    // parentOf maps every known id to its parent (null at the top). returns the top-most known ancestor of parentId
    public static string Root(string parentId, IReadOnlyDictionary<string, string?> parentOf)
    {
        var current = parentId;
        for (var depth = 0; depth < MAX_DEPTH && parentOf.TryGetValue(current, out var up) && up is not null; depth++)
        {
            current = up;
        }

        return current;
    }
}
