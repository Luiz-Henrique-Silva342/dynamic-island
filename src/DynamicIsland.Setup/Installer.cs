using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using Microsoft.Win32;

namespace DynamicIsland.Setup
{
    /// <summary>Copia os arquivos e registra o app no Windows e nos navegadores.</summary>
    /// <param name="stopPrograms">Fecha a ilha e a ponte, que mantêm os arquivos em uso.</param>
    internal sealed class Installer(InstallTarget target, Action stopPrograms)
    {
        private const string HostName = "com.dynamicisland.bridge";
        private const string ExtensionOrigin = "chrome-extension://dibkedfeelgogfjkafncaephdmhefgik/";
        private const string ValueName = "DynamicIsland";
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\DynamicIsland";

        private static readonly string[] HostKeys =
        [
            @"Software\Google\Chrome\NativeMessagingHosts\" + HostName,
            @"Software\Microsoft\Edge\NativeMessagingHosts\" + HostName,
        ];

        public bool IsInstalled => File.Exists(target.AppProgram);

        public bool HasDesktopShortcut => File.Exists(target.DesktopShortcut);

        public bool StartsWithWindows
        {
            get
            {
                using var run = target.Registry.OpenSubKey(RunKey);
                using var approved = target.Registry.OpenSubKey(ApprovedKey);

                // O Gerenciador de Tarefas desativa sem apagar o registro: marca o primeiro byte como ímpar.
                var isBlocked = approved?.GetValue(ValueName) is byte[] { Length: > 0 } state && (state[0] & 1) == 1;
                return run?.GetValue(ValueName) != null && !isBlocked;
            }
        }

        public void Install(Stream payload, bool desktopShortcut, bool startWithWindows)
        {
            // Extrai à parte: se faltar espaço, a versão instalada continua inteira.
            var staging = target.ProgramFolder + ".new";
            DeleteFolder(staging);
            using (var archive = new ZipArchive(payload, ZipArchiveMode.Read))
            {
                archive.ExtractToDirectory(staging);
            }

            ReplaceProgram(staging);
            RegisterBrowserHost();
            SetPath(include: true);
            SetStartWithWindows(startWithWindows);
            RegisterUninstaller();

            CreateShortcut(target.StartMenuShortcut);
            if (desktopShortcut)
            {
                CreateShortcut(target.DesktopShortcut);
            }
            else
            {
                DeleteOwnShortcut(target.DesktopShortcut);
            }

            foreach (var folder in target.OldFolders)
            {
                TryDeleteFolder(folder);
            }
        }

        /// <summary>Desfaz a instalação, menos a pasta do programa, que contém o próprio desinstalador.</summary>
        public void Unregister()
        {
            WithoutBrowserHost(stopPrograms);
            SetPath(include: false);
            SetStartWithWindows(false);
            DeleteOwnShortcut(target.StartMenuShortcut);
            DeleteOwnShortcut(target.DesktopShortcut);
            target.Registry.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);
        }

        private void ReplaceProgram(string staging)
        {
            var previous = target.ProgramFolder + ".old";
            DeleteFolder(previous);

            WithoutBrowserHost(() =>
            {
                stopPrograms();
                if (Directory.Exists(target.ProgramFolder))
                {
                    Directory.Move(target.ProgramFolder, previous);
                }

                try
                {
                    Directory.Move(staging, target.ProgramFolder);
                }
                catch when (Directory.Exists(previous))
                {
                    Directory.Move(previous, target.ProgramFolder);
                    throw;
                }
            });
            TryDeleteFolder(previous);
        }

        /// <summary>Tira a ponte do navegador, para ele não a reabrir durante a ação; se a ação falhar, devolve.</summary>
        private void WithoutBrowserHost(Action action)
        {
            var manifests = HostKeys.ToDictionary(path => path, ReadBrowserHost);
            RemoveBrowserHost();
            try
            {
                action();
            }
            catch
            {
                foreach (var host in manifests.Where(host => host.Value is not null))
                {
                    using var key = target.Registry.CreateSubKey(host.Key);
                    key.SetValue("", host.Value);
                }

                throw;
            }
        }

        private object? ReadBrowserHost(string path)
        {
            using var key = target.Registry.OpenSubKey(path);
            return key?.GetValue("");
        }

        private void RegisterBrowserHost()
        {
            var manifestPath = Path.Combine(target.ProgramFolder, HostName + ".json");
            var program = target.BridgeProgram.Replace(@"\", @"\\");
            File.WriteAllText(
                manifestPath,
                "{\n"
                + $"  \"name\": \"{HostName}\",\n"
                + "  \"description\": \"Ponte da Dynamic Island\",\n"
                + $"  \"path\": \"{program}\",\n"
                + "  \"type\": \"stdio\",\n"
                + $"  \"allowed_origins\": [\"{ExtensionOrigin}\"]\n"
                + "}\n",
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            foreach (var path in HostKeys)
            {
                using var key = target.Registry.CreateSubKey(path);
                key.SetValue("", manifestPath);
            }
        }

        private void RemoveBrowserHost()
        {
            foreach (var path in HostKeys)
            {
                target.Registry.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
            }
        }

        private void SetPath(bool include)
        {
            using var key = target.Registry.CreateSubKey("Environment");

            // Sem expandir, para manter trechos como %USERPROFILE% do jeito que estão.
            var current = key.GetValue("Path", "", RegistryValueOptions.DoNotExpandEnvironmentNames) as string ?? "";
            var ours = target.OldFolders.Concat([target.ProgramFolder]).ToList();
            var entries = current
                .Split([';'], StringSplitOptions.RemoveEmptyEntries)
                .Where(entry => !ours.Contains(entry.TrimEnd('\\'), StringComparer.OrdinalIgnoreCase));
            var updated = string.Join(";", include ? entries.Concat([target.ProgramFolder]) : entries);
            if (updated != current)
            {
                key.SetValue("Path", updated, RegistryValueKind.ExpandString);
            }
        }

        private void SetStartWithWindows(bool isEnabled)
        {
            using var run = target.Registry.CreateSubKey(RunKey);
            using var approved = target.Registry.OpenSubKey(ApprovedKey, writable: true);
            approved?.DeleteValue(ValueName, throwOnMissingValue: false);
            if (isEnabled)
            {
                run.SetValue(ValueName, $"\"{target.AppProgram}\"");
            }
            else
            {
                run.DeleteValue(ValueName, throwOnMissingValue: false);
            }
        }

        private void RegisterUninstaller()
        {
            using var key = target.Registry.CreateSubKey(UninstallKey);
            key.SetValue("DisplayName", "Dynamic Island");
            key.SetValue("DisplayIcon", target.AppProgram);
            key.SetValue("DisplayVersion", Assembly.GetExecutingAssembly().GetName().Version.ToString(3));
            key.SetValue("Publisher", "Dynamic Island");
            key.SetValue("InstallLocation", target.ProgramFolder);
            key.SetValue("UninstallString", $"\"{target.Uninstaller}\"");
            key.SetValue("EstimatedSize", (int)(FolderSize(target.ProgramFolder) / 1024), RegistryValueKind.DWord);
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }

        private void CreateShortcut(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var shortcut = OpenShortcut(path);
            shortcut.TargetPath = target.AppProgram;
            shortcut.WorkingDirectory = target.ProgramFolder;
            shortcut.IconLocation = target.AppProgram + ",0";
            shortcut.Description = "Abre a Dynamic Island";
            shortcut.Save();
        }

        // Um atalho com o mesmo nome pode ser da pessoa e apontar para outro lugar.
        private void DeleteOwnShortcut(string path)
        {
            if (File.Exists(path)
                && string.Equals((string)OpenShortcut(path).TargetPath, target.AppProgram, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(path);
            }
        }

        private static dynamic OpenShortcut(string path)
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", throwOnError: true));
            return shell.CreateShortcut(path);
        }

        private static long FolderSize(string folder) =>
            new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories).Sum(file => file.Length);

        // Uma sobra em uso, como a pasta atual de um terminal, não é motivo para a instalação falhar.
        private static void TryDeleteFolder(string folder)
        {
            try
            {
                DeleteFolder(folder);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }

        private static void DeleteFolder(string folder)
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }
}
