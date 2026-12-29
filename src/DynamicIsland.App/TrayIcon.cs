using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DynamicIsland.App;

internal sealed record TrayCommands
{
    public required Action OpenSettings { get; init; }
    public required Action ToggleExpanded { get; init; }
    public required Action<bool> SetHidden { get; init; }
    public required Action<bool> SetSilentMode { get; init; }
    public required Action ResetPosition { get; init; }
    public required Action ShowSample { get; init; }
    public required Action Exit { get; init; }
}

/// <summary>Ícone na bandeja: o caminho para controlar a ilha mesmo quando ela está oculta.</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly Icon _icon;
    private readonly ToolStripMenuItem _silent;

    public TrayIcon(TrayCommands commands)
    {
        _silent = new ToolStripMenuItem("Modo silencioso") { CheckOnClick = true };
        _silent.Click += (_, _) => commands.SetSilentMode(_silent.Checked);
        var hide = new ToolStripMenuItem("Ocultar ilha") { CheckOnClick = true };
        hide.CheckedChanged += (_, _) => commands.SetHidden(hide.Checked);

        var menu = new ContextMenuStrip();
        menu.Items.Add("Abrir ou recolher", null, (_, _) => commands.ToggleExpanded());
        menu.Items.Add("Voltar ao centro da tela", null, (_, _) => commands.ResetPosition());
        menu.Items.Add("Mostrar aviso de teste", null, (_, _) => commands.ShowSample());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_silent);
        menu.Items.Add(hide);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Configurações...", null, (_, _) => commands.OpenSettings());
        menu.Items.Add("Sair", null, (_, _) => commands.Exit());

        _icon = CreateIcon();
        _notifyIcon = new NotifyIcon
        {
            Icon = _icon,
            Text = "Dynamic Island",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _notifyIcon.DoubleClick += (_, _) => commands.ToggleExpanded();
    }

    public void ShowSilentMode(bool isSilent) => _silent.Checked = isSilent;

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.ContextMenuStrip?.Dispose();
        _notifyIcon.Dispose();
        _icon.Dispose();
    }

    private static Icon CreateIcon()
    {
        using var bitmap = new Bitmap(32, 32);
        using (var graphics = Graphics.FromImage(bitmap))
        using (var pill = new GraphicsPath())
        using (var outline = new Pen(Color.White, 2))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            pill.AddArc(2, 9, 14, 14, 90, 180);
            pill.AddArc(16, 9, 14, 14, 270, 180);
            pill.CloseFigure();
            graphics.FillPath(Brushes.Black, pill);
            graphics.DrawPath(outline, pill);
        }

        var handle = bitmap.GetHicon();
        try
        {
            // O clone é dono da própria cópia, então o handle original pode ser liberado.
            using var borrowed = Icon.FromHandle(handle);
            return (Icon)borrowed.Clone();
        }
        finally
        {
            NativeMethods.DestroyIcon(handle);
        }
    }
}
