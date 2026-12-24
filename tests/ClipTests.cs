using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using LumaDock;

internal static class ClipTests
{
    static int checks;
    static void Check(bool ok, string detail)
    {
        if (!ok) throw new Exception(detail);
        ++checks;
    }

    static ClipItem Text(string text, int second)
    {
        return new ClipItem { Kind = "text", Text = text, Time = new DateTime(2026, 1, 1).AddSeconds(second) };
    }

    static ClipItem Picture(Color color, int width = 47, int height = 19)
    {
        var b = new Bitmap(width, height);
        using (Graphics g = Graphics.FromImage(b)) g.Clear(color);
        return new ClipItem { Kind = "image", Image = b };
    }

    [STAThread]
    public static void Main(string[] args)
    {
        using (var history = new ClipStore(null))
        {
            int changes = 0;
            history.Changed += delegate { ++changes; };
            Check(!history.Enabled && !history.Add(Text("before", 0)), "disabled at startup");
            history.Enabled = true;
            Check(history.Items.Count == 0 && changes == 1, "starts empty");
            Check(!history.Add(Text(null, 0)) && !history.Add(Text("", 0)), "empty");
            Check(!history.Add(Text("A\0B", 0)), "embedded NUL");
            Check(!history.Add(Text(new string('x', 262145), 0)), "bounded text");
            Check(history.Add(Text(new string('x', 262144), 0)), "text at limit");
            history.Clear();
            var first = Text("Привет\r\nмир 🎵", 1);
            var second = Text(" x ", 2);
            Check(history.Add(first) && history.Add(second) && history.Items[0] == second, "newest first");
            Check(history.TogglePin(first) && history.Items[0] == first, "pins rise");
            var newer = Text(first.Text, 4);
            Check(history.Add(newer) && history.Items.Count == 2 && newer.Pinned, "dedup preserves pins");
            Check(!history.TogglePin(first), "expired references cannot edit");
            Check(history.Add(Text("x", 3)) && history.Items[2] == second, "preserve spaces");
            history.Enabled = false;
            Check(!history.Add(Text("paused", 5)) && history.Items.Count == 3, "pause retains entries");
            history.Enabled = true;
            for (int i = 0; i < 50; i++) history.Add(Text("t" + i, 20 + i));
            Check(history.Items.Count == 30 && history.Items[0] == newer &&
                  history.Items[1].Text == "t49" && history.Items[29].Text == "t21", "bounded, pins preserved");
            for (int i = 1; i < 10; ++i) Check(history.TogglePin(history.Items[i]), "pin");
            Check(!history.TogglePin(history.Items[10]), "pin quota");
            Check(history.TogglePin(newer) && history.Items[29] == newer, "unpin by copy time");
            history.Remove(newer);
            Check(history.Items.Count == 29 && !history.Items.Contains(newer), "remove");
            history.Clear();
            Check(history.Items.Count == 0, "clear pins");
            var files = new ClipItem { Kind = "files", Files = new [] { @"C:\Проект\a.txt", @"D:\b.png" } };
            Check(history.Add(files) && files.Text == String.Join("\r\n", files.Files), "file paths");
            Check(history.Add(Text(files.Text, 1)) && history.Items.Count == 2, "format-aware identity");
            Check(!history.Add(new ClipItem { Kind = "files", Files = new string[257] }), "file quota");
            Check(!history.Add(new ClipItem { Kind = "files", Files = new [] { "a\0b" } }), "invalid file");
            history.Clear();
            var image = Picture(Color.Red);
            Check(history.Add(image) && image.Text == "47 × 19", "picture metadata");
            Check(image.Thumb.Size == image.Image.Size, "small thumbnail does not upscale");
            Check(history.Add(Picture(Color.Red)) && image.Image == null && image.Thumb == null &&
                  history.Items.Count == 1, "image dedup");
            var blue = Picture(Color.Blue);
            Check(history.Add(blue) && history.Items.Count == 2, "same-size different pixels");
            history.Remove(blue);
            Check(blue.Image == null && blue.Thumb == null, "remove releases bitmap");
            var remaining = history.Items[0];
            history.Clear();
            Check(remaining.Image == null && remaining.Thumb == null, "clear releases bitmap");

            var wide = Picture(Color.Red, 1920, 1080);
            var tall = Picture(Color.Green, 720, 1280);
            var thin = Picture(Color.Black, 1, 2000);
            Check(history.Add(wide) && wide.Thumb.Size == new Size(128, 72) &&
                  wide.Image.Size == new Size(1920, 1080), "wide preview preserves full resolution");
            Check(wide.Thumb.GetPixel(64, 36).R == 255, "preview contains pixels");
            Check(history.Add(tall) && tall.Thumb.Size == new Size(72, 128), "portrait preview");
            Check(history.Add(thin) && thin.Thumb.Size == new Size(1, 128), "narrow preview");
            var cached = tall.Thumb;
            Check(history.TogglePin(tall) && Object.ReferenceEquals(cached, tall.Thumb), "pin reuses preview");
            history.Clear();
            Check(wide.Image == null && wide.Thumb == null && tall.Image == null && tall.Thumb == null,
                  "clear releases separate thumbnails");

            var cutoff = new DateTime(2026, 1, 1, 0, 0, 10);
            var pinned = Text("keep", 1);
            history.Add(pinned);
            history.TogglePin(pinned);
            var stale = Picture(Color.Red, 512, 512);
            stale.Time = cutoff.AddTicks(-1);
            history.Add(stale);
            history.Add(Text("expire", 3));
            history.Add(Text("equal", 10));
            history.Add(Text("after", 15));
            history.Enabled = false;
            int before = changes;
            Check(history.Expire(cutoff) == 2 && history.Items.Count == 3 && changes == before + 1,
                  "expire while paused in one notification");
            Check(stale.Thumb == null && stale.Image == null, "expiration releases full image and preview");
            Check(history.Items[0] == pinned && history.Items[1].Text == "after" &&
                  history.Items[2].Text == "equal", "pinned and cutoff boundary preserved");
            Check(history.Expire(cutoff) == 0 && changes == before + 1, "idle expiration is silent");
            history.TogglePin(pinned);
            Check(history.Expire(cutoff) == 1, "unpin restores normal expiry");
            history.Enabled = true;
            history.Clear();
            var last = Picture(Color.Blue, 320, 180);
            history.Add(last);
            history.Dispose();
            history.Enabled = true;
            Check(history.Items.Count == 0 && last.Image == null && last.Thumb == null &&
                  !history.Enabled && history.Expire(DateTime.MaxValue) == 0, "disposal");
        }

        // Opt in only on a test desktop. This replaces the contents of its clipboard.
        if (Array.IndexOf(args, "--isolated-windows-clipboard") >= 0) NativeRoundTrip();
        Console.WriteLine("Clipboard: {0} checks passed.", checks);
    }

    sealed class Listener : Form
    {
        internal ClipStore History;
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x31d && History != null) History.OnUpdate();
            base.WndProc(ref m);
        }
    }

    static void Pump(int milliseconds)
    {
        var start = System.Diagnostics.Stopwatch.StartNew();
        do { Application.DoEvents(); Thread.Sleep(10); } while (start.ElapsedMilliseconds < milliseconds);
    }

    static void NativeRoundTrip()
    {
        if (Environment.OSVersion.Platform != PlatformID.Win32NT) throw new PlatformNotSupportedException();
        using (var host = new Listener())
        using (var history = new ClipStore(host))
        {
            host.History = history;
            host.Show();
            Clipboard.SetText("before");
            history.Enabled = true;
            Pump(300);
            Check(history.Items.Count == 0, "existing clipboard excluded");
            Clipboard.SetText("Тест 🎵");
            Pump(700);
            Check(history.Items.Count == 1 && history.Items[0].Text == "Тест 🎵", "native text read");
            var secret = new DataObject();
            secret.SetText("omit");
            secret.SetData("ExcludeClipboardContentFromMonitorProcessing", new System.IO.MemoryStream(new byte[4]));
            Clipboard.SetDataObject(secret, true);
            Pump(400);
            Check(history.Items.Count == 1, "private format ignored");
            Check(history.Copy(history.Items[0]) && Clipboard.GetText() == "Тест 🎵", "native text write");
            Pump(300);
            Check(history.Items.Count == 1, "no self-echo");
            using (var b = new Bitmap(640, 480)) Clipboard.SetImage(b);
            Pump(700);
            Check(history.Items.Count == 2 && history.Items[0].Kind == "image", "native picture read");
            Check(history.Items[0].Thumb.Size == new Size(128, 96), "native preview");
            Check(history.Copy(history.Items[0]) && Clipboard.ContainsImage(), "native picture write");
            using (var copied = Clipboard.GetImage())
                Check(copied.Size == new Size(640, 480), "native full-size image restored");
            var paths = new System.Collections.Specialized.StringCollection { @"C:\Тест.txt", @"C:\a.png" };
            Clipboard.SetFileDropList(paths);
            Pump(700);
            Check(history.Items.Count == 3 && history.Items[0].Files[0] == paths[0], "native file read");
            Check(history.Copy(history.Items[0]) && Clipboard.GetFileDropList()[1] == paths[1], "native file write");
            history.Enabled = false;
            Clipboard.SetText("paused");
            history.Enabled = true;
            Pump(300);
            Check(history.Items.Count == 3, "resume excludes previous items");
            Clipboard.Clear();
        }
    }
}
