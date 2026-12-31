// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Design;
using Synix_Control_Panel.SynixApp.UI.Hologram;

namespace Synix_Control_Panel.SynixApp.UI.Dashboard;

public partial class MainGUI
{
    private IHologramWindow? _hologram;
    private ServerPanelCommands? _panelCommands;
    private Button? _hologramButton;
    private FormWindowState _fullPanelState;
    private bool _disposingHologram;

    private ServerPanelCommands PanelCommands => _panelCommands ??= new(
        () => serverList.ToArray(), () => ApplicationUiService.DialogOwner, () => !isInitializing);

    private void RefreshHologramMode()
    {
        if (!HologramPluginLoader.IsInstalled)
        {
            if (_hologramButton == null) return;
            LocalizationManager.LanguageChanged -= LocalizeHologramButton;
            toolTip1.SetToolTip(_hologramButton, null);
            _hologramButton.Dispose();
            _hologramButton = null;
            return;
        }
        if (_hologramButton != null) return;
        _hologramButton = new Button
        {
            Name = "btnHologram", Text = "◇", Size = btnHelp.Size,
            Location = new Point(btnHelp.Left - btnHelp.Width - 6, btnHelp.Top),
            Anchor = AnchorStyles.Top | AnchorStyles.Right, TabIndex = btnHelp.TabIndex,
            FlatStyle = FlatStyle.Flat, TabStop = true,
            Font = new Font("Segoe UI Symbol", 16), Cursor = Cursors.Hand
        };
        _hologramButton.FlatAppearance.BorderSize = 0;
        _hologramButton.Click += (_, _) => ShowHologram();
        titleBar.Controls.Add(_hologramButton);
        ThemeManager.Apply(_hologramButton);
        LocalizeHologramButton(this, EventArgs.Empty);
        LocalizationManager.LanguageChanged += LocalizeHologramButton;
    }

    private void LocalizeHologramButton(object? sender, EventArgs e)
    {
        if (_hologramButton == null) return;
        _hologramButton.AccessibleName = HologramText.Get("Title");
        _hologramButton.AccessibleDescription = HologramText.Get("SettingsDescription");
        toolTip1.SetToolTip(_hologramButton, HologramText.Get("Title") + " (Ctrl+Shift+H)");
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (_firewallButton != null && keyData == (Keys.Control | Keys.Shift | Keys.F)) { ShowFirewall(); return true; }
        if (_hologramButton != null && keyData == (Keys.Control | Keys.Shift | Keys.H)) { ShowHologram(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void ShowHologram()
    {
        if (_firewallSession?.Active == true) return;
        if (_hologram != null) { _hologram.Activate(); return; }
        try
        {
            _fullPanelState = WindowState;
            IHologramWindow window = HologramPluginLoader.Instance.Create(PanelCommands, HologramPreferences.Instance);
            _hologram = window;
            window.ContentRendered += (_, _) =>
            {
                if (_hologram != window || IsDisposed) return;
                ApplicationUiService.SetCompactDialogOwner(new CompactWindowOwner(window.Handle));
                Hide();
            };
            window.RestoreRequested += (_, _) => window.Close();
            window.SettingsRequested += (_, _) =>
            {
                window.Close();
                if (!IsDisposed) BeginInvoke(new Action(() => btnSettings_Click(this, EventArgs.Empty)));
            };
            window.Closed += (_, _) =>
            {
                if (_hologram != window) return;
                _hologram = null;
                ApplicationUiService.SetCompactDialogOwner(null);
                if (_disposingHologram || IsDisposed || Disposing) return;
                Show();
                WindowState = _fullPanelState == FormWindowState.Minimized ? FormWindowState.Normal : _fullPanelState;
                Activate();
            };
            // The compact window is deliberately not owned by the form that it hides.
            window.ShowModeless();
        }
        catch (Exception exception)
        {
            _hologram?.Close();
            _hologram = null;
            ApplicationUiService.SetCompactDialogOwner(null);
            Show();
            ApplicationLogService.WriteSuppressedException(exception);
            LocalizedMessageBox.Show(this, HologramText.Get("OpenFailed"), HologramText.Get("Title"), MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task RunPanelActionAsync(ServerPanelAction action)
    {
        GameServer? server = GetSelectedServer();
        if (server == null || isInitializing) return;
        ServerPanelResult result = await PanelCommands.ExecuteAsync(ServerActivityHistory.ServerKey(server), action);
        if (!result.Succeeded && !result.Cancelled)
        {
            AppendLog(result.Message, Color.OrangeRed);
            if (action == ServerPanelAction.Backup)
                LocalizedMessageBox.Show(ApplicationUiService.DialogOwner, result.Message,
                    LocalizationManager.Get("Backup.Notification.Failed.Title"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void DisposeHologramMode()
    {
        _disposingHologram = true;
        LocalizationManager.LanguageChanged -= LocalizeHologramButton;
        _hologram?.Close();
        _hologram = null;
        ApplicationUiService.SetCompactDialogOwner(null);
    }

    private sealed class CompactWindowOwner(IntPtr handle) : System.Windows.Forms.IWin32Window
    {
        public IntPtr Handle { get; } = handle;
    }
}
