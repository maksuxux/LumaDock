using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LumaDock
{
    internal sealed class ClipItem
    {
        public string Kind, Text;
        public string[] Files;
        public Bitmap Image, Thumb;
        public DateTime Time = DateTime.Now;
        public bool Pinned;
        internal string Digest;
        internal long PixelBytes { get { return Image == null ? 0 : (long)Image.Width * Image.Height * 4; } }
        internal void Release()
        {
            if (Thumb != null && !Object.ReferenceEquals(Thumb, Image)) Thumb.Dispose();
            Thumb = null;
            if (Image != null) { Image.Dispose(); Image = null; }
        }
    }

    // Only the UI thread touches Items. A slow clipboard owner (delayed rendering)
    // can block GetClipboardData, so reads and image hashing run on one worker.
    internal sealed class ClipStore : IDisposable
    {
        const int MaxItems = 30, MaxPins = 10, MaxChars = 256 * 1024, MaxFiles = 256;
        const long ImageLimit = 48L * 1024 * 1024, TotalImages = ImageLimit * 2;
        readonly Control owner;
        readonly Timer timer;
        IntPtr window;
        bool enabled, listening, disposed;
        uint sequence, retryFor;
        volatile uint discardedRender;
        int attempts;
        volatile int generation;
        Task<Snapshot> reading;
        public readonly List<ClipItem> Items = new List<ClipItem>();
        public event Action Changed;

        // A null owner creates a memory-only model for previews and tests.
        public ClipStore(Control owner)
        {
            if (owner == null || Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            this.owner = owner;
            timer = new Timer();
            timer.Tick += Tick;
            owner.HandleCreated += Attach;
            owner.HandleDestroyed += Detach;
        }

        public bool Enabled
        {
            get { return enabled; }
            set
            {
                if (disposed || enabled == value) return;
                enabled = value;
                if (value) Attach(null, EventArgs.Empty);
                else Detach(null, EventArgs.Empty);
                Notify();
            }
        }

        void Attach(object sender, EventArgs e)
        {
            if (!enabled || owner == null || !owner.IsHandleCreated || window != IntPtr.Zero) return;
            window = owner.Handle;
            listening = Native.AddClipboardFormatListener(window);
            // Never ingest the existing clipboard on launch or resume.
            sequence = Native.GetClipboardSequenceNumber();
            if (!listening) Schedule(600);
        }

        void Detach(object sender, EventArgs e)
        {
            CancelRead();
            if (listening) Native.RemoveClipboardFormatListener(window);
            listening = false;
            window = IntPtr.Zero;
        }

        void CancelRead()
        {
            ++generation;
            if (timer != null) timer.Stop();
            attempts = 0;
            if (reading == null) return;
            // Do not admit a pending result after a pause, clear or window teardown.
            reading.ContinueWith(delegate(Task<Snapshot> t) {
                if (t.Status == TaskStatus.RanToCompletion && t.Result.Item != null)
                    t.Result.Item.Release();
            }, TaskScheduler.Default);
            reading = null;
        }

        void Schedule(int milliseconds)
        {
            timer.Interval = milliseconds;
            timer.Start();
        }

        public void OnUpdate()
        {
            // Start the non-blocking read promptly. Further messages are coalesced
            // while a read is in flight, then the current sequence is checked again.
            if (reading == null) Poll();
        }

        void Tick(object sender, EventArgs e)
        {
            if (reading != null)
            {
                if (!reading.IsCompleted) return;
                Snapshot snapshot = reading.Result;
                reading = null;
                if (snapshot.Busy || (snapshot.Unavailable && attempts < 3))
                {
                    if (snapshot.Sequence == Native.GetClipboardSequenceNumber())
                    {
                        // Never acknowledge a copy solely because another window
                        // held the clipboard. Back off to one attempt per 1.5 s.
                        Schedule(24 << Math.Min(attempts, 6));
                        attempts = Math.Min(attempts + 1, 7);
                        return;
                    }
                    Poll();
                    return;
                }
                sequence = snapshot.Sequence;
                attempts = 0;
                if (snapshot.Item != null) Add(snapshot.Item);
            }
            Poll();
        }

        void Poll()
        {
            if (!enabled || window == IntPtr.Zero || reading != null) return;
            uint current = Native.GetClipboardSequenceNumber();
            if (current != 0 && current == discardedRender) sequence = current;
            if (current != sequence && current != 0)
            {
                if (current != retryFor) { retryFor = current; attempts = 0; }
                IntPtr handle = window;
                uint previous = sequence;
                int ticket = generation;
                reading = Task.Run(delegate { return Read(handle, previous, current, ticket); });
                Schedule(24);
            }
            else if (!listening) Schedule(600);
            else timer.Stop();
        }

        sealed class Snapshot
        {
            public uint Sequence;
            public bool Busy, Unavailable;
            public ClipItem Item;
        }

        Snapshot Read(IntPtr handle, uint previous, uint requested, int ticket)
        {
            Snapshot result = new Snapshot { Sequence = requested };
            try
            {
                if (ticket != generation) return result;
                if (!Native.OpenClipboard(IntPtr.Zero)) { result.Busy = true; return result; }
                try
                {
                    uint actual = Native.GetClipboardSequenceNumber();
                    result.Sequence = actual;
                    if (ticket != generation || actual == 0 || actual == previous || actual == discardedRender ||
                        Native.GetClipboardOwner() == handle) return result;
                    if (!Native.HistoryAllowed() || ticket != generation) return result;

                    uint format = Native.PreferredFormat();
                    if (format == 0) return result;
                    int start = Environment.TickCount;
                    IntPtr data = Native.GetClipboardData(format);
                    if (data == IntPtr.Zero)
                    {
                        // Retry a transient null handle, but not a hung provider.
                        result.Unavailable = unchecked(Environment.TickCount - start) < 500;
                    }
                    else if (format == Native.FileDrop) result.Item = Native.ReadFiles(data);
                    else if (format == Native.UnicodeText) result.Item = Native.ReadText(data);
                    else result.Item = Native.ReadBitmap(data);
                    // A delayed renderer may publish privacy flags with its payload.
                    if (result.Item != null && (ticket != generation || !Native.HistoryAllowed()))
                    {
                        result.Item.Release();
                        result.Item = null;
                    }
                    result.Sequence = Native.GetClipboardSequenceNumber();
                    // Delayed rendering can itself advance the sequence while a
                    // user clears history, even though no new copy was made.
                    if (ticket != generation && result.Sequence != actual) discardedRender = result.Sequence;
                }
                finally { Native.CloseClipboard(); }
                if (ticket == generation && result.Item != null && result.Item.Image != null)
                    PrepareImage(result.Item);
            }
            catch (Exception)
            {
                // Incompatible or transient clipboard formats are skipped. Never log the contents.
                if (result.Item != null) result.Item.Release();
                result.Item = null;
            }
            return result;
        }

        static string HashPixels(BitmapData data)
        {
            using (var hash = new SHA256CryptoServiceProvider())
            {
                byte[] row = new byte[data.Width * 4];
                for (int y = 0; y < data.Height; ++y)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, row.Length);
                    hash.TransformBlock(row, 0, row.Length, row, 0);
                }
                hash.TransformFinalBlock(row, 0, 0);
                return Convert.ToBase64String(hash.Hash);
            }
        }

        static bool SizeAllowed(int width, int height)
        {
            return width > 0 && height > 0 && width <= 32768 && height <= 32768 &&
                   (long)width * height * 4 <= ImageLimit;
        }

        // A 4x4 box sample per output pixel avoids creating a second full-size
        // GDI+ image just to draw a tiny list preview. The source stays read-only.
        static Bitmap Thumbnail(BitmapData source, int width, int height)
        {
            int[] columns = new int[width * 4], sums = new int[width * 4];
            byte[] line = new byte[source.Width * 4], pixels = new byte[width * height * 4];
            for (int i = 0; i < columns.Length; ++i)
                columns[i] = ((i * 2 + 1) * source.Width / (width * 8)) * 4;
            for (int y = 0; y < height; ++y)
            {
                Array.Clear(sums, 0, sums.Length);
                for (int j = 0; j < 4; ++j)
                {
                    int row = ((8 * y + 2 * j + 1) * source.Height) / (height * 8);
                    Marshal.Copy(IntPtr.Add(source.Scan0, row * source.Stride), line, 0, line.Length);
                    for (int k = 0; k < columns.Length; ++k)
                    {
                        int src = columns[k], dst = k & ~3, alpha = line[src + 3];
                        sums[dst] += line[src] * alpha;
                        sums[dst + 1] += line[src + 1] * alpha;
                        sums[dst + 2] += line[src + 2] * alpha;
                        sums[dst + 3] += alpha * 255;
                    }
                }
                // GDI+ expects premultiplied BGRA, averaged over 16 samples.
                const int divisor = 16 * 255;
                for (int k = 0; k < sums.Length; ++k)
                    pixels[y * sums.Length + k] = (byte)((sums[k] + divisor / 2) / divisor);
            }
            Bitmap thumb = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            try
            {
                var rect = new Rectangle(0, 0, width, height);
                BitmapData target = thumb.LockBits(rect, ImageLockMode.WriteOnly, thumb.PixelFormat);
                try
                {
                    for (int y = 0; y < height; ++y)
                        Marshal.Copy(pixels, y * width * 4, IntPtr.Add(target.Scan0, y * target.Stride), width * 4);
                }
                finally { thumb.UnlockBits(target); }
                return thumb;
            }
            catch { thumb.Dispose(); throw; }
        }

        static void PrepareImage(ClipItem item)
        {
            if (item.Thumb != null && item.Digest != null) return;
            Bitmap image = item.Image;
            var rect = new Rectangle(0, 0, image.Width, image.Height);
            BitmapData data = image.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                if (item.Digest == null) item.Digest = HashPixels(data);
                const int MaxSide = 128;
                int longest = Math.Max(data.Width, data.Height);
                if (longest <= MaxSide) { item.Thumb = image; return; }
                int width = Math.Max(1, (data.Width * MaxSide + longest / 2) / longest);
                int height = Math.Max(1, (data.Height * MaxSide + longest / 2) / longest);
                item.Thumb = Thumbnail(data, width, height);
            }
            finally { image.UnlockBits(data); }
        }

        static bool Prepare(ClipItem item)
        {
            if (item.Kind == "image")
            {
                Bitmap b = item.Image;
                if (b == null || !SizeAllowed(b.Width, b.Height)) return false;
                item.Text = b.Width + " × " + b.Height;
                PrepareImage(item);
                return true;
            }
            if (item.Image != null) return false;
            if (item.Kind == "files")
            {
                if (item.Files == null || item.Files.Length == 0 || item.Files.Length > MaxFiles) return false;
                int total = 0;
                foreach (string file in item.Files)
                {
                    if (String.IsNullOrEmpty(file) || file.Length > 32767 || file.IndexOf('\0') >= 0 ||
                        (total += file.Length + 2) > MaxChars) return false;
                }
                item.Text = String.Join("\r\n", item.Files);
            }
            else if (item.Kind != "text") return false;
            return !String.IsNullOrEmpty(item.Text) && item.Text.Length <= MaxChars && item.Text.IndexOf('\0') < 0;
        }

        void Place(ClipItem item)
        {
            int index = Items.FindIndex(x => x.Pinned != item.Pinned ? item.Pinned : x.Time <= item.Time);
            Items.Insert(index < 0 ? Items.Count : index, item);
        }

        bool CanPin(ClipItem item)
        {
            int pins = 0;
            long bytes = item.PixelBytes;
            foreach (ClipItem x in Items) if (x.Pinned && x != item) { ++pins; bytes += x.PixelBytes; }
            return pins < MaxPins && bytes <= ImageLimit;
        }

        // Takes ownership of the bitmap, including on rejection.
        internal bool Add(ClipItem item)
        {
            if (item == null || Items.Contains(item)) return false;
            if (!enabled || !Prepare(item)) { item.Release(); return false; }
            ClipItem old = Items.Find(x => x.Kind == item.Kind && x.Text == item.Text && x.Digest == item.Digest);
            if (old != null)
            {
                Items.Remove(old);
                item.Pinned = old.Pinned;
                old.Release();
            }
            if (item.Pinned && !CanPin(item)) item.Pinned = false;
            Place(item);
            long bytes = 0;
            foreach (ClipItem x in Items) bytes += x.PixelBytes;
            while (Items.Count > MaxItems || bytes > TotalImages)
            {
                int i = Items.FindLastIndex(x => !x.Pinned && (bytes <= TotalImages || x.Image != null));
                ClipItem expired = Items[i];
                bytes -= expired.PixelBytes;
                Items.RemoveAt(i);
                expired.Release();
            }
            Notify();
            return true;
        }

        public bool TogglePin(ClipItem item)
        {
            if (!Items.Contains(item) || (!item.Pinned && !CanPin(item))) return false;
            Items.Remove(item);
            item.Pinned = !item.Pinned;
            Place(item);
            Notify();
            return true;
        }

        public void Remove(ClipItem item)
        {
            if (Items.Remove(item)) { item.Release(); Notify(); }
        }

        public int Expire(DateTime cutoff)
        {
            int count = 0;
            for (int i = Items.Count - 1; i >= 0; --i)
            {
                ClipItem item = Items[i];
                if (item.Pinned || item.Time >= cutoff) continue;
                Items.RemoveAt(i);
                item.Release();
                ++count;
            }
            if (count != 0) Notify();
            return count;
        }

        public void Clear()
        {
            if (disposed) return;
            CancelRead();
            if (window != IntPtr.Zero)
            {
                sequence = Native.GetClipboardSequenceNumber();
                if (!listening) Schedule(600);
            }
            foreach (ClipItem x in Items) x.Release();
            Items.Clear();
            Notify();
        }

        public bool Copy(ClipItem item)
        {
            if (owner == null || disposed || !owner.IsHandleCreated || !Items.Contains(item)) return false;
            try { return Native.Write(owner.Handle, item); }
            catch (Exception) { return false; }
        }

        void Notify() { if (Changed != null) Changed(); }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            enabled = false;
            Detach(null, EventArgs.Empty);
            if (owner != null)
            {
                owner.HandleCreated -= Attach;
                owner.HandleDestroyed -= Detach;
                timer.Dispose();
            }
            foreach (ClipItem x in Items) x.Release();
            Items.Clear();
            Changed = null;
        }

        // Only standard, bounded Win32 formats. Do not deserialize arbitrary OLE objects.
        static class Native
        {
            internal const uint BitmapFormat = 2, UnicodeText = 13, FileDrop = 15;
            static readonly uint Exclude = RegisterClipboardFormatW("ExcludeClipboardContentFromMonitorProcessing");
            static readonly uint Ignore = RegisterClipboardFormatW("Clipboard Viewer Ignore");
            static readonly uint Private = RegisterClipboardFormatW("org.nspasteboard.ConcealedType");
            static readonly uint History = RegisterClipboardFormatW("CanIncludeInClipboardHistory");
            static readonly uint Cloud = RegisterClipboardFormatW("CanUploadToCloudClipboard");

            internal static bool HistoryAllowed()
            {
                return Exclude != 0 && Ignore != 0 && Private != 0 &&
                       !IsClipboardFormatAvailable(Exclude) && !IsClipboardFormatAvailable(Ignore) &&
                       !IsClipboardFormatAvailable(Private) && Allowed(History) && Allowed(Cloud);
            }

            static bool Allowed(uint format)
            {
                if (format == 0) return false;
                if (!IsClipboardFormatAvailable(format)) return true;
                IntPtr data = GetClipboardData(format);
                if (data == IntPtr.Zero || GlobalSize(data).ToUInt64() < 4) return false;
                IntPtr p = GlobalLock(data);
                if (p == IntPtr.Zero) return false;
                try { return Marshal.ReadInt32(p) == 1; }
                finally { GlobalUnlock(data); }
            }

            internal static uint PreferredFormat()
            {
                if (IsClipboardFormatAvailable(FileDrop)) return FileDrop;
                if (IsClipboardFormatAvailable(UnicodeText)) return UnicodeText;
                if (IsClipboardFormatAvailable(BitmapFormat)) return BitmapFormat;
                return 0;
            }

            internal static ClipItem ReadText(IntPtr h)
            {
                ulong bytes = GlobalSize(h).ToUInt64();
                if (bytes < 2 || bytes > (MaxChars + 16) * 2) return null;
                IntPtr p = GlobalLock(h);
                if (p == IntPtr.Zero) return null;
                try
                {
                    string value = Marshal.PtrToStringUni(p, (int)bytes / 2);
                    int end = value.IndexOf('\0');
                    if (end <= 0 || end > MaxChars) return null;
                    return new ClipItem { Kind = "text", Text = value.Substring(0, end) };
                }
                finally { GlobalUnlock(h); }
            }

            internal static ClipItem ReadFiles(IntPtr h)
            {
                ulong bytes = GlobalSize(h).ToUInt64();
                if (bytes < 22 || bytes > MaxChars * 2 + 64) return null;
                uint count = DragQueryFileW(h, UInt32.MaxValue, null, 0);
                if (count < 1 || count > MaxFiles) return null;
                string[] files = new string[count];
                int total = 0;
                for (uint i = 0; i < count; ++i)
                {
                    uint n = DragQueryFileW(h, i, null, 0);
                    if (n == 0 || n > 32767 || (total += (int)n + 2) > MaxChars) return null;
                    var path = new StringBuilder((int)n + 1);
                    if (DragQueryFileW(h, i, path, n + 1) != n) return null;
                    files[i] = path.ToString();
                }
                return new ClipItem { Kind = "files", Files = files };
            }

            internal static ClipItem ReadBitmap(IntPtr h)
            {
                BitmapInfo info;
                if (GetObjectW(h, Marshal.SizeOf(typeof(BitmapInfo)), out info) == 0 ||
                    !SizeAllowed(info.width, info.height)) return null;
                // h belongs to the clipboard. Finish copying before CloseClipboard,
                // after which another application can replace and free it.
                using (Bitmap borrowed = Bitmap.FromHbitmap(h))
                    return new ClipItem { Kind = "image", Image = new Bitmap(borrowed) };
            }

            static IntPtr Allocate(ClipItem item)
            {
                if (item.Image != null) return item.Image.GetHbitmap();
                bool files = item.Kind == "files";
                int offset = files ? 20 : 0; // sizeof(DROPFILES)
                string text = files ? String.Join("\0", item.Files) + "\0\0" : item.Text + "\0";
                byte[] raw = Encoding.Unicode.GetBytes(text);
                IntPtr h = GlobalAlloc(0x42, new UIntPtr((uint)(offset + raw.Length)));
                if (h == IntPtr.Zero) return IntPtr.Zero;
                IntPtr p = GlobalLock(h);
                if (p == IntPtr.Zero) { GlobalFree(h); return IntPtr.Zero; }
                try
                {
                    if (files) { Marshal.WriteInt32(p, 0, offset); Marshal.WriteInt32(p, 16, 1); }
                    Marshal.Copy(raw, 0, IntPtr.Add(p, offset), raw.Length);
                }
                finally { GlobalUnlock(h); }
                return h;
            }

            internal static bool Write(IntPtr owner, ClipItem item)
            {
                uint format = item.Image != null ? BitmapFormat : item.Kind == "files" ? FileDrop : UnicodeText;
                IntPtr h = Allocate(item);
                if (h == IntPtr.Zero) return false;
                try
                {
                    // A monitor may briefly hold the clipboard during the click.
                    for (int retry = 0; !OpenClipboard(owner); ++retry)
                    {
                        if (retry == 3) return false;
                        System.Threading.Thread.Sleep(8);
                    }
                    try
                    {
                        if (!EmptyClipboard() || SetClipboardData(format, h) == IntPtr.Zero) return false;
                        h = IntPtr.Zero; // system now owns the payload
                        return true;
                    }
                    finally { CloseClipboard(); }
                }
                finally
                {
                    if (h != IntPtr.Zero)
                    {
                        if (format == BitmapFormat) DeleteObject(h);
                        else GlobalFree(h);
                    }
                }
            }

            [StructLayout(LayoutKind.Sequential)] struct BitmapInfo
            {
                internal int type, width, height, widthBytes;
                internal ushort planes, bits;
                internal IntPtr data;
            }

            [DllImport("user32.dll")] internal static extern bool AddClipboardFormatListener(IntPtr window);
            [DllImport("user32.dll")] internal static extern bool RemoveClipboardFormatListener(IntPtr window);
            [DllImport("user32.dll")] internal static extern uint GetClipboardSequenceNumber();
            [DllImport("user32.dll")] internal static extern IntPtr GetClipboardOwner();
            [DllImport("user32.dll")] internal static extern bool OpenClipboard(IntPtr window);
            [DllImport("user32.dll")] internal static extern bool CloseClipboard();
            [DllImport("user32.dll")] internal static extern bool IsClipboardFormatAvailable(uint format);
            [DllImport("user32.dll")] internal static extern IntPtr GetClipboardData(uint format);
            [DllImport("user32.dll")] static extern IntPtr SetClipboardData(uint format, IntPtr data);
            [DllImport("user32.dll")] static extern bool EmptyClipboard();
            [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
            static extern uint RegisterClipboardFormatW(string name);
            [DllImport("kernel32.dll")] static extern UIntPtr GlobalSize(IntPtr data);
            [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr data);
            [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr data);
            [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint flags, UIntPtr size);
            [DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr data);
            [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
            static extern uint DragQueryFileW(IntPtr data, uint index, StringBuilder path, uint length);
            [DllImport("gdi32.dll", ExactSpelling = true)] static extern int GetObjectW(IntPtr obj, int size, out BitmapInfo info);
            [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        }
    }
}
