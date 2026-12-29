using System;
using System.IO;
using System.IO.Compression;
using Microsoft.Win32;
using Xunit;

namespace Topilha.Setup.Tests
{
    /// <summary>Instala em pastas e em uma chave de registro temporárias.</summary>
    public sealed class InstallerTests : IDisposable
    {
        private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        private const string Uninstall = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Topilha";
        private const string Chrome = @"Software\Google\Chrome\NativeMessagingHosts\com.topilha.bridge";
        private const string PreviousUninstall = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\DynamicIsland";
        private const string PreviousChrome = @"Software\Google\Chrome\NativeMessagingHosts\com.dynamicisland.bridge";

        private readonly string _root = Path.Combine(Path.GetTempPath(), "ilha é " + Guid.NewGuid().ToString("N"));
        private readonly string _keyPath = @"Software\Topilha.Tests\" + Guid.NewGuid().ToString("N");
        private readonly RegistryKey _registry;
        private readonly InstallTarget _target;
        private readonly Installer _installer;

        public InstallerTests()
        {
            _registry = Registry.CurrentUser.CreateSubKey(_keyPath);
            _target = new InstallTarget(
                Path.Combine(_root, "app"), Path.Combine(_root, "dados"),
                Path.Combine(_root, "app antigo"), Path.Combine(_root, "dados antigos"),
                Path.Combine(_root, "desktop"), Path.Combine(_root, "menu"), _registry);
            Directory.CreateDirectory(Path.Combine(_root, "desktop"));
            _installer = new Installer(_target, () => { });
        }

        public void Dispose()
        {
            _registry.Dispose();
            Registry.CurrentUser.DeleteSubKeyTree(_keyPath);
            Directory.Delete(_root, recursive: true);
        }

        private static Stream Payload(string content = "1")
        {
            var stream = new MemoryStream();
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var name in new[] { "Topilha.exe", "Topilha.Bridge.exe", "Uninstall.exe", "extension/manifest.json" })
                {
                    using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                    writer.Write(content);
                }
            }

            stream.Position = 0;
            return stream;
        }

        private object? Value(string path, string name)
        {
            using var key = _registry.OpenSubKey(path);
            return key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        }

        private void SetPath(string path)
        {
            using var key = _registry.CreateSubKey("Environment");
            key.SetValue("Path", path, RegistryValueKind.ExpandString);
        }

        [Fact]
        public void Install_RegistersEverything()
        {
            _installer.Install(Payload(), desktopShortcut: true, startWithWindows: true);

            Assert.True(_installer.IsInstalled);
            Assert.True(File.Exists(_target.DesktopShortcut));
            Assert.True(File.Exists(_target.StartMenuShortcut));
            Assert.Equal($"\"{_target.AppProgram}\"", Value(Run, "Topilha"));
            Assert.Equal($"\"{_target.Uninstaller}\"", Value(Uninstall, "UninstallString"));

            var manifest = File.ReadAllBytes((string)Value(Chrome, "")!);
            Assert.Equal((byte)'{', manifest[0]);
            Assert.Contains(_target.BridgeProgram.Replace(@"\", @"\\"), System.Text.Encoding.UTF8.GetString(manifest));
        }

        [Fact]
        public void Path_KeepsOtherEntries_AndReplacesOldFolders()
        {
            SetPath($@"%USERPROFILE%\bin;{_target.OldFolders[1]};C:\Outro");
            _installer.Install(Payload(), false, false);
            _installer.Install(Payload(), false, false);
            Assert.Equal($@"%USERPROFILE%\bin;C:\Outro;{_target.ProgramFolder}", Value("Environment", "Path"));

            _installer.Unregister();
            Assert.Equal(@"%USERPROFILE%\bin;C:\Outro", Value("Environment", "Path"));
        }

        [Fact]
        public void Update_ReplacesFiles_AndRemovesOldFolders()
        {
            Directory.CreateDirectory(_target.OldFolders[0]);
            _installer.Install(Payload("1"), true, true);
            File.WriteAllText(Path.Combine(_target.ProgramFolder, "sobra.dll"), "");

            _installer.Install(Payload("2"), false, false);

            Assert.Equal("2", File.ReadAllText(_target.AppProgram));
            Assert.False(File.Exists(Path.Combine(_target.ProgramFolder, "sobra.dll")));
            Assert.False(Directory.Exists(_target.OldFolders[0]));
            Assert.False(File.Exists(_target.DesktopShortcut));
            Assert.Null(Value(Run, "Topilha"));
        }

        [Fact]
        public void FailedUpdate_KeepsPreviousVersionWorking()
        {
            _installer.Install(Payload("1"), true, true);
            var blocked = new Installer(_target, () => throw new InvalidOperationException("em uso"));
            Assert.Throws<InvalidOperationException>(() => blocked.Install(Payload("2"), true, true));
            Assert.Equal("1", File.ReadAllText(_target.AppProgram));
            Assert.NotNull(Value(Chrome, ""));

            using (File.Open(_target.AppProgram, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Assert.ThrowsAny<IOException>(() => _installer.Install(Payload("2"), true, true));
            }

            Assert.Equal("1", File.ReadAllText(_target.AppProgram));
            Assert.NotNull(Value(Chrome, ""));
        }

        [Fact]
        public void RefusedUninstall_KeepsBrowserBridge()
        {
            _installer.Install(Payload(), true, true);
            var blocked = new Installer(_target, () => throw new InvalidOperationException("em uso"));

            Assert.Throws<InvalidOperationException>(blocked.Unregister);

            Assert.NotNull(Value(Chrome, ""));
            Assert.NotNull(Value(Uninstall, "DisplayName"));
        }

        [Fact]
        public void FailedFirstInstall_KeepsBridgeInstalledByScript()
        {
            using (var key = _registry.CreateSubKey(Chrome))
            {
                key.SetValue("", @"C:\antiga\ponte.json");
            }

            var blocked = new Installer(_target, () => throw new InvalidOperationException("em uso"));
            Assert.Throws<InvalidOperationException>(() => blocked.Install(Payload(), true, true));

            Assert.Equal(@"C:\antiga\ponte.json", Value(Chrome, ""));
        }

        [Fact]
        public void OldFolderInUse_DoesNotFailInstall()
        {
            var old = Directory.CreateDirectory(_target.OldFolders[1]);
            using (File.Open(Path.Combine(old.FullName, "island.exe"), FileMode.Create, FileAccess.Write, FileShare.None))
            {
                _installer.Install(Payload(), true, true);
            }

            Assert.True(_installer.IsInstalled);
        }

        [Theory]
        [InlineData(2, true)]
        [InlineData(3, false)]
        public void StartsWithWindows_RespectsTaskManager(byte state, bool expected)
        {
            _installer.Install(Payload(), false, true);
            using (var approved = _registry.CreateSubKey(Approved))
            {
                approved.SetValue("Topilha", new byte[] { state, 0, 0 });
            }

            Assert.Equal(expected, _installer.StartsWithWindows);
        }

        [Fact]
        public void EnablingAutostart_UndoesTaskManagerBlock()
        {
            using (var approved = _registry.CreateSubKey(Approved))
            {
                approved.SetValue("Topilha", new byte[] { 3, 0, 0 });
            }

            _installer.Install(Payload(), false, true);

            Assert.Null(Value(Approved, "Topilha"));
        }

        /// <summary>Deixa o que a versão 1.2.0 deixava, quando o app se chamava Dynamic Island.</summary>
        private void InstallPreviousName()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_target.PreviousAppProgram)!);
            File.WriteAllText(_target.PreviousAppProgram, "antigo");
            Directory.CreateDirectory(_target.PreviousDataFolder);
            File.WriteAllText(_target.PreviousSettingsFile, "minhas");
            Directory.CreateDirectory(Path.Combine(_root, "menu"));
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            foreach (var path in new[] { _target.PreviousDesktopShortcut, _target.PreviousStartMenuShortcut })
            {
                var shortcut = shell.CreateShortcut(path);
                shortcut.TargetPath = _target.PreviousAppProgram;
                shortcut.Save();
            }

            foreach (var (path, name) in new[] { (Run, "DynamicIsland"), (PreviousUninstall, "DisplayName"), (PreviousChrome, "") })
            {
                using var key = _registry.CreateSubKey(path);
                key.SetValue(name, "antigo");
            }

            SetPath($@"C:\Outro;{Path.GetDirectoryName(_target.PreviousAppProgram)}");
        }

        [Fact]
        public void PreviousName_IsReplaced_KeepingSettings()
        {
            InstallPreviousName();
            Assert.True(_installer.IsInstalled && _installer.HasPreviousName);
            Assert.True(_installer.HasDesktopShortcut && _installer.StartsWithWindows);

            _installer.Install(Payload(), true, true);

            Assert.False(_installer.HasPreviousName);
            Assert.Equal("minhas", File.ReadAllText(_target.SettingsFile));
            Assert.False(Directory.Exists(_target.PreviousDataFolder));
            Assert.False(Directory.Exists(Path.GetDirectoryName(_target.PreviousAppProgram)));
            Assert.False(File.Exists(_target.PreviousDesktopShortcut));
            Assert.False(File.Exists(_target.PreviousStartMenuShortcut));
            Assert.True(File.Exists(_target.DesktopShortcut));
            Assert.Null(Value(Run, "DynamicIsland"));
            Assert.Null(Value(PreviousUninstall, "DisplayName"));
            Assert.Null(Value(PreviousChrome, ""));
            Assert.NotNull(Value(Chrome, ""));
            Assert.Equal($@"C:\Outro;{_target.ProgramFolder}", Value("Environment", "Path"));
        }

        [Fact]
        public void PreviousName_StaysWorking_WhenInstallFails()
        {
            InstallPreviousName();
            var blocked = new Installer(_target, () => throw new InvalidOperationException("em uso"));

            Assert.Throws<InvalidOperationException>(() => blocked.Install(Payload(), true, true));

            Assert.True(File.Exists(_target.PreviousAppProgram));
            Assert.True(File.Exists(_target.PreviousSettingsFile));
            Assert.Equal("antigo", Value(PreviousChrome, ""));
            Assert.Equal("antigo", Value(Run, "DynamicIsland"));
        }

        [Fact]
        public void PreviousSettings_DoNotReplaceCurrentOnes()
        {
            InstallPreviousName();
            Directory.CreateDirectory(Path.GetDirectoryName(_target.SettingsFile)!);
            File.WriteAllText(_target.SettingsFile, "novas");

            _installer.Install(Payload(), true, true);

            Assert.Equal("novas", File.ReadAllText(_target.SettingsFile));
        }

        [Fact]
        public void Unregister_LeavesNothingBehind_ButKeepsForeignShortcut()
        {
            _installer.Install(Payload(), true, true);
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            var foreign = shell.CreateShortcut(_target.DesktopShortcut);
            foreign.TargetPath = @"C:\Windows\notepad.exe";
            foreign.Save();

            _installer.Unregister();

            Assert.Null(Value(Chrome, ""));
            Assert.Null(Value(Run, "Topilha"));
            Assert.Null(Value(Uninstall, "DisplayName"));
            Assert.False(File.Exists(_target.StartMenuShortcut));
            Assert.True(File.Exists(_target.DesktopShortcut));
        }
    }
}
