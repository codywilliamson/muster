using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Muster.Sessions;
using static Microsoft.UI.Reactor.Factories;
using static Microsoft.UI.Reactor.Core.Theme;

namespace Muster.Desktop;

internal static class SessionBoard
{
    public static Element Render(DesktopModel model) => Component<SessionBoardView, DesktopModel>(model);
}

internal sealed class SessionBoardView : Component<DesktopModel>
{
    static readonly SessionBay[] BayOrder =
        [SessionBay.NeedsYou, SessionBay.YourMove, SessionBay.Working, SessionBay.StandingBy, SessionBay.Done];

    public override Element Render()
    {
        var model = Props;
        var (query, setQuery) = UseState("");
        var (agent, setAgent) = UseState<AgentKind?>(null);
        var sessions = model.Roster.Sessions;
        var agents = sessions.Select(s => s.Agent).Distinct().Order().ToArray();
        var selected = agent is { } current && agents.Contains(current) ? agent : null;
        var shown = sessions.Where(s => (selected is null || s.Agent == selected) &&
            (query.Length == 0 || s.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
             s.Project.Contains(query, StringComparison.OrdinalIgnoreCase) ||
             s.Branch?.Contains(query, StringComparison.OrdinalIgnoreCase) == true ||
             s.Agent.ToString().Contains(query, StringComparison.OrdinalIgnoreCase))).ToArray();
        var counts = BayOrder.Select(bay => (bay, count: sessions.Count(s => model.Bay(s) == bay))).ToArray();

        return Grid(columns: [GridSize.Star()], rows: [GridSize.Auto, GridSize.Star()],
            VStack(16,
                Grid(columns: [GridSize.Auto, GridSize.Star(), GridSize.Auto], rows: [GridSize.Auto],
                    HStack(10,
                        Image("ms-appx:///Assets/muster.png").Size(32, 32).AccessibilityHidden(),
                        TextBlock("muster").FontSize(24).Bold()),
                    Caption(model.Feedback).Padding(16, 10, 0, 0).Grid(column: 1),
                    TextBox(query, setQuery, placeholderText: "Search sessions").AutomationName("Search sessions").Width(250).Grid(column: 2)),
                HStack(20, counts.Select(pair =>
                    (Element)HStack(5,
                        TextBlock(Mark(pair.bay)).Foreground(Color(pair.bay)),
                        TextBlock(pair.count.ToString()).Bold(),
                        Caption(Label(pair.bay)).Foreground(SecondaryText))).ToArray()),
                agents.Length < 2 ? Empty() :
                    HStack(4, new Element[] { FilterButton("All", selected is null, () => setAgent(null)) }
                        .Concat(agents.Select(a => FilterButton(a.ToString(), selected == a, () => setAgent(a)))).ToArray())
            ).Padding(24, 20, 24, 16).Background(LayerFill).Grid(row: 0),
            ScrollView(VStack(0,
                shown.Length == 0
                    ? (Element)TextBlock(sessions.Count == 0 ? "No sessions yet" : "No sessions match")
                        .FontSize(19).Foreground(SecondaryText).Padding(8, 16, 8, 16)
                    : Empty(),
                VStack(24, BayOrder.Where(bay => shown.Any(s => model.Bay(s) == bay))
                    .Select(bay => Section(model, bay, shown).WithKey(bay.ToString())).ToArray())))
                .Padding(24).Grid(row: 1))
            .Background(SolidBackground);
    }

    static Element FilterButton(string label, bool selected, Action click) =>
        Button(label, click).Background(selected ? Accent : SubtleFill)
            .AutomationName($"Show {label} sessions");

    static Element Section(DesktopModel model, SessionBay bay, SessionSnapshot[] sessions)
    {
        var list = sessions.Where(s => model.Bay(s) == bay).ToArray();
        return VStack(10,
            HStack(8,
                TextBlock(Mark(bay)).Foreground(Color(bay)),
                TextBlock(Label(bay).ToUpperInvariant()).SemiBold().FontSize(12),
                Caption(list.Length.ToString()).Foreground(TertiaryText)),
            VStack(8, list.Select(s => SessionRow(model, s, bay).WithKey($"{s.Agent}:{s.Id}")).ToArray()));
    }

    static Element SessionRow(DesktopModel model, SessionSnapshot session, SessionBay bay)
    {
        var age = model.Now - session.StateSince;
        var activity = session.Stale ? "No recent log entries" : session.Activity ?? session.State switch
        {
            SessionState.Working => "Working",
            SessionState.NeedsYou => "Waiting for input",
            _ => "Turn ended"
        };
        var detail = session.Branch is null ? session.Project : $"{session.Project} on {session.Branch}";
        if (session.Subagents > 0)
        {
            detail += $"  ·  {session.Subagents} active subagent(s)";
        }
        var action = bay == SessionBay.Done ? "Undo" : "Mark done";
        var controls = new List<Element>();
        if (session.ResumeCommand is { } command)
        {
            controls.Add(Button("Copy resume", () => model.Copy(command)).AutomationName($"Copy resume command for {session.Title}"));
        }
        controls.Add(Button("Path", () => model.Copy(session.Cwd)).AutomationName($"Copy folder path for {session.Title}"));
        if (session.State == SessionState.Idle)
        {
            controls.Add(Button(action, () => model.ToggleDone(session)).AutomationName($"{action} {session.Title}"));
        }
        return Border(
            Grid(columns: [GridSize.Px(126), GridSize.Star()], rows: [GridSize.Auto],
                Border(VStack(5,
                    TextBlock(Mark(bay)).FontSize(18).Foreground(Color(bay)),
                    TextBlock(Label(bay)).SemiBold().FontSize(13),
                    Caption((session.Stale ? "Quiet " : "") + Age(age)).FontSize(12)))
                    .Padding(14).Background(Tint(bay)),
                Grid(columns: [GridSize.Star(), GridSize.Auto], rows: [GridSize.Auto, GridSize.Auto, GridSize.Auto],
                    TextBlock(session.Title.Length > 0 ? session.Title : session.Project)
                        .FontSize(16).SemiBold()
                        .Set(text => text.TextTrimming = Microsoft.UI.Xaml.TextTrimming.CharacterEllipsis)
                        .ToolTip(session.Title).Grid(row: 0, column: 0),
                    Caption(detail).Foreground(SecondaryText)
                        .Set(text => text.TextTrimming = Microsoft.UI.Xaml.TextTrimming.CharacterEllipsis)
                        .ToolTip(detail).Grid(row: 1, column: 0),
                    Caption(activity)
                        .Foreground(SecondaryText)
                        .Set(text => text.TextTrimming = Microsoft.UI.Xaml.TextTrimming.CharacterEllipsis)
                        .Grid(row: 2, column: 0),
                    VStack(9,
                        HStack(6,
                            Border(Image(model.Logo(session.Agent).ToString()).Size(16, 16).AccessibilityHidden())
                                .Background(Ref("SystemControlForegroundChromeWhiteBrush")).Padding(4).CornerRadius(5),
                            Caption(session.Agent.ToString()).SemiBold(),
                            Caption(session.Model ?? "").Foreground(TertiaryText).MaxWidth(142)),
                        HStack(4, controls.ToArray()))
                        .Padding(16, 0, 0, 0).Grid(row: 0, column: 1, rowSpan: 3))
                    .Padding(16).Grid(column: 1)))
            .Background(CardBackground).WithBorder(CardStroke, 1).CornerRadius(10);
    }

    static string Label(SessionBay bay) => bay switch
    {
        SessionBay.NeedsYou => "Needs you",
        SessionBay.YourMove => "Your move",
        SessionBay.Working => "Working",
        SessionBay.StandingBy => "Standing by",
        _ => "Done"
    };
    static string Mark(SessionBay bay) => bay switch
    {
        SessionBay.NeedsYou => "◆",
        SessionBay.YourMove => "●",
        SessionBay.Working => "◉",
        SessionBay.StandingBy => "○",
        _ => "✓"
    };
    static ThemeRef Color(SessionBay bay) => bay switch
    {
        SessionBay.NeedsYou => SystemCaution,
        SessionBay.YourMove => SystemSuccess,
        SessionBay.Working => SystemAttention,
        _ => TertiaryText
    };
    static ThemeRef Tint(SessionBay bay) => bay switch
    {
        SessionBay.NeedsYou => SystemCautionBackground,
        SessionBay.YourMove => SystemSuccessBackground,
        SessionBay.Working => SystemAttentionBackground,
        _ => SystemNeutralBackground
    };
    static string Age(TimeSpan age) => age.TotalHours >= 1 ? $"{(int)age.TotalHours}h {age.Minutes:00}m"
        : age.TotalMinutes >= 1 ? $"{(int)age.TotalMinutes}m {age.Seconds:00}s"
        : $"{Math.Max(0, age.Seconds)}s";
}
