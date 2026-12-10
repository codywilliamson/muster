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
}
