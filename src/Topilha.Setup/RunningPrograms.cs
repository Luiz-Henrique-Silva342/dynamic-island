using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace Topilha.Setup
{
    /// <summary>Fecha o que está usando os arquivos da instalação.</summary>
    internal static class RunningPrograms
    {
        /// <summary>O nome atual e o usado até a versão 1.2.0.</summary>
        private static readonly string[] AppNames = ["Topilha", "DynamicIsland"];

        private const int ExitTimeout = 5000;

        /// <exception cref="InvalidOperationException">Há um comando em andamento, que fechar interromperia.</exception>
        public static void Stop(InstallTarget target)
        {
            var folders = target.OldFolders.Concat([target.ProgramFolder]).ToList();
            bool IsInstalled(Process process) =>
                PathOf(process) is { } path && folders.Contains(Path.GetDirectoryName(path), StringComparer.OrdinalIgnoreCase);

            if (Process.GetProcessesByName("island").Any(IsInstalled))
            {
                throw new InvalidOperationException(
                    "Há um comando \"island run\" em andamento. Espere ele terminar e tente de novo.");
            }

            foreach (var name in AppNames)
            {
                // Só uma ilha roda por vez, então qualquer uma aberta impediria a nova de abrir.
                if (EventWaitHandle.TryOpenExisting($@"Local\{name}.Exit", out var exit))
                {
                    using (exit)
                    {
                        exit.Set();
                    }
                }

                foreach (var island in Process.GetProcessesByName(name))
                {
                    Close(island, exit is null ? 0 : ExitTimeout);
                }

                foreach (var bridge in Process.GetProcessesByName(name + ".Bridge").Where(IsInstalled))
                {
                    Close(bridge, 0);
                }
            }
        }

        private static void Close(Process process, int timeout)
        {
            try
            {
                if (!process.WaitForExit(timeout))
                {
                    process.Kill();
                    process.WaitForExit();
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
            {
                // Já fechou sozinho, ou é de outro usuário do Windows.
            }
        }

        private static string? PathOf(Process process)
        {
            try
            {
                return process.MainModule?.FileName;
            }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
            {
                return null;
            }
        }
    }
}
