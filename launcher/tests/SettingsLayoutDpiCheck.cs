using System;
using System.Drawing;
using System.Windows.Forms;
using DaruLauncher;

static class LayoutDpiCheck
{
    static int Scale(float dpi, int value) { return (int)Math.Round(dpi * value); }
    static void ResizeRows(FlowLayoutPanel host, float dpi) {
        int w = Math.Max(Scale(dpi, 460), host.ClientSize.Width - Scale(dpi, 18));
        host.SuspendLayout();
        foreach (Control c in host.Controls) if (c.Width != w) c.Width = w;
        host.ResumeLayout(false);
    }
    static string Snapshot(float dpi, int width, bool suspend)
    {
        using (var parent = new Panel { Size = new Size(Scale(dpi, width), Scale(dpi, 440)) })
        using (var host = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(0, 0, Scale(dpi, 6), Scale(dpi, 8)) })
        {
            parent.Controls.Add(host);
            host.Resize += (s, e) => {
                int w = Math.Max(Scale(dpi, 460), host.ClientSize.Width - Scale(dpi, 18));
                host.SuspendLayout();
                foreach (Control c in host.Controls) if (c.Width != w) c.Width = w;
                host.ResumeLayout(false);
            };
            var handle = host.Handle;
            if (suspend) host.SuspendLayout();
            try {
                foreach (var def in SettingsCatalog.MainGraphicsDefs) {
                    var row = new SettingRowPanel(def.Key, def.Category, def.Label, def.About, dpi) { Width = Scale(dpi, 680) };
                    Control ctrl = def.Choices.Length <= 5 && string.Join("", def.Choices).Length <= 34
                        ? (Control)new SegmentedControl(def.Choices, dpi) : new ModernDropdown(def.Choices, dpi, 165);
                    row.AttachControl(ctrl);
                    host.Controls.Add(row);
                }
            } finally { if (suspend) host.ResumeLayout(true); }
            host.PerformLayout();
            ResizeRows(host, dpi);
            host.PerformLayout();
            string before = Bounds(host);
            parent.Width += Scale(dpi, 37);
            host.PerformLayout();
            ResizeRows(host, dpi);
            host.PerformLayout();
            return before + "|resize|" + Bounds(host);
        }
    }
    static string Bounds(FlowLayoutPanel host) {
        var b = new System.Text.StringBuilder();
        b.Append(host.DisplayRectangle).Append(host.VerticalScroll.Maximum).Append(host.HorizontalScroll.Maximum);
        foreach (Control row in host.Controls) {
            b.Append(row.Bounds);
            foreach (Control child in row.Controls) b.Append(child.Bounds);
        }
        return b.ToString();
    }
    [STAThread] static void Main() {
        Application.EnableVisualStyles();
        foreach (float dpi in new float[] { 1, 1.5f, 2 })
            foreach (int width in new int[] { 480, 700 }) {
                string original = Snapshot(dpi, width, false), batched = Snapshot(dpi, width, true);
                if (original != batched) {
                    throw new Exception("Bounds mismatch at scale=" + dpi + " width=" + width);
                } else Console.WriteLine("scale=" + dpi + " width=" + width + " bounds and scroll match");
            }
    }
}
