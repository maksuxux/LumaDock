using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace LumaDock
{
    internal sealed class QuickItem
    {
        public readonly string Name, Path;
        public readonly bool Favorite;
        internal readonly string Folded, Compact, Initials;

        internal QuickItem(string path, bool favorite)
        {
            Path = path;
            Favorite = favorite;
            string leaf = path.TrimEnd('\\', '/');
            leaf = leaf.Substring(Math.Max(leaf.LastIndexOf('\\'), leaf.LastIndexOf('/')) + 1);
            if (leaf.Length > 4 && (leaf.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ||
                                     leaf.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)))
                leaf = leaf.Substring(0, leaf.Length - 4);
            Name = leaf.Length == 0 ? path : leaf;
            Folded = QuickSearch.Fold(Name);
            var compact = new StringBuilder();
            var initials = new StringBuilder();
            bool first = true;
            foreach (char c in Folded)
            {
                if (!char.IsLetterOrDigit(c)) { first = true; continue; }
                if (first) initials.Append(c);
                first = false;
                compact.Append(c);
            }
            Compact = compact.ToString();
            Initials = initials.ToString();
        }
    }

    // Only the two Start Menu Programs folders are indexed. We list shortcut
    // names without resolving their targets or opening any shortcut contents.
    internal sealed class QuickSearch
    {
        const int MaxQuery = 256;
        readonly string[] fixture;
        volatile QuickItem[] snapshot = new QuickItem[0];
        int busy;
        public bool Busy { get { return Volatile.Read(ref busy) != 0; } }
        public event Action Changed; // worker thread; marshal to owner before drawing

        public QuickSearch() { }
        internal QuickSearch(string userPrograms, string commonPrograms)
        {
            fixture = new[] { userPrograms, commonPrograms };
        }

        public void Refresh()
        {
            if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) return;
            try
            {
                if (ThreadPool.QueueUserWorkItem(Index)) return;
            }
            catch (NotSupportedException) { }
            Volatile.Write(ref busy, 0);
        }

        static string Programs(Environment.SpecialFolder folder)
        {
            try
            {
                string p = Environment.GetFolderPath(folder, Environment.SpecialFolderOption.DoNotVerify);
                if (p.Length < 4 || p[1] != ':' || p[2] != '\\') return null;
                DriveType t = new DriveInfo(p.Substring(0, 3)).DriveType;
                return t == DriveType.Fixed || t == DriveType.Removable ? p : null;
            }
            catch (Exception) { return null; }
        }

        void Index(object unused)
        {
            try
            {
                var files = new List<QuickItem>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var roots = fixture ?? new[] { Programs(Environment.SpecialFolder.Programs),
                                              Programs(Environment.SpecialFolder.CommonPrograms) };
                foreach (string root in roots)
                {
                    if (string.IsNullOrEmpty(root)) continue;
                    int budget = 4096;
                    ReadFolder(new DirectoryInfo(root), "", 0, ref budget, files, seen);
                }
                // Sort once on the worker. Search only places names into a few
                // relevance bands, preserving the deterministic order.
                files.Sort(ByName);
                snapshot = files.ToArray();
            }
            catch (Exception) { /* Keep the previous complete snapshot on failure. */ }
            finally
            {
                Volatile.Write(ref busy, 0);
                Action notify = Changed;
                if (notify != null)
                    try { notify(); } catch (InvalidOperationException) { /* owner closed */ }
            }
        }

        static void ReadFolder(DirectoryInfo folder, string prefix, int depth, ref int budget,
                               List<QuickItem> files, HashSet<string> seen)
        {
            if (depth > 8 || budget <= 0) return;
            try
            {
                if ((folder.Attributes & FileAttributes.ReparsePoint) != 0) return;
                foreach (FileSystemInfo f in folder.EnumerateFileSystemInfos())
                {
                    if (--budget < 0) break;
                    FileAttributes flags;
                    try { flags = f.Attributes; } catch (IOException) { continue; }
                    if ((flags & (FileAttributes.ReparsePoint | FileAttributes.Hidden)) != 0) continue;
                    if ((flags & FileAttributes.Directory) != 0)
                    {
                        ReadFolder((DirectoryInfo)f, prefix + f.Name + "/", depth + 1, ref budget, files, seen);
                        continue;
                    }
                    // User shortcuts shadow their machine-wide counterpart.
                    if (f.Name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) &&
                        f.Name.Length > 4 && f.FullName.Length <= 1024 && seen.Add(prefix + f.Name))
                        files.Add(new QuickItem(f.FullName, false));
                }
            }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
            catch (IOException) { } // installation changed during enumeration
        }

        internal static string Fold(string value)
        {
            return value.ToLowerInvariant().Replace('ё', 'е');
        }

        // Treat mistyped keyboard layouts as a secondary query. Punctuation
        // belongs to the layout too: typing блокнот in EN starts with a comma.
        static string OtherLayout(string input)
        {
            const string en = "`qwertyuiop[]asdfghjkl;'zxcvbnm,.";
            const string ru = "ёйцукенгшщзхъфывапролджэячсмитьбю";
            var b = new StringBuilder();
            foreach (char c in input.ToLowerInvariant())
            {
                int i = en.IndexOf(c);
                if (i >= 0) b.Append(ru[i]);
                else { i = ru.IndexOf(c); b.Append(i >= 0 ? en[i] : c); }
            }
            return Fold(b.ToString());
        }

        sealed class Pattern
        {
            readonly string query, compact;
            readonly string[] words;
            public Pattern(string text)
            {
                query = text;
                words = text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                var b = new StringBuilder();
                foreach (char c in text) if (char.IsLetterOrDigit(c)) b.Append(c);
                compact = b.ToString();
            }

            public int Score(QuickItem item)
            {
                string name = item.Folded;
                if (name == query) return 120;
                if (name.StartsWith(query, StringComparison.Ordinal)) return 96;
                if (compact.Length > 1 && item.Compact == compact) return 95;
                int index = name.IndexOf(query, StringComparison.Ordinal);
                if (index >= 0) return char.IsLetterOrDigit(name[index - 1]) ? 60 : 80;
                if (compact.Length > 1 && item.Compact.StartsWith(compact, StringComparison.Ordinal)) return 78;
                if (compact.Length > 1 && item.Initials.StartsWith(compact, StringComparison.Ordinal)) return 68;
                if (words.Length < 2) return 0;
                foreach (string word in words)
                    if (name.IndexOf(word, StringComparison.Ordinal) < 0) return 0;
                return 55;
            }
        }

        static int ByName(QuickItem a, QuickItem b)
        {
            int d = StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
            return d == 0 ? StringComparer.OrdinalIgnoreCase.Compare(a.Path, b.Path) : d;
        }

        public List<QuickItem> Find(string query, IEnumerable<string> favorites)
        {
            var result = new List<QuickItem>();
            if (query != null && query.Length > MaxQuery) return result;
            string q = (query ?? "").Trim();
            var primary = new Pattern(Fold(q));
            var alternate = new Pattern(OtherLayout(q));
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pinned = new List<QuickItem>();
            if (favorites != null)
            {
                foreach (string path in favorites)
                    if (!string.IsNullOrWhiteSpace(path) && path.Length <= 1024 && paths.Add(path.TrimEnd('\\','/')))
                        pinned.Add(new QuickItem(path, true));
                pinned.Sort(ByName);
            }
            var matches = new SortedDictionary<int, List<QuickItem>>();
            Action<QuickItem> add = item =>
            {
                int score = 1;
                if (q.Length != 0)
                {
                    score = primary.Score(item);
                    if (score < 90) score = Math.Max(score, alternate.Score(item) - 30);
                    if (score == 0) return;
                }
                // Smaller keys sort first; exact names beat a partial favorite.
                int rank = -score - (item.Favorite ? 12 : 0);
                List<QuickItem> band;
                if (!matches.TryGetValue(rank, out band)) matches.Add(rank, band = new List<QuickItem>());
                band.Add(item);
            };
            foreach (var item in pinned) add(item);
            foreach (QuickItem item in snapshot)
                if (paths.Count == 0 || !paths.Contains(item.Path)) add(item);
            foreach (var band in matches.Values) result.AddRange(band);
            return result;
        }

        // Empty output is an ordinary program search. An invalid expression
        // returns false with a localized hint, so callers can't copy an error.
        public static bool Calculate(string query, out string output)
        {
            output = "";
            if (string.IsNullOrWhiteSpace(query)) return false;
            if (query.Length > MaxQuery) { output = "Слишком длинное выражение"; return false; }
            string text = query.Trim().Replace('−', '-').Replace('×', '*').Replace('÷', '/').Replace(',', '.');
            bool explicitMath = text[0] == '=';
            if (explicitMath) text = text.Substring(1);
            bool number = false, op = false;
            foreach (char c in text)
            {
                if (c >= '0' && c <= '9') number = true;
                else if ("+-*/^%()".IndexOf(c) >= 0) op = true;
                else if (!char.IsWhiteSpace(c) && c != '.')
                {
                    if (explicitMath) output = "Проверь выражение";
                    return false;
                }
            }
            // Digits by themselves may be part of an app name, e.g. 7-Zip.
            if (!explicitMath && (!number || !op)) return false;
            try
            {
                decimal result = new Arithmetic(text).Read();
                output = result.ToString("0.############################", CultureInfo.InvariantCulture).Replace('.', ',');
                return true;
            }
            catch (DivideByZeroException) { output = "Нельзя делить на ноль"; }
            catch (OverflowException) { output = "Число вне диапазона"; }
            catch (FormatException) { output = "Проверь выражение"; }
            catch (ArgumentOutOfRangeException) { output = "Степень должна быть целой от −1024 до 1024"; }
            return false;
        }

        sealed class Arithmetic
        {
            readonly string text;
            int pos;
            public Arithmetic(string expression) { text = expression; }
            public decimal Read()
            {
                decimal result = Sum(0);
                Skip();
                if (pos != text.Length) throw new FormatException();
                return result;
            }
            void Skip() { while (pos < text.Length && char.IsWhiteSpace(text[pos])) ++pos; }
            bool Take(char c)
            {
                Skip();
                if (pos >= text.Length || text[pos] != c) return false;
                ++pos;
                return true;
            }
            decimal Sum(int depth)
            {
                decimal n = Product(depth);
                while (true)
                {
                    if (Take('+')) n += Product(depth);
                    else if (Take('-')) n -= Product(depth);
                    else return n;
                }
            }
            static decimal Multiply(decimal a, decimal b)
            {
                decimal n = a * b;
                if (n == 0 && a != 0 && b != 0) throw new OverflowException();
                return n;
            }
            static decimal Divide(decimal a, decimal b)
            {
                decimal n = a / b;
                if (n == 0 && a != 0) throw new OverflowException();
                return n;
            }
            decimal Product(int depth)
            {
                decimal n = Signed(depth);
                while (true)
                {
                    if (Take('*')) n = Multiply(n, Signed(depth));
                    else if (Take('/')) n = Divide(n, Signed(depth));
                    else return n;
                }
            }
            // A leading sign applies after exponentiation. Exponents associate
            // to the right, so -2^2 = -4 and 2^3^2 = 2^(3^2).
            decimal Signed(int depth)
            {
                if (depth > 32) throw new FormatException();
                if (Take('+')) return Signed(depth + 1);
                if (Take('-')) return -Signed(depth + 1);
                decimal n;
                if (Take('('))
                {
                    n = Sum(depth + 1);
                    if (!Take(')')) throw new FormatException();
                }
                else n = Number();
                if (Take('%')) n = Divide(n, 100);
                if (!Take('^')) return n;
                decimal e = Signed(depth + 1);
                if (e < -1024 || e > 1024 || decimal.Truncate(e) != e) throw new ArgumentOutOfRangeException();
                if (e < 0) n = Divide(1, n);
                int power = (int)Math.Abs(e);
                decimal result = 1;
                while (power > 0)
                {
                    if ((power & 1) != 0) result = Multiply(result, n);
                    power >>= 1;
                    if (power != 0) n = Multiply(n, n);
                }
                return result;
            }
            decimal Number()
            {
                Skip();
                int start = pos;
                bool dot = false, digits = false;
                while (pos < text.Length)
                {
                    char c = text[pos];
                    if (c >= '0' && c <= '9') digits = true;
                    else if (c == '.' && !dot) dot = true;
                    else break;
                    ++pos;
                }
                if (!digits) throw new FormatException();
                string raw = text.Substring(start, pos - start);
                decimal n;
                if (!decimal.TryParse(raw, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out n))
                    throw new OverflowException();
                // TryParse otherwise silently rounds a too-precise input.
                string normalized = raw.TrimStart(new[]{'0'});
                if (dot) normalized = normalized.TrimEnd(new[]{'0'}).TrimEnd(new[]{'.'});
                if (normalized.Length == 0 || normalized[0] == '.') normalized = "0" + normalized;
                if (n.ToString("0.############################", CultureInfo.InvariantCulture) != normalized)
                    throw new OverflowException();
                return n;
            }
        }
    }
}
