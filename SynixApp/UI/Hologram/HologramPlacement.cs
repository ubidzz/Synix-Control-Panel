// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using W = System.Windows;

namespace Synix_Control_Panel.SynixApp.UI.Hologram;

internal sealed record HologramPlacement(W.Rect Bounds, W.Point SceneOffset, W.Rect Card, string Side)
{
    // All calculations here use physical pixels. Window content uses DIPs.
    internal static HologramPlacement Calculate(W.Point anchor, W.Rect work, double scale, bool details)
    {
        scale = Math.Clamp(scale, .75, 4);
        const double compactWidth = 312, compactHeight = 398, cardWidth = 304, gap = 20;
        double width = compactWidth * scale, height = compactHeight * scale;
        double left = Math.Clamp(anchor.X, work.Left, Math.Max(work.Left, work.Right - width));
        double top = Math.Clamp(anchor.Y, work.Top, Math.Max(work.Top, work.Bottom - height));
        W.Point scene = new(0, 0);
        W.Rect card = W.Rect.Empty;
        string side = "none";
        if (details)
        {
            double extra = (cardWidth + gap) * scale;
            if (left + width + extra <= work.Right)
            { side = "right"; card = new(compactWidth + gap, 36, cardWidth, 352); width += extra; }
            else if (left - extra >= work.Left)
            { side = "left"; left -= extra; scene = new(cardWidth + gap, 0); card = new(0, 36, cardWidth, 352); width += extra; }
            else
            {
                side = "below";
                double availableBelow = (work.Bottom - top - height) / scale - 16;
                double cardHeight = Math.Min(352, Math.Max(100,
                    availableBelow >= 140 ? availableBelow : (work.Height - height) / scale - 16));
                card = new(4, compactHeight + 12, compactWidth - 8, cardHeight);
                height += (cardHeight + 16) * scale;
                top = Math.Clamp(top, work.Top, Math.Max(work.Top, work.Bottom - height));
            }
        }
        return new(new(left, top, Math.Min(width, work.Width), Math.Min(height, work.Height)), scene, card, side);
    }
}
