using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Muster.Cli;

// the only file that touches Console and Environment, built once in Program
public sealed record CliEnvironment(
    string CurrentDirectory,
    string HomeDirectory,
    string AppDataDirectory,
    bool StdoutRedirected,
    bool StdinRedirected,
    Func<string, string?> GetVariable,
    TimeProvider Clock,
    string Version,
    string MachineName,
    string? ProcessPath,
    string RuntimeId)
{
    public static CliEnvironment FromProcess() => new(
        Environment.CurrentDirectory,
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        Console.IsOutputRedirected,
        Console.IsInputRedirected,
        Environment.GetEnvironmentVariable,
        TimeProvider.System,
        typeof(CliEnvironment).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion,
        Dns.GetHostName(),
        Environment.ProcessPath,
        RuntimeInformation.RuntimeIdentifier);
}
