// "island run -- comando": roda o comando neste mesmo terminal e mostra o andamento na ilha.
// O código de saída é o do próprio comando, para funcionar dentro de outros scripts.
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using DynamicIsland.Cli;
using DynamicIsland.Core;

const int UsageError = 2;
const int CannotRun = 126;
const int NotFound = 127;

string[] command = args switch
{
    ["run", "--", .. var rest] => rest,
    ["run", .. var rest] => rest,
    _ => [],
};
if (command.Length == 0)
{
    return Fail("Uso: island run -- comando [argumentos]\nExemplo: island run -- npm run build", UsageError);
}

var (name, arguments) = (command[0], command[1..]);
if (CommandLine.Find(name, Environment.GetEnvironmentVariable("PATH") ?? "") is not { } program)
{
    return Fail(
        $"island: programa não encontrado: {name}\n" +
        "Comandos internos do terminal precisam dele: island run -- powershell -Command \"...\"",
        NotFound);
}

// O Ctrl+C chega também ao comando, que decide como parar; aqui só se espera por ele.
var wasInterrupted = false;
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    Volatile.Write(ref wasInterrupted, true);
};

Process process;
try
{
    process = Process.Start(CommandLine.StartInfoFor(program, arguments))!;
}
catch (Exception ex) when (ex is Win32Exception or ArgumentException)
{
    return Fail($"island: não foi possível iniciar {name}: {ex.Message}", CannotRun);
}

using (process)
{
    await using var island = new IslandConnection();
    var isConnected = await island.TryConnectAsync();
    if (isConnected)
    {
        await island.SendAsync(new CommandMessage(CommandLine.LabelFor(name, arguments)));
    }

    await process.WaitForExitAsync();
    if (isConnected)
    {
        // Quem apertou Ctrl+C já sabe que o comando parou, então a ilha não avisa.
        int? exitCode = Volatile.Read(ref wasInterrupted) ? null : process.ExitCode;
        await island.SendAsync(new CommandMessage(IsFinished: true, ExitCode: exitCode));
    }

    return process.ExitCode;
}

static int Fail(string message, int exitCode)
{
    Console.OutputEncoding = Encoding.UTF8;
    Console.Error.WriteLine(message);
    return exitCode;
}
