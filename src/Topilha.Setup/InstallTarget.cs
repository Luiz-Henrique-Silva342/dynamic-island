using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace Topilha.Setup
{
    /// <summary>Onde instalar. Tudo fica no usuário atual, então não precisa de administrador.</summary>
    internal sealed class InstallTarget
    {
        /// <summary>O nome do app até a versão 1.2.0.</summary>
        private const string PreviousName = "Dynamic Island";

        /// <param name="previousProgramFolder">Onde ficava o programa até a versão 1.2.0.</param>
        /// <param name="previousDataFolder">Onde ficavam as configurações até a versão 1.2.0.</param>
        public InstallTarget(
            string programFolder, string dataFolder, string previousProgramFolder, string previousDataFolder,
            string desktop, string startMenu, RegistryKey registry)
        {
            ProgramFolder = programFolder;
            SettingsFile = Path.Combine(dataFolder, "settings.json");
            PreviousDataFolder = previousDataFolder;
            PreviousSettingsFile = Path.Combine(previousDataFolder, "settings.json");
            PreviousAppProgram = Path.Combine(previousProgramFolder, "DynamicIsland.exe");
            OldFolders =
            [
                previousProgramFolder, Path.Combine(previousDataFolder, "bridge"), Path.Combine(previousDataFolder, "cli"),
            ];
            PreviousDesktopShortcut = Path.Combine(desktop, PreviousName + ".lnk");
            PreviousStartMenuShortcut = Path.Combine(startMenu, PreviousName + ".lnk");
            DesktopShortcut = Path.Combine(desktop, "Topilha.lnk");
            StartMenuShortcut = Path.Combine(startMenu, "Topilha.lnk");
            Registry = registry;
        }

        public static InstallTarget CurrentUser { get; } = CreateForCurrentUser();

        public string ProgramFolder { get; }

        public string SettingsFile { get; }
        public string PreviousDataFolder { get; }
        public string PreviousSettingsFile { get; }
        public string PreviousAppProgram { get; }
        public string PreviousDesktopShortcut { get; }
        public string PreviousStartMenuShortcut { get; }

        /// <summary>O programa com o nome antigo, e a ponte e o comando "island" das versões instaladas por script.</summary>
        public IReadOnlyList<string> OldFolders { get; }

        public string DesktopShortcut { get; }
        public string StartMenuShortcut { get; }
        public RegistryKey Registry { get; }

        public string AppProgram => Path.Combine(ProgramFolder, "Topilha.exe");
        public string BridgeProgram => Path.Combine(ProgramFolder, "Topilha.Bridge.exe");
        public string Uninstaller => Path.Combine(ProgramFolder, "Uninstall.exe");
        public string ExtensionFolder => Path.Combine(ProgramFolder, "extension");

        private static InstallTarget CreateForCurrentUser()
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return new InstallTarget(
                Path.Combine(local, @"Programs\Topilha"),
                Path.Combine(local, "Topilha"),
                Path.Combine(local, @"Programs\DynamicIsland"),
                Path.Combine(local, "DynamicIsland"),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Microsoft.Win32.Registry.CurrentUser);
        }
    }
}
