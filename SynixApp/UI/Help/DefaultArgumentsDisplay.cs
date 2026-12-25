// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Design;
using System.Runtime.InteropServices;

namespace Synix_Control_Panel.SynixApp.UI.Help
{
	public partial class DefaultArgumentsDisplay : Form
	{
		private const int WmNcLButtonDown = 0x00A1;
		private const int HtCaption = 0x0002;

		public DefaultArgumentsDisplay(string requiredArgs)
		{
			InitializeComponent();
			ThemeManager.Apply(this);
			txtArgs.Text = requiredArgs;
		}

		private void btnClose_Click(object? sender, EventArgs eventArgs)
		{
			Close();
		}

		private void TitleBar_MouseDown(object? sender, MouseEventArgs eventArgs)
		{
			if (eventArgs.Button != MouseButtons.Left)
				return;

			_ = ReleaseCapture();
			_ = SendMessage(Handle, WmNcLButtonDown, HtCaption, 0);
		}

		[DllImport("user32.dll")]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool ReleaseCapture();

		[DllImport("user32.dll")]
		private static extern IntPtr SendMessage(
			IntPtr windowHandle,
			int message,
			int wordParameter,
			int longParameter);
	}
}
