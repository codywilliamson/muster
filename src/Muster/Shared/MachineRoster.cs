using Muster.Cli;
using Muster.Sessions;

namespace Muster.Shared;

public static class MachineRoster
{
    // every agent this machine has, read through the run's environment so tests can point it at a fake home
    public static SessionRoster Create(CliEnvironment env)
    {
        var dirs = AgentDirs.All(env.GetVariable, env.HomeDirectory, env.AppDataDirectory).ToDictionary(dir => dir.Agent, dir => dir.Path);
        return new(
            SessionSources.ForMachine(env.GetVariable, env.HomeDirectory, env.AppDataDirectory),
            env.Clock,
            agent => Directory.Exists(dirs[agent]));
    }
}
