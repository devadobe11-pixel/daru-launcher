using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using DaruLauncher;

static class LayoutBenchmark
{
    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        Rectangle[] expectedBounds = null;
        for (int sample = 0; sample < 9; sample++)
            for (int order = 0; order < 2; order++)
            {
                bool suspend = (sample + order) % 2 == 1;
                using (var parent = new Panel())
                using (var host = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(0, 0, 6, 8) })
                {
                    parent.Size = new Size(700, 440);
                    parent.Controls.Add(host);
                    int layouts = 0;
                    host.Layout += (s, e) => layouts++;
                    var sw = Stopwatch.StartNew();
                    if (suspend) host.SuspendLayout();
                    foreach (var def in SettingsCatalog.MainGraphicsDefs)
                    {
                        var row = new SettingRowPanel(def.Key, def.Category, def.Label, def.About, 1) { Width = 680 };
                        Control control = def.Choices.Length <= 5 && string.Join("", def.Choices).Length <= 34
                            ? (Control)new SegmentedControl(def.Choices, 1)
                            : new ModernDropdown(def.Choices, 1, 165);
                        row.AttachControl(control);
                        host.Controls.Add(row);
                    }
                    if (suspend) host.ResumeLayout(true);
                    sw.Stop();
                    var bounds = new Rectangle[host.Controls.Count];
                    for (int i = 0; i < bounds.Length; i++)
                    {
                        bounds[i] = host.Controls[i].Bounds;
                        if (expectedBounds != null && (bounds.Length != expectedBounds.Length || bounds[i] != expectedBounds[i]))
                            throw new Exception("Layout differs at row " + i);
                    }
                    if (expectedBounds == null) expectedBounds = bounds;
                    if (suspend && layouts > 2) throw new Exception("Unexpected layout count: " + layouts);
                    Console.WriteLine("sample=" + sample + " mode=" + (suspend ? "suspended" : "original") + " rows=" + host.Controls.Count + " layouts=" + layouts + " elapsed_ms=" + sw.Elapsed.TotalMilliseconds.ToString("F3", System.Globalization.CultureInfo.InvariantCulture));
                }
            }
    }
}
