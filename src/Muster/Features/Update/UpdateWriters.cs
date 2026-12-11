using System.Text.Json;
using Muster.Shared.Json;
using Muster.Shared.Output;
using XenoAtom.Terminal;

namespace Muster.Features.Update;

static class UpdateWriters
{
    public static IResultWriter<UpdateLine> For(OutputMode mode) => mode switch
    {
        OutputMode.Json => new UpdateJsonWriter(),
        OutputMode.Pretty => new UpdatePrettyWriter(),
        _ => new UpdatePlainWriter(),
    };
}

sealed class UpdateJsonWriter : IResultWriter<UpdateLine>
{
    public void Write(UpdateLine result, TimeSpan elapsed) =>
        Console.Out.WriteLine(JsonSerializer.Serialize(result, MusterJson.Readable.UpdateLine));
}

// `update <status> <current> <latest>`
sealed class UpdatePlainWriter : IResultWriter<UpdateLine>
{
    public void Write(UpdateLine result, TimeSpan elapsed) =>
        Console.Out.WriteLine($"update {result.Status} {result.Current} {result.Latest}");
}

sealed class UpdatePrettyWriter : IResultWriter<UpdateLine>
{
    public void Write(UpdateLine result, TimeSpan elapsed)
    {
        var text = result.Status switch
        {
            UpdateStatus.UPDATED => $"[green]✓[/] updated muster {result.Current} -> {result.Latest}",
            UpdateStatus.AVAILABLE => $"[yellow]●[/] muster {result.Latest} is available, you have {result.Current}",
            _ => $"[green]✓[/] muster {result.Current} is up to date",
        };
        Terminal.WriteMarkupLine(text);
    }
}
