using System.IO;
using System.Runtime.InteropServices;
using DynamicIsland.Core;

namespace DynamicIsland.App;

/// <summary>
/// Lê os contadores que os apps mostram na barra de tarefas. O Windows não tem uma função para
/// isso, então a leitura é no banco de notificações dele, só para consulta e só dos contadores:
/// o texto das notificações nunca é lido daqui.
/// </summary>
internal sealed partial class BadgeStore(string path) : IDisposable
{
    private const int Ok = 0;
    private const int Row = 100;
    private const int Done = 101;
    private const int OpenReadOnly = 1;
    private const int BusyTimeoutMs = 200;
    private const string Query =
        "SELECT h.PrimaryId, CAST(n.Payload AS TEXT) FROM Notification n "
        + "JOIN NotificationHandler h ON h.RecordId = n.HandlerId WHERE n.Type = 'badge'";

    private nint _database;

    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        @"Microsoft\Windows\Notifications\wpndatabase.db");

    /// <returns>O contador de cada app, por identificador.</returns>
    /// <exception cref="IOException">O banco está ocupado ou mudou de formato.</exception>
    public Dictionary<string, int> Read()
    {
        nint statement = 0;
        try
        {
            if (_database == 0)
            {
                Check(Open(path, out _database, OpenReadOnly, 0));
                Check(SetBusyTimeout(_database, BusyTimeoutMs));
            }

            Check(Prepare(_database, Query, -1, out statement, 0));
            Dictionary<string, int> badges = [];
            int result;
            while ((result = Step(statement)) == Row)
            {
                if (Marshal.PtrToStringUTF8(ColumnText(statement, 0)) is { } id
                    && Marshal.PtrToStringUTF8(ColumnText(statement, 1)) is { } xml)
                {
                    badges[id] = BadgeText.Parse(xml);
                }
            }

            return result == Done ? badges : throw Failure(result);
        }
        catch (IOException)
        {
            // Terminar a consulta antes de fechar; a próxima leitura abre o banco de novo.
            _ = Finish(statement);
            statement = 0;
            Dispose();
            throw;
        }
        finally
        {
            _ = Finish(statement);
        }
    }

    public void Dispose()
    {
        _ = Close(_database);
        _database = 0;
    }

    private static void Check(int result)
    {
        if (result != Ok)
        {
            throw Failure(result);
        }
    }

    private static IOException Failure(int result) =>
        new($"Não foi possível ler os contadores dos apps (SQLite {result}).");

    // O SQLite que já vem no Windows.
    [LibraryImport("winsqlite3.dll", EntryPoint = "sqlite3_open_v2", StringMarshalling = StringMarshalling.Utf8)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int Open(string path, out nint database, int flags, nint vfs);

    [LibraryImport("winsqlite3.dll", EntryPoint = "sqlite3_busy_timeout")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int SetBusyTimeout(nint database, int milliseconds);

    [LibraryImport("winsqlite3.dll", EntryPoint = "sqlite3_prepare_v2", StringMarshalling = StringMarshalling.Utf8)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int Prepare(nint database, string sql, int length, out nint statement, nint tail);

    [LibraryImport("winsqlite3.dll", EntryPoint = "sqlite3_step")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int Step(nint statement);

    [LibraryImport("winsqlite3.dll", EntryPoint = "sqlite3_column_text")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint ColumnText(nint statement, int column);

    [LibraryImport("winsqlite3.dll", EntryPoint = "sqlite3_finalize")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int Finish(nint statement);

    [LibraryImport("winsqlite3.dll", EntryPoint = "sqlite3_close_v2")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int Close(nint database);
}
