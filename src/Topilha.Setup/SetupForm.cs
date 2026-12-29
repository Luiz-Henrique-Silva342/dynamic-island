using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Topilha.Setup
{
    internal sealed class SetupForm : Form
    {
        private const string ExtensionIntro =
            "Para ver WhatsApp, Gmail e downloads, o navegador precisa da extensão. Se você já a usa, não precisa fazer nada.\n\n";

        private const string RenamedExtensionIntro =
            "A Dynamic Island agora se chama Topilha e mudou de pasta. Se você usa a extensão do navegador, "
            + "remova a antiga e carregue a nova uma vez.\n\n";

        private const string ExtensionSteps =
            "1. Abra chrome://extensions ou edge://extensions e ligue o Modo do desenvolvedor.\n"
            + "2. Clique em Carregar sem compactação e escolha a pasta da extensão.";

        private readonly Installer _installer;
        private readonly InstallTarget _target;
        private readonly Label _title = new() { AutoSize = true, Font = new Font("Segoe UI Semibold", 16) };
        private readonly Label _text = new() { AutoSize = true, MaximumSize = new Size(420, 0), Margin = new Padding(3, 8, 3, 12) };
        private readonly CheckBox _desktop = new() { AutoSize = true, Text = "Atalho na área de trabalho" };
        private readonly CheckBox _autostart = new() { AutoSize = true, Text = "Iniciar com o Windows" };
        private readonly ProgressBar _progress = new() { Width = 420, Style = ProgressBarStyle.Marquee, Visible = false };
        private readonly Button _action = new() { AutoSize = true, MinimumSize = new Size(110, 32) };
        private readonly Button _close = new() { AutoSize = true, MinimumSize = new Size(110, 32), Text = "Cancelar" };
        private readonly bool _isRename;
        private bool _isWorking;

        public SetupForm(Installer installer, InstallTarget target)
        {
            _installer = installer;
            _target = target;
            _isRename = installer.HasPreviousName;

            Text = "Instalador da Topilha";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Font = new Font("Segoe UI", 10);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(20);

            var isUpdate = installer.IsInstalled;
            _title.Text = _isRename ? "Atualizar para a Topilha" : isUpdate ? "Atualizar a Topilha" : "Instalar a Topilha";
            _text.Text = $"Só para o seu usuário, em {target.ProgramFolder}.\n\nSe a ilha estiver aberta, ela será fechada.";
            _desktop.Checked = !isUpdate || installer.HasDesktopShortcut;
            _autostart.Checked = !isUpdate || installer.StartsWithWindows;
            _action.Text = isUpdate ? "Atualizar" : "Instalar";
            _action.Click += OnInstallClicked;
            _close.Click += (_, _) => Close();
            AcceptButton = _action;
            CancelButton = _close;

            var buttons = new FlowLayoutPanel
            {
                AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, Margin = new Padding(0, 16, 0, 0),
            };
            buttons.Controls.AddRange([_action, _close]);
            var layout = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Dock = DockStyle.Fill };
            layout.Controls.AddRange([_title, _text, _desktop, _autostart, _progress, buttons]);
            Controls.Add(layout);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Fechar no meio deixaria a instalação pela metade.
            e.Cancel = _isWorking;
            base.OnFormClosing(e);
        }

        private async void OnInstallClicked(object sender, EventArgs e)
        {
            var (desktop, autostart) = (_desktop.Checked, _autostart.Checked);
            SetWorking(true);
            try
            {
                await Task.Run(() =>
                {
                    using var payload = Program.OpenPayload();
                    _installer.Install(payload, desktop, autostart);
                    NativeMethods.AnnounceEnvironmentChange();
                });
                SetWorking(false);
                ShowFinished();
            }
            catch (Exception ex)
            {
                SetWorking(false);
                MessageBox.Show(
                    this, $"Não foi possível instalar.\n\n{ex.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void SetWorking(bool isWorking)
        {
            _isWorking = isWorking;
            _progress.Visible = isWorking;
            _action.Enabled = _close.Enabled = _desktop.Enabled = _autostart.Enabled = !isWorking;
        }

        private void ShowFinished()
        {
            _title.Text = "Tudo pronto";
            _text.Text = (_isRename ? RenamedExtensionIntro : ExtensionIntro) + ExtensionSteps;
            _desktop.Visible = _autostart.Visible = false;
            _action.Text = "Abrir pasta da extensão";
            _action.Click -= OnInstallClicked;
            _action.Click += (_, _) => Open(_target.ExtensionFolder);
            _close.Text = "Concluir";
            Open(_target.AppProgram);
        }

        private static void Open(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
    }
}
