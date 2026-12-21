using Muster.Cli;
using Muster.Sessions;

namespace Muster.Shared;

public static class CliMachineRoster
{
    public static SessionRoster Create(CliEnvironment env) =>
        MachineRoster.Create(env.GetVariable, env.HomeDirectory, env.AppDataDirectory, env.Clock);
}
