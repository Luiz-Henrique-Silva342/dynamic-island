using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace DynamicIsland.Setup
{
    /// <summary>Onde instalar. Tudo fica no usuário atual, então não precisa de administrador.</summary>
    internal sealed class InstallTarget
    {
        public InstallTarget(
            string programFolder, IReadOnlyList<string> oldFolders, string desktop, string startMenu, RegistryKey registry)
        {
            ProgramFolder = programFolder;
            OldFolders = oldFolders;
            DesktopShortcut = Path.Combine(desktop, "Dynamic Island.lnk");
            StartMenuShortcut = Path.Combine(startMenu, "Dynamic Island.lnk");
            Registry = registry;
        }

        public static InstallTarget CurrentUser { get; } = CreateForCurrentUser();

        public string ProgramFolder { get; }

        /// <summary>A ponte e o comando "island" das versões instaladas por script.</summary>
        public IReadOnlyList<string> OldFolders { get; }

        public string DesktopShortcut { get; }
        public string StartMenuShortcut { get; }
        public RegistryKey Registry { get; }

        public string AppProgram => Path.Combine(ProgramFolder, "DynamicIsland.exe");
        public string BridgeProgram => Path.Combine(ProgramFolder, "DynamicIsland.Bridge.exe");
        public string Uninstaller => Path.Combine(ProgramFolder, "Uninstall.exe");
        public string ExtensionFolder => Path.Combine(ProgramFolder, "extension");

        private static InstallTarget CreateForCurrentUser()
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return new InstallTarget(
                Path.Combine(local, @"Programs\DynamicIsland"),
                new[] { Path.Combine(local, @"DynamicIsland\bridge"), Path.Combine(local, @"DynamicIsland\cli") },
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Microsoft.Win32.Registry.CurrentUser);
        }
    }
}
