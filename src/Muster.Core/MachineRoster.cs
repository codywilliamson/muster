using Muster.Sessions;

namespace Muster.Shared;

public static class MachineRoster
{
    public static SessionRoster Create(Func<string, string?> getVariable, string homeDirectory, string appDataDirectory, TimeProvider clock)
    {
        var dirs = AgentDirs.All(getVariable, homeDirectory, appDataDirectory).ToDictionary(dir => dir.Agent, dir => dir.Path);
        return new(SessionSources.ForMachine(getVariable, homeDirectory, appDataDirectory), clock,
            agent => Directory.Exists(dirs[agent]));
    }
}
