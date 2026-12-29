using System.Diagnostics;
using DynamicIsland.Cli;

namespace DynamicIsland.Cli.Tests;

public sealed class CommandLineTests : IDisposable
{
    // Espaço e acento no caminho, como em pastas de usuários reais.
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("ilha é ");

    public void Dispose() => _folder.Delete(recursive: true);

    private string Create(string name, string content = "")
    {
        var path = Path.Combine(_folder.FullName, name);
        File.WriteAllText(path, content);
        return path;
    }

    [Theory]
    [InlineData("npm run build", "npm", "run", "build")]
    [InlineData("npm run build", @"C:\x\npm.cmd", "run", "build", "extra")]
    [InlineData("mysql", "mysql", "-psenha", "banco")]
    [InlineData("curl", "curl", "https://eu:senha@site.test")]
    [InlineData("login", "login", "token=abc")]
    [InlineData("sshpass", "sshpass", "abc123", "ssh")]
    [InlineData("vault login", "vault", "login", "s.AbC123")]
    [InlineData("git push", "git", "push", "--force", "origin")]
    public void Label_StopsBeforeAnythingThatMayBeSecret(string expected, string command, params string[] arguments) =>
        Assert.Equal(expected, CommandLine.LabelFor(command, arguments));

    [Fact]
    public void Find_SkipsFilesWindowsCannotRun()
    {
        Create("npm");
        var expected = Create("npm.cmd");

        Assert.Equal(expected, CommandLine.Find("npm", $"C:\\nao-existe;\"{_folder.FullName}\""), ignoreCase: true);
        Assert.Equal(expected, CommandLine.Find("npm.cmd", _folder.FullName), ignoreCase: true);
        Assert.Null(CommandLine.Find("outro", _folder.FullName));
    }

    [Fact]
    public void Find_AcceptsPathToProgram()
    {
        var script = Create("a.bat");

        Assert.Equal(script, CommandLine.Find(Path.ChangeExtension(script, null), ""), ignoreCase: true);
    }

    [Theory]
    [InlineData("simples")]
    [InlineData("")]
    [InlineData("com espaço")]
    [InlineData("a&echo invadiu")]
    [InlineData("\"&echo invadiu")]
    [InlineData("a|b>c<d^e")]
    [InlineData("%PATH%")]
    [InlineData("100%")]
    [InlineData("!PATH!")]
    [InlineData(@"C:\pasta com espaço\")]
    [InlineData("diz \"oi\" agora")]
    [InlineData(@"barra antes de aspas \"" fim")]
    public async Task Script_ReceivesArgumentAsWritten(string argument)
    {
        // O script repassa os argumentos a um programa, como fazem o npm e o npx.
        var echo = Create("echo.js", "console.log(JSON.stringify(process.argv.slice(2)))");
        var script = Create("repassa.cmd", $"@node \"%~dp0{Path.GetFileName(echo)}\" %*\r\n");
        var startInfo = CommandLine.StartInfoFor(script, [argument, "último"]);
        startInfo.RedirectStandardOutput = true;
        startInfo.StandardOutputEncoding = System.Text.Encoding.UTF8;

        using var process = Process.Start(startInfo)!;
        var output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();

        Assert.Equal([argument, "último"], System.Text.Json.JsonSerializer.Deserialize<string[]>(output)!);
    }

    [Fact]
    public void Script_RejectsLineBreaks() =>
        Assert.Throws<ArgumentException>(() => CommandLine.ScriptArguments("a.cmd", ["a\nb"]));
}
