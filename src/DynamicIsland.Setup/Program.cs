using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace DynamicIsland.Setup
{
    internal static class Program
    {
        private const string Title = "Dynamic Island";

        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            var target = InstallTarget.CurrentUser;
            var installer = new Installer(target, () => RunningPrograms.Stop(target));
            if (Assembly.GetExecutingAssembly().GetManifestResourceInfo("payload.zip") is not null)
            {
                Application.Run(new SetupForm(installer, target));
            }
            else
            {
                Uninstall(installer, target);
            }
        }

        public static Stream OpenPayload() => Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip");

        private static void Uninstall(Installer installer, InstallTarget target)
        {
            // Rodando fora da pasta instalada, apagar a pasta não faria sentido.
            if (!string.Equals(Application.ExecutablePath, target.Uninstaller, StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(
                    "Este é o desinstalador da Dynamic Island. Use-o por Configurações > Aplicativos.",
                    Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var answer = MessageBox.Show(
                "Remover a Dynamic Island deste usuário?\n\nSuas configurações serão mantidas, caso queira instalar de novo.",
                Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes)
            {
                return;
            }

            try
            {
                installer.Unregister();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Não foi possível remover.\n\n{ex.Message}", Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            NativeMethods.AnnounceEnvironmentChange();
            MessageBox.Show(
                "Dynamic Island removida. Remova também a extensão na página de extensões do navegador.",
                Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
            DeleteAfterExit(target.ProgramFolder);
        }

        // Um programa não consegue apagar o próprio arquivo; o cmd espera este fechar e apaga a pasta.
        private static void DeleteAfterExit(string folder) => Process.Start(new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
            Arguments = $"/d /c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"{folder}\"",
            // O cmd procura o ping primeiro na pasta atual; na do sistema, ninguém deixa um falso.
            WorkingDirectory = Environment.SystemDirectory,
            CreateNoWindow = true,
            UseShellExecute = false,
        });
    }
}
