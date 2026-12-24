// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace Synix_Control_Panel.SynixApp.Design.Controls
{
	[ToolboxItem(true)]
	public class SynixButton : Button
	{
		private bool _hovered;
		private bool _pressed;

		[Category("Synix Design")]
		[DefaultValue(8)]
		public int BorderRadius { get; set; } = 8;

		[Category("Synix Design")]
		[DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
		public Color BorderColor { get; set; } = SettingsPalette.BorderHover;

		[Category("Synix Design")]
		[DefaultValue(1)]
		public int BorderSize { get; set; } = 1;

		[Category("Synix Design")]
		[DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
		public Color FillColor { get; set; } = SettingsPalette.Input;

		[Category("Synix Design")]
		[DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
		public Color FillColorSecondary { get; set; } = SettingsPalette.CardHover;

		public SynixButton()
		{
			SetStyle(
				ControlStyles.UserPaint |
				ControlStyles.AllPaintingInWmPaint |
				ControlStyles.OptimizedDoubleBuffer |
				ControlStyles.ResizeRedraw,
				true);

			FlatStyle = FlatStyle.Flat;
			FlatAppearance.BorderSize = 0;
			FlatAppearance.MouseOverBackColor = SettingsPalette.Input;
			FlatAppearance.MouseDownBackColor = SettingsPalette.Input;
			BackColor = SettingsPalette.Card;
			ForeColor = SettingsPalette.PrimaryText;
			Font = new Font("Segoe UI", 10F, FontStyle.Bold);
			Cursor = Cursors.Hand;
			Size = new Size(130, 42);
			TabStop = true;
			UseMnemonic = false;
		}

		protected override void OnMouseEnter(EventArgs eventArgs)
		{
			_hovered = true;
			Invalidate();
			base.OnMouseEnter(eventArgs);
		}

		protected override void OnMouseLeave(EventArgs eventArgs)
		{
			_hovered = false;
			_pressed = false;
			Invalidate();
			base.OnMouseLeave(eventArgs);
		}

		protected override void OnMouseDown(MouseEventArgs eventArgs)
		{
			_pressed = eventArgs.Button == MouseButtons.Left;
			Invalidate();
			base.OnMouseDown(eventArgs);
		}

		protected override void OnMouseUp(MouseEventArgs eventArgs)
		{
			_pressed = false;
			Invalidate();
			base.OnMouseUp(eventArgs);
		}

		protected override void OnEnabledChanged(EventArgs eventArgs)
		{
			base.OnEnabledChanged(eventArgs);
			Invalidate();
		}

		protected override void OnGotFocus(EventArgs eventArgs) { base.OnGotFocus(eventArgs); Invalidate(); }
		protected override void OnLostFocus(EventArgs eventArgs) { base.OnLostFocus(eventArgs); Invalidate(); }

		protected override void OnPaintBackground(PaintEventArgs eventArgs)
		{
			eventArgs.Graphics.Clear(Parent?.BackColor ?? BackColor);
		}

		protected override void OnPaint(PaintEventArgs eventArgs)
		{
			OnPaintBackground(eventArgs);
			Graphics graphics = eventArgs.Graphics;
			graphics.SmoothingMode = SmoothingMode.AntiAlias;
			graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

			Rectangle bounds = new(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
			int radius = Math.Max(0, Math.Min(BorderRadius, Math.Min(bounds.Width, bounds.Height) / 2));
			Color fillColor;
			Color borderColor;
			Color textColor;

			if (!Enabled)
			{
				fillColor = SettingsPalette.DisabledSurface;
				borderColor = SettingsPalette.Border;
				textColor = SettingsPalette.MutedText;
			}
			else
			{
				fillColor = _pressed
					? ControlPaint.Dark(FillColor, 0.12F)
					: _hovered
						? FillColorSecondary
						: FillColor;
				borderColor = _hovered
					? ControlPaint.Light(BorderColor, 0.12F)
					: BorderColor;
				textColor = ForeColor;
			}

			using GraphicsPath path = RoundedGeometry.CreateThemed(bounds, radius);
			using SolidBrush fillBrush = new(fillColor);
			graphics.FillPath(fillBrush, path);

			if (BorderSize > 0)
			{
				using Pen borderPen = new(borderColor, BorderSize);
				graphics.DrawPath(borderPen, path);
			}

			Rectangle contentBounds = new(
				Padding.Left,
				Padding.Top,
				Math.Max(0, Width - Padding.Horizontal),
				Math.Max(0, Height - Padding.Vertical));

			TextFormatFlags textFlags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
				TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix |
				(RightToLeft == RightToLeft.Yes ? TextFormatFlags.RightToLeft : 0);
			if (Image != null)
			{
				// Keep the icon and caption centered as one unit when Windows scales the title bar.
				textFlags |= TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
				int iconSize = Math.Min(Image.Width, contentBounds.Height * 3 / 5);
				int gap = string.IsNullOrEmpty(Text) ? 0 : iconSize / 3;
				int labelWidth = TextRenderer.MeasureText(graphics, Text, Font, Size.Empty,
					TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
				int inset = Math.Max(0, (contentBounds.Width - iconSize - gap - labelWidth) / 2);
				contentBounds.Inflate(-inset, 0);
				bool rtl = RightToLeft == RightToLeft.Yes;
				int iconX = rtl ? contentBounds.Right - iconSize : contentBounds.Left;
				int iconY = contentBounds.Top + (contentBounds.Height - iconSize) / 2;
				graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
				graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
				graphics.DrawImage(Image, new Rectangle(iconX, iconY, iconSize, iconSize));
				if (!rtl) contentBounds.X += iconSize + gap;
				contentBounds.Width = Math.Max(0, contentBounds.Width - iconSize - gap);
			}
			else
				textFlags |= TextFormatFlags.WordBreak;

			TextRenderer.DrawText(
				graphics,
				Text,
				Font,
				contentBounds,
				textColor,
				textFlags);
			if (Focused && ShowFocusCues && Enabled)
				ControlPaint.DrawFocusRectangle(graphics, Rectangle.Inflate(ClientRectangle, -5, -5), textColor, fillColor);
		}
	}
}
