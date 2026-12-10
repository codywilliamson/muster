namespace Muster.Sessions.Antigravity;

static class AntigravityTitle
{
    // the generated title wins, else the first prompt (preview), else the subagent name, else ""
    public static string Pick(string title, string preview, string agentName)
    {
        var source = !string.IsNullOrWhiteSpace(title) ? title
            : !string.IsNullOrWhiteSpace(preview) ? preview
            : agentName;
        return DisplayText.Title(source);
    }

    // a subagent is best known by its agent name, then its title, then its first prompt
    public static string ForChild(string agentName, string title, string preview) =>
        DisplayText.Title(FirstNonBlank(agentName, title, preview));

    static string FirstNonBlank(params string[] values) => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? "";
}
