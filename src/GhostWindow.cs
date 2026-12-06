using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

sealed class GhostWindow : Form {
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    const string Hint = "Tab";
    const string Mark = "✦";
    static readonly Color Accent = Color.FromArgb(16, 163, 127);
    string text = "";
    string family = "";
    float pixels;
    int band;
    Color paper = Color.White;
    Font textFont, hintFont;
    Rectangle placed;

    public GhostWindow() {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        MinimumSize = new Size(1, 1);
        TopMost = true;
        DoubleBuffered = true;
    }

    public bool Painted { get; private set; }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams {
        get {
            var parameters = base.CreateParams;
            parameters.ExStyle |= 0x00080000 | 0x00000020 | 0x08000000 | 0x00000080 | 0x00000008;
            return parameters;
        }
    }

    protected override void OnHandleCreated(EventArgs args) {
        base.OnHandleCreated(args);
        SetLayeredWindowAttributes(Handle, 0, 255, 2);
    }

    protected override void WndProc(ref Message message) {
        if (message.Msg == 0x84) { message.Result = new IntPtr(-1); return; }
        if (message.Msg == 0x21) { message.Result = new IntPtr(3); return; }
        base.WndProc(ref message);
    }

    public void Present(Rectangle bounds, int lineHeight, string draft, Color background, string fontFamily, float fontPixels, bool resample) {
        bool bandChanged = lineHeight != band;
        band = lineHeight;
        bool fontChanged = fontFamily != family || Math.Abs(fontPixels - pixels) > 0.1;
        if (fontChanged) {
            if (textFont != null) textFont.Dispose();
            if (hintFont != null) hintFont.Dispose();
            family = fontFamily;
            pixels = fontPixels;
            textFont = new Font(family, pixels, FontStyle.Regular, GraphicsUnit.Pixel);
            hintFont = new Font(family, Math.Max(8f, pixels * 0.78f), FontStyle.Regular, GraphicsUnit.Pixel);
        }
        bool changed = fontChanged || bandChanged || draft != text || (resample && background != paper) || bounds != placed;
        text = draft;
        if (resample) paper = background;
        if (!Painted) Show();
        if (bounds != placed || !Painted) {
            SetWindowPos(Handle, new IntPtr(-1), bounds.X, bounds.Y, bounds.Width, bounds.Height, 0x0010 | 0x0040);
            placed = bounds;
        }
        Painted = true;
        if (changed) Invalidate();
    }

    public void Conceal() {
        if (!Painted) return;
        Hide();
        Painted = false;
        placed = Rectangle.Empty;
    }

    static bool Dark(Color color) { return color.R * 0.299 + color.G * 0.587 + color.B * 0.114 < 128; }

    const TextFormatFlags MeasureFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

    public static int MeasureContent(string draft, string fontFamily, float fontPixels) {
        using (var font = new Font(fontFamily, fontPixels, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var hint = new Font(fontFamily, Math.Max(8f, fontPixels * 0.78f), FontStyle.Regular, GraphicsUnit.Pixel)) {
            int mark = TextRenderer.MeasureText(Mark, font, Size.Empty, MeasureFlags).Width;
            int left = mark + Math.Max(4, (int)(fontPixels * 0.35f));
            int chip = TextRenderer.MeasureText(Hint, hint, Size.Empty, MeasureFlags).Width + Math.Max(4, (int)(fontPixels * 0.4f)) * 2;
            int gap = Math.Max(6, (int)(fontPixels * 0.5f));
            int body = TextRenderer.MeasureText(draft ?? "", font, Size.Empty, MeasureFlags).Width;
            return left + body + gap + chip + 2;
        }
    }

    public static int MeasurePlain(string value, string fontFamily, float fontPixels) {
        if (String.IsNullOrEmpty(value)) return 0;
        using (var font = new Font(fontFamily, fontPixels, FontStyle.Regular, GraphicsUnit.Pixel))
            return TextRenderer.MeasureText(value, font, Size.Empty, MeasureFlags).Width;
    }

    static Color Mix(Color top, Color bottom, double amount) {
        return Color.FromArgb((int)(top.R * amount + bottom.R * (1 - amount)), (int)(top.G * amount + bottom.G * (1 - amount)), (int)(top.B * amount + bottom.B * (1 - amount)));
    }

    protected override void OnPaint(PaintEventArgs args) {
        var graphics = args.Graphics;
        graphics.Clear(paper);
        if (textFont == null || String.IsNullOrEmpty(text)) return;
        int line = Math.Max(8, Math.Min(band > 0 ? band : ClientSize.Height, ClientSize.Height));
        bool dark = Dark(paper);
        var ink = dark ? Color.FromArgb(168, 168, 168) : Color.FromArgb(98, 98, 98);
        var accentInk = dark ? Mix(Accent, Color.White, 0.75) : Accent;
        var chipFill = Mix(Accent, paper, dark ? 0.22 : 0.12);
        var chipLine = Mix(Accent, paper, dark ? 0.55 : 0.4);
        const TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter;
        var markSize = TextRenderer.MeasureText(graphics, Mark, textFont, Size.Empty, flags);
        TextRenderer.DrawText(graphics, Mark, textFont, new Rectangle(0, 0, markSize.Width, line), accentInk, paper, flags);
        int left = markSize.Width + Math.Max(4, (int)(pixels * 0.35f));
        var hintSize = TextRenderer.MeasureText(graphics, Hint, hintFont, Size.Empty, flags);
        int padding = Math.Max(4, (int)(pixels * 0.4f));
        int chipWidth = hintSize.Width + padding * 2;
        int gap = Math.Max(6, (int)(pixels * 0.5f));
        int available = Math.Max(10, ClientSize.Width - left - chipWidth - gap - 2);
        var textSize = TextRenderer.MeasureText(graphics, text, textFont, Size.Empty, flags);
        int textWidth = Math.Min(available, textSize.Width);
        TextRenderer.DrawText(graphics, text, textFont, new Rectangle(left, 0, textWidth, line), ink, paper, flags | TextFormatFlags.EndEllipsis);
        int chipHeight = Math.Max(8, line - 2);
        var chip = new Rectangle(left + textWidth + gap, (line - chipHeight) / 2, chipWidth, chipHeight);
        if (chip.Right > ClientSize.Width) return;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = new GraphicsPath()) {
            int radius = Math.Max(2, chipHeight / 3);
            path.AddArc(chip.X, chip.Y, radius * 2, radius * 2, 180, 90);
            path.AddArc(chip.Right - radius * 2 - 1, chip.Y, radius * 2, radius * 2, 270, 90);
            path.AddArc(chip.Right - radius * 2 - 1, chip.Bottom - radius * 2 - 1, radius * 2, radius * 2, 0, 90);
            path.AddArc(chip.X, chip.Bottom - radius * 2 - 1, radius * 2, radius * 2, 90, 90);
            path.CloseFigure();
            using (var brush = new SolidBrush(chipFill)) graphics.FillPath(brush, path);
            using (var pen = new Pen(chipLine)) graphics.DrawPath(pen, path);
        }
        TextRenderer.DrawText(graphics, Hint, hintFont, chip, accentInk, chipFill, flags | TextFormatFlags.HorizontalCenter);
    }
}
