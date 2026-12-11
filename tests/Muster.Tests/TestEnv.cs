using Muster.Cli;

namespace Muster.Tests;

static class TestEnv
{
    // a home that never exists, so no test reads the real agent dirs of whoever runs it
    public const string NO_HOME = "/muster-test-home-that-does-not-exist";

    public static CliEnvironment Create(bool stdoutRedirected = false, params (string Name, string Value)[] variables) =>
        Create("/work", stdoutRedirected, variables);

    public static CliEnvironment Create(string currentDirectory, bool stdoutRedirected = false, params (string Name, string Value)[] variables) =>
        Create(currentDirectory, TimeProvider.System, stdoutRedirected, variables);

    public static CliEnvironment Create(string currentDirectory, TimeProvider clock, bool stdoutRedirected = false, params (string Name, string Value)[] variables)
    {
        var map = variables.ToDictionary(v => v.Name, v => v.Value);
        return new CliEnvironment(
            currentDirectory,
            NO_HOME,
            Path.Combine(NO_HOME, "appdata"),
            stdoutRedirected,
            StdinRedirected: false,
            name => map.GetValueOrDefault(name),
            clock,
            "0.0.0",
            "testbox",
            ProcessPath: null,
            RuntimeId: "win-x64");
    }
}
