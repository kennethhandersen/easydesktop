// EasyDesktop - store, tydelige genveje til Windows.
// Byg den ved at dobbeltklikke på "Byg.bat".
//
// Felterne er låst til daglig, så de ikke kan flyttes eller slettes ved et uheld.
//   Ctrl+Shift+T  åbner Tilpas
//   Ctrl+Shift+Q  lukker programmet

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;
using System.Windows.Forms;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;

[assembly: AssemblyTitle("EasyDesktop")]
[assembly: AssemblyProduct("EasyDesktop")]
[assembly: AssemblyVersion("1.12.1.0")]
[assembly: AssemblyFileVersion("1.12.1.0")]

namespace EasyDesktop
{
    static class Program
    {
        public const string Version = "1.12.1";

        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);

        [STAThread]
        static void Main()
        {
            try { SetProcessDPIAware(); } catch { }
            bool first;
            using (var mutex = new Mutex(true, "EasyDesktop.EtVindue", out first))
            {
                if (!first) { ShowRunning(); return; }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
        }

        // Er programmet allerede åbent, hentes vinduet bare frem
        static void ShowRunning()
        {
            try
            {
                int me = Process.GetCurrentProcess().Id;
                foreach (var p in Process.GetProcessesByName("EasyDesktop"))
                    if (p.Id != me && p.MainWindowHandle != IntPtr.Zero)
                    {
                        if (IsIconic(p.MainWindowHandle)) ShowWindow(p.MainWindowHandle, 9);
                        SetForegroundWindow(p.MainWindowHandle);
                    }
            }
            catch { }
        }
    }

    // Sprog. Teksterne i koden er på dansk og er samtidig nøglen til oversættelserne, som ligger
    // i mappen "sprog", én fil pr. sprog (en.txt, de.txt ...). Mangler en tekst, vises den på dansk.
    static class L
    {
        static Dictionary<string, string> texts = new Dictionary<string, string>();
        public static string Code = "da";
        public static CultureInfo Culture = CultureInfo.GetCultureInfo("da-DK");
        public static string Name { get { return NameOf(Code); } }

        static string FileOf(string code) { return Path.Combine(Application.StartupPath, "sprog", code + ".txt"); }

        public static string[] Available()
        {
            var codes = new List<string> { "da" };
            try { codes.AddRange(Directory.GetFiles(Path.GetDirectoryName(FileOf("x")), "*.txt").Select(Path.GetFileNameWithoutExtension).OrderBy(c => c)); }
            catch { }
            return codes.Distinct().ToArray();
        }

        public static string NameOf(string code)
        {
            string name;
            return code == "da" ? "Dansk" : Read(code).TryGetValue("Dansk", out name) ? name : code;
        }

        static Dictionary<string, string> Read(string code)
        {
            var d = new Dictionary<string, string>();
            try
            {
                foreach (var line in File.ReadAllLines(FileOf(code), Encoding.UTF8))
                {
                    int i = line.IndexOf(" => ");
                    if (i > 0 && !line.StartsWith("#")) d[line.Substring(0, i).Replace("\\n", "\n")] = line.Substring(i + 4).Replace("\\n", "\n");
                }
            }
            catch { }
            return d;
        }

        // Tom kode = Windows' sprog, hvis det findes, ellers engelsk
        public static void Use(string code)
        {
            var have = Available();
            if (!have.Contains(code)) code = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            if (!have.Contains(code)) code = have.Contains("en") ? "en" : "da";
            Code = code;
            texts = code == "da" ? new Dictionary<string, string>() : Read(code);
            try { Culture = CultureInfo.CreateSpecificCulture(code); } catch { }
        }

        public static string T(string danish)
        {
            string t;
            return texts.TryGetValue(danish, out t) ? t : danish;
        }

        public static string T(string danish, params object[] values)
        {
            try { return string.Format(T(danish), values); }
            catch (FormatException) { return string.Format(danish, values); }
        }
    }

    // =====================================================================
    //  Genveje og indstillinger - gemmes i %AppData%\EasyDesktop
    // =====================================================================
    class Shortcut
    {
        public string Kind;     // web, app, fil, mappe, mail (Outlook), gruppe eller nyheder (RSS)
        public string Name;
        public string Target;
        public Image Icon;
        public string NewIcon;  // ikon valgt i Tilpas, men ikke gemt endnu; "" = tilbage til det almindelige
        public DateTime Opened;
        public readonly List<Shortcut> Children = new List<Shortcut>();     // kun i en gruppe
        public const int MaxChildren = 16;    // 4 x 4
        public bool IsGroup { get { return Kind == "gruppe"; } }
        public bool IsNews { get { return Kind == "nyheder"; } }
        public List<Shortcut> News = new List<Shortcut>();     // de nyeste overskrifter; gemmes ikke
        public bool NewsFailed;

        // Alle genveje, også dem der ligger i grupper
        public static IEnumerable<Shortcut> Flat(IEnumerable<Shortcut> list)
        {
            return list.SelectMany(s => s.IsGroup ? s.Children.AsEnumerable() : new[] { s });
        }

        public IntPtr Window;   // hjemmesidens vindue, når den er åben

        public Shortcut(string kind, string name, string target) { Kind = kind; Name = name; Target = target; }

        public string ShellPath { get { return Kind == "app" ? "shell:AppsFolder\\" + Target : Target; } }

        public void Open()
        {
            if (Kind == "mail") Outlook.Open();
            else if (Kind == "web") Browser.Open(this);
            else if (Kind == "app" || Target.StartsWith("shell:"))
                Process.Start("explorer.exe", "\"" + ShellPath + "\"");
            else
            {
                if (!File.Exists(Target) && !Directory.Exists(Target)) throw new FileNotFoundException(L.T("Den findes ikke længere."));
                var i = new ProcessStartInfo(Target) { UseShellExecute = true };
                if (File.Exists(Target)) i.WorkingDirectory = Path.GetDirectoryName(Target);
                Process.Start(i);
            }
        }
    }

    // Hjemmesider åbnes i deres eget vindue uden faner, adresselinje og favoritlinje,
    // så der ikke er noget at komme til at flytte eller slette. Login er det samme som i browseren.
    static class Browser
    {
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int max);

        static readonly List<IntPtr> opened = new List<IntPtr>();

        // Chrome, hvis det er standardbrowseren; ellers Edge, som altid er på Windows 11
        public static string Exe()
        {
            string id = "";
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice"))
                    if (k != null) id = k.GetValue("ProgId") as string ?? "";
            }
            catch { }
            foreach (var name in id.StartsWith("Chrome") ? new[] { "chrome.exe", "msedge.exe" } : new[] { "msedge.exe" })
                foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
                    try
                    {
                        using (var k = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\" + name))
                        {
                            string path = k == null ? null : k.GetValue("") as string;
                            if (path != null && File.Exists(path.Trim('"'))) return path.Trim('"');
                        }
                    }
                    catch { }
            return null;
        }

        static HashSet<IntPtr> Windows(string process)
        {
            var pids = new HashSet<uint>(Process.GetProcessesByName(process).Select(p => (uint)p.Id));
            var found = new HashSet<IntPtr>();
            EnumWindows((h, l) =>
            {
                uint pid;
                GetWindowThreadProcessId(h, out pid);
                if (!pids.Contains(pid) || !IsWindowVisible(h)) return true;
                var c = new StringBuilder(64);
                GetClassName(h, c, 64);
                if (c.ToString() == "Chrome_WidgetWin_1") found.Add(h);
                return true;
            }, IntPtr.Zero);
            return found;
        }

        static bool IsOpen(IntPtr h) { return h != IntPtr.Zero && IsWindow(h) && IsWindowVisible(h); }

        public static void Open(Shortcut s)
        {
            // Er siden allerede åben, hentes den frem i stedet for at åbne endnu en
            if (s.Window != IntPtr.Zero && IsOpen(s.Window))
            {
                if (IsIconic(s.Window)) ShowWindow(s.Window, 9);
                SetForegroundWindow(s.Window);
                return;
            }
            s.Window = IntPtr.Zero;
            string exe = Exe();
            if (exe == null) { Process.Start(new ProcessStartInfo(s.Target) { UseShellExecute = true }); return; }

            string name = Path.GetFileNameWithoutExtension(exe);
            var before = Windows(name);
            Process.Start(new ProcessStartInfo(exe, "--start-maximized --app=\"" + new Uri(s.Target).AbsoluteUri + "\"") { UseShellExecute = false });

            // Find det nye vindue, og lad det fylde skærmen
            int tries = 0;
            var wait = new Timer { Interval = 250 };
            wait.Tick += (o, e) =>
            {
                var h = Windows(name).FirstOrDefault(w => !before.Contains(w) && !opened.Contains(w));
                if (h != IntPtr.Zero)
                {
                    s.Window = h;
                    opened.Add(h);
                    ShowWindow(h, 3);
                }
                if (h != IntPtr.Zero || ++tries > 60) { wait.Stop(); wait.Dispose(); }
            };
            wait.Start();
        }

        public static bool AnyOpen { get { return opened.Any(IsOpen); } }

        // Luk kun de vinduer, som EasyDesktop selv har åbnet
        public static void CloseAll()
        {
            foreach (var h in opened) if (IsOpen(h)) PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero);
            opened.Clear();
        }
    }

    // Det Outlook, der er på computeren: den klassiske udgave eller den nye fra Windows 11
    static class Outlook
    {
        const string NewId = "Microsoft.OutlookForWindows_8wekyb3d8bbwe";
        const string NewPath = "shell:AppsFolder\\" + NewId + "!Microsoft.OutlookforWindows";

        static string Classic()
        {
            foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
                try
                {
                    using (var k = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\OUTLOOK.EXE"))
                    {
                        string path = k == null ? null : k.GetValue("") as string;
                        if (path != null && File.Exists(path.Trim('"'))) return path.Trim('"');
                    }
                }
                catch { }
            return null;
        }

        static bool HasNew
        {
            get { return Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages", NewId)); }
        }

        // Er begge installeret, bruges den, der er standard til mail; ellers den klassiske
        public static string Find()
        {
            string classic = Classic();
            if (classic == null) return HasNew ? NewPath : null;
            if (!HasNew) return classic;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\mailto\UserChoice"))
                {
                    string id = k == null ? null : k.GetValue("ProgId") as string;
                    if (id != null && id.StartsWith("AppX")) return NewPath;
                }
            }
            catch { }
            return classic;
        }

        public static Shortcut Default()
        {
            return Find() != null ? new Shortcut("mail", L.T("Mail"), "outlook") : new Shortcut("web", L.T("Mail"), "https://mail.google.com");
        }

        public static void Open()
        {
            string path = Find();
            if (path == null) throw new FileNotFoundException(L.T("Outlook er ikke installeret."));
            if (path == NewPath) Process.Start("explorer.exe", "\"" + path + "\"");
            else Process.Start(new ProcessStartInfo(path, "/recycle") { UseShellExecute = true });    // brug det vindue, der er åbent
        }
    }

    // Egne ikoner: en fil med feltets navn, fx internet.png eller mail.png.
    // De ligger i %AppData%\EasyDesktop\Ikoner eller i mappen "ikoner" ved siden af programmet.
    static class OwnIcon
    {
        static readonly string Dir = Path.Combine(Store.Dir, "Ikoner");

        static string FileName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Trim().ToLowerInvariant();
        }

        public static string Find(string name)
        {
            if (name.Trim() == "") return null;
            foreach (var dir in new[] { Dir, Path.Combine(Application.StartupPath, "ikoner") })
                foreach (var ext in new[] { ".png", ".ico", ".jpg" })
                {
                    string f = Path.Combine(dir, FileName(name) + ext);
                    if (File.Exists(f)) return f;
                }
            return null;
        }

        public static Image Load(string file) { return SiteIcon.Decode(File.ReadAllBytes(file)); }

        // Kaldes ved "Gem og lås"
        public static void Commit(Shortcut s)
        {
            if (s.NewIcon == null) return;
            string file = Path.Combine(Dir, FileName(s.Name) + ".png");
            if (s.NewIcon == "") File.Delete(file);
            else if (!string.Equals(s.NewIcon, file, StringComparison.OrdinalIgnoreCase))
                using (var img = Load(s.NewIcon))
                {
                    Directory.CreateDirectory(Dir);
                    img.Save(file, ImageFormat.Png);
                }
            s.NewIcon = null;
        }
    }

    // Hjemmesidens eget logo. Hentes én gang fra siden selv og gemmes på computeren.
    static class SiteIcon
    {
        internal class Client : WebClient
        {
            public Uri Last;
            protected override WebRequest GetWebRequest(Uri u)
            {
                var q = base.GetWebRequest(u);
                q.Timeout = 8000;
                var h = q as HttpWebRequest;
                if (h != null)
                {
                    h.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) EasyDesktop";
                    h.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                }
                return q;
            }
            protected override WebResponse GetWebResponse(WebRequest q)
            {
                var a = base.GetWebResponse(q);
                Last = a.ResponseUri;
                return a;
            }
        }

        const int Smallest = 48;    // mindre logoer bliver for grimme, når de gøres store
        static readonly HashSet<string> tried = new HashSet<string>();

        static string CacheFile(string url)
        {
            var u = new Uri(url);
            return Path.Combine(Store.Dir, "Logoer", u.Host + (u.IsDefaultPort ? "" : "-" + u.Port) + ".png");
        }

        public static Image Cached(string url)
        {
            try
            {
                string f = CacheFile(url);
                return File.Exists(f) ? Image.FromStream(new MemoryStream(File.ReadAllBytes(f))) : null;
            }
            catch { return null; }
        }

        // Kører i baggrunden; done kaldes kun, når der er kommet et logo
        public static void Fetch(string url, Action done)
        {
            string file;
            try { file = CacheFile(url); } catch { return; }
            if (File.Exists(file) || !tried.Add(file)) return;
            ThreadPool.QueueUserWorkItem(x =>
            {
                try
                {
                    ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;     // TLS 1.2
                    foreach (var u in Candidates(url))
                        try
                        {
                            using (var c = new Client())
                            using (var img = Decode(c.DownloadData(u)))
                            {
                                if (img.Width < Smallest || img.Height < Smallest) continue;
                                Directory.CreateDirectory(Path.GetDirectoryName(file));
                                img.Save(file, ImageFormat.Png);
                            }
                            done();
                            return;
                        }
                        catch { }
                }
                catch { }
            });
        }

        public static Image Decode(byte[] b)
        {
            if (b.Length > 4 && b[0] == 0 && b[1] == 0 && b[2] == 1 && b[3] == 0)
                using (var i = new Icon(new MemoryStream(b), 256, 256)) return i.ToBitmap();
            return Image.FromStream(new MemoryStream(b));
        }

        static List<Uri> Candidates(string url)
        {
            var found = new List<KeyValuePair<int, Uri>>();
            var home = new Uri(url);
            try
            {
                string html;
                using (var c = new Client()) { html = c.DownloadString(url); if (c.Last != null) home = c.Last; }
                foreach (Match m in Regex.Matches(html, "<link\\b[^>]*>", RegexOptions.IgnoreCase))
                {
                    string rel = Attr(m.Value, "rel").ToLowerInvariant(), href = Attr(m.Value, "href");
                    Uri u;
                    if (rel.IndexOf("icon") < 0 || rel.IndexOf("mask") >= 0 || href == "" || !Uri.TryCreate(home, href, out u)) continue;
                    if ((u.Scheme != "http" && u.Scheme != "https") || u.AbsolutePath.EndsWith(".svg")) continue;
                    int size;
                    var n = Regex.Match(Attr(m.Value, "sizes"), "\\d+");
                    if (!n.Success || !int.TryParse(n.Value, out size)) size = rel.IndexOf("apple") >= 0 ? 180 : 32;
                    found.Add(new KeyValuePair<int, Uri>(size, u));
                }
            }
            catch { }
            var list = found.OrderByDescending(f => f.Key).Select(f => f.Value).Take(4).ToList();
            list.Add(new Uri(home, "/apple-touch-icon.png"));
            list.Add(new Uri(home, "/favicon.ico"));
            return list;
        }

        static string Attr(string tag, string name)
        {
            var m = Regex.Match(tag, "\\s" + name + "\\s*=\\s*(?:\"([^\"]*)\"|'([^']*)'|([^\\s>]+))", RegexOptions.IgnoreCase);
            return m.Success ? WebUtility.HtmlDecode(m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value) : "";
        }
    }

    // Nyheder hentes som RSS eller Atom direkte fra den side, man har valgt
    static class Feed
    {
        public static void Fetch(Shortcut s, Control ui, Action done)
        {
            string url = s.Target;
            ThreadPool.QueueUserWorkItem(x =>
            {
                List<Shortcut> news = null;
                try
                {
                    ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;     // TLS 1.2
                    using (var c = new SiteIcon.Client()) news = Parse(c.DownloadData(url), new Uri(url));
                }
                catch { }
                try
                {
                    ui.BeginInvoke((MethodInvoker)delegate
                    {
                        if (s.Target != url) return;        // adressen er rettet imens
                        s.NewsFailed = news == null || news.Count == 0;
                        if (!s.NewsFailed) s.News = news;   // ellers beholdes de gamle overskrifter
                        done();
                    });
                }
                catch (InvalidOperationException) { }
            });
        }

        static List<Shortcut> Parse(byte[] data, Uri home)
        {
            var doc = new XmlDocument { XmlResolver = null };
            using (var reader = XmlReader.Create(new MemoryStream(data), new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null }))
                doc.Load(reader);
            var list = new List<KeyValuePair<DateTime, Shortcut>>();
            foreach (XmlNode item in doc.SelectNodes("//*[local-name()='item' or local-name()='entry']"))
            {
                var title = item.SelectSingleNode("*[local-name()='title']");
                var link = item.SelectSingleNode("*[local-name()='link' and (not(@rel) or @rel='alternate')]");
                if (title == null || link == null) continue;
                var href = link.Attributes == null ? null : link.Attributes["href"];
                string text = WebUtility.HtmlDecode(Regex.Replace(WebUtility.HtmlDecode(title.InnerText), "<[^>]+>", ""));
                text = Regex.Replace(text, "\\s+", " ").Trim();
                Uri u;
                if (text == "" || !Uri.TryCreate(home, (href != null ? href.Value : link.InnerText).Trim(), out u)) continue;
                if (u.Scheme != "http" && u.Scheme != "https") continue;
                var date = item.SelectSingleNode("*[local-name()='pubDate' or local-name()='published' or local-name()='updated' or local-name()='date']");
                DateTimeOffset at;
                if (date == null || !DateTimeOffset.TryParse(date.InnerText.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out at)) at = DateTimeOffset.MinValue;
                list.Add(new KeyValuePair<DateTime, Shortcut>(at.UtcDateTime, new Shortcut("web", text, u.AbsoluteUri)));
            }
            // Ikke alle sider sender de nyeste først
            return list.OrderByDescending(n => n.Key).Select(n => n.Value).Take(10).ToList();
        }

        // Forslag på brugerens sprog: navn, adresse
        public static string[][] Suggestions()
        {
            if (L.Code == "da") return new[]
            {
                new[] { "DR Nyheder", "https://www.dr.dk/nyheder/service/feeds/allenyheder" },
                new[] { "DR Sporten", "https://www.dr.dk/nyheder/service/feeds/sporten" },
                new[] { "TV 2 Sport", "http://feeds.services.tv2.dk/api/feeds/sport/rss" }
            };
            if (L.Code == "de") return new[] { new[] { "Tagesschau", "https://www.tagesschau.de/index~rss2.xml" } };
            return new[]
            {
                new[] { "BBC News", "https://feeds.bbci.co.uk/news/rss.xml" },
                new[] { "BBC Sport", "https://feeds.bbci.co.uk/sport/rss.xml" }
            };
        }
    }

    // Laver en collage af 10 billeder ad gangen fra en mappe (og dens undermapper)
    static class Collage
    {
        const int PerPage = 10;
        static readonly string[] Types = { ".jpg", ".jpeg", ".png", ".bmp", ".heic" };

        const long Quarter = 15 * TimeSpan.TicksPerMinute;
        static long shift;      // rykkes, når der trykkes på Næste billeder

        // En ny side hvert kvarter
        public static int Page { get { return (int)((DateTime.UtcNow.Ticks + shift) / Quarter); } }

        // Gå til næste side nu. Den bliver stående et helt kvarter.
        public static void Next() { shift += Quarter - (DateTime.UtcNow.Ticks + shift) % Quarter; }

        // Kører i baggrunden. done får null, hvis der ikke er nogen billeder, der kan vises.
        public static void Make(string folder, int page, Size size, int top, int bottom, Control ui, Action<Image> done)
        {
            var t = new Thread(() =>
            {
                Image result = null;
                try { result = Draw(folder, page, size, top, bottom); } catch { }
                try { ui.BeginInvoke((MethodInvoker)delegate { done(result); }); }
                catch (InvalidOperationException) { }
            });
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.STA);    // Windows' miniaturer kræver det
            t.Start();
        }

        static void Find(string dir, List<string> files, int depth)
        {
            try
            {
                files.AddRange(Directory.GetFiles(dir).Where(f => Types.Contains(Path.GetExtension(f).ToLowerInvariant())));
                if (depth < 6) foreach (var d in Directory.GetDirectories(dir)) if (files.Count < 20000) Find(d, files, depth + 1);
            }
            catch { }     // en mappe, der ikke må læses, springes over
        }

        // Blander billederne, men ens hver gang, så alle kommer med, før de første kommer igen
        static uint Mix(string name)
        {
            uint h = 2166136261;
            foreach (char c in name) h = unchecked((h ^ c) * 16777619);
            return unchecked(h * 2654435761);
        }

        static Image Draw(string folder, int page, Size size, int top, int bottom)
        {
            var files = new List<string>();
            Find(folder, files, 0);
            if (files.Count == 0 || size.Width < 200 || size.Height - top - bottom < 100) return null;
            files = files.OrderBy(f => Mix(f.Substring(folder.Length))).ToList();

            var pics = new List<Image>();
            try
            {
                int want = Math.Min(PerPage, files.Count), start = (int)((long)page * PerPage % files.Count);
                // Er der et billede, der ikke kan læses, tages det næste i stedet
                for (int i = 0; i < Math.Min(files.Count, 40) && pics.Count < want; i++)
                {
                    var img = Load(files[(start + i) % files.Count], size.Width / 3);
                    if (img != null) pics.Add(img);
                }
                if (pics.Count == 0) return null;

                int rows = pics.Count < 4 ? 1 : 2, cols = (pics.Count + rows - 1) / rows, gap = Ui.U(12);
                float w = (size.Width - gap * (cols + 1f)) / cols, h = (size.Height - top - bottom - gap * (rows + 1f)) / rows;
                var bmp = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    Blur(g, pics[0], size);
                    for (int i = 0; i < pics.Count; i++)
                    {
                        int row = i / cols, inRow = Math.Min(cols, pics.Count - row * cols);
                        float left = (size.Width - inRow * w - (inRow - 1) * gap) / 2;
                        Put(g, pics[i], new RectangleF(left + i % cols * (w + gap), top + gap + row * (h + gap), w, h));
                    }
                }
                return bmp;
            }
            finally { foreach (var p in pics) p.Dispose(); }
        }

        static Image Load(string file, int size)
        {
            try
            {
                var small = Icons.Thumbnail(file, size);
                if (Math.Max(small.Width, small.Height) >= size / 2) return small;
                small.Dispose();
            }
            catch { }
            try
            {
                using (var img = Image.FromStream(new MemoryStream(File.ReadAllBytes(file))))
                {
                    float k = Math.Min(1f, (float)size * 1.5f / Math.Max(img.Width, img.Height));
                    var bmp = new Bitmap(Math.Max(1, (int)(img.Width * k)), Math.Max(1, (int)(img.Height * k)), PixelFormat.Format32bppPArgb);
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(img, 0, 0, bmp.Width, bmp.Height);
                    }
                    // Telefoner gemmer ofte billedet liggende sammen med en besked om, hvordan det skal vendes
                    if (img.PropertyIdList.Contains(0x112))
                        switch (img.GetPropertyItem(0x112).Value[0])
                        {
                            case 3: bmp.RotateFlip(RotateFlipType.Rotate180FlipNone); break;
                            case 6: bmp.RotateFlip(RotateFlipType.Rotate90FlipNone); break;
                            case 8: bmp.RotateFlip(RotateFlipType.Rotate270FlipNone); break;
                        }
                    return bmp;
                }
            }
            catch { return null; }
        }

        static Bitmap Resize(Image img, int w, int h)
        {
            var b = new Bitmap(w, h);
            using (var g = Graphics.FromImage(b)) { g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.DrawImage(img, -1, -1, w + 2, h + 2); }
            return b;
        }

        // Et stærkt sløret og mørkt udsnit bag billederne
        static void Blur(Graphics g, Image img, Size size)
        {
            // Gøres større i flere trin, så overgangene bliver bløde
            var now = Resize(img, 12, 7);
            foreach (int w in new[] { 24, 48, 96, 192, 384 }) { var next = Resize(now, w, w * 9 / 16); now.Dispose(); now = next; }
            using (now) g.DrawImage(now, -size.Width / 8, -size.Height / 8, size.Width * 5 / 4, size.Height * 5 / 4);
            using (var b = new SolidBrush(Color.FromArgb(130, 0, 0, 0))) g.FillRectangle(b, 0, 0, size.Width, size.Height);
        }

        // Fylder feltet ud. På høje billeder beholdes mest af toppen, for der er ansigterne som regel.
        static void Put(Graphics g, Image img, RectangleF r)
        {
            float k = Math.Max(r.Width / img.Width, r.Height / img.Height), w = img.Width * k, h = img.Height * k;
            using (var path = Ui.Round(r, Ui.U(14)))
            using (var brush = new TextureBrush(img, WrapMode.Clamp))
            {
                brush.TranslateTransform(r.X - (w - r.Width) / 2, r.Y - (h - r.Height) * 0.3f);
                brush.ScaleTransform(k, k);
                g.FillPath(brush, path);
            }
        }
    }

    // Steder fra hele verden: de samme billeder som Windows-spotlight, med navn og et link til at læse mere.
    // Hentes fra Microsoft, fire ad gangen, og gemmes, så de også kan vises uden net.
    static class Spotlight
    {
        public const string Choice = "spotlight:";
        const string Source = "https://fd.api.iris.microsoft.com/v4/api/selection?&placement=88000820&bcnt=4&fmt=json&country={0}&locale={1}";
        const int Keep = 24;
        static readonly string Dir = Path.Combine(Store.Dir, "Steder");
        static readonly string ListFile = Path.Combine(Dir, "steder.txt");
        static DateTime lastTry = DateTime.MinValue;

        public class Place { public string File, Title, Credit, Link; }

        static List<Place> Load()
        {
            try
            {
                return System.IO.File.ReadAllLines(ListFile, Encoding.UTF8).Select(l => l.Split('\t')).Where(p => p.Length == 4)
                    .Select(p => new Place { File = Path.Combine(Dir, p[0]), Title = p[1], Credit = p[2], Link = p[3] })
                    .Where(p => System.IO.File.Exists(p.File)).ToList();
            }
            catch { return new List<Place>(); }
        }

        public static Place Now(int page)
        {
            var all = Load();
            return all.Count == 0 ? null : all[page % all.Count];
        }

        // Henter nye billeder hver sjette time. done kaldes kun, når der er prøvet, og fortæller, om det gik godt.
        public static void Refresh(Control ui, Action<bool> done)
        {
            bool have = Load().Count > 0;
            if (DateTime.UtcNow - lastTry < TimeSpan.FromMinutes(10)) return;
            try { if (have && DateTime.UtcNow - System.IO.File.GetLastWriteTimeUtc(ListFile) < TimeSpan.FromHours(6)) return; } catch { }
            lastTry = DateTime.UtcNow;
            string culture = L.Culture.Name;
            ThreadPool.QueueUserWorkItem(x =>
            {
                bool ok = false;
                try { ok = Fetch(culture); } catch { }
                try { ui.BeginInvoke((MethodInvoker)delegate { done(ok); }); }
                catch (InvalidOperationException) { }
            });
        }

        public static void RetryNow() { lastTry = DateTime.MinValue; }

        static bool Fetch(string culture)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;     // TLS 1.2
            Directory.CreateDirectory(Dir);
            var fresh = new List<Place>();
            var json = new System.Web.Script.Serialization.JavaScriptSerializer();
            string text;
            using (var c = new SiteIcon.Client()) text = Encoding.UTF8.GetString(c.DownloadData(string.Format(Source, culture.Substring(culture.Length - 2), culture)));
            foreach (var item in (System.Collections.IEnumerable)Get(json.DeserializeObject(text), "batchrsp", "items"))
                try
                {
                    // Hvert billede er selv en JSON-tekst inde i svaret
                    var ad = Get(json.DeserializeObject((string)Get(item, "item")), "ad");
                    var image = new Uri((string)Get(ad, "landscapeImage", "asset"));
                    var link = new Uri(((string)Get(ad, "ctaUri")).Replace("microsoft-edge:", ""));
                    if (image.Scheme != Uri.UriSchemeHttps || link.Scheme != Uri.UriSchemeHttps) continue;

                    // Navnet på brugerens sprog står i linkets søgeord; ellers bruges den engelske tekst
                    var q = Regex.Match(link.Query, "[?&]q=([^&]+)");
                    string title = q.Success ? Uri.UnescapeDataString(q.Groups[1].Value.Replace('+', ' ')) : Line((string)Get(ad, "iconHoverText"));
                    string name = Regex.Replace(Path.GetFileName(image.AbsolutePath), "[^A-Za-z0-9._-]", "_"), file = Path.Combine(Dir, name);
                    if (!System.IO.File.Exists(file))
                    {
                        byte[] data;
                        using (var c = new SiteIcon.Client()) data = c.DownloadData(image);
                        using (Image.FromStream(new MemoryStream(data))) { }      // fejler, hvis det ikke er et billede
                        System.IO.File.WriteAllBytes(file, data);
                    }
                    fresh.Add(new Place { File = file, Title = Clean(title), Credit = Clean((string)Get(ad, "copyright")), Link = link.AbsoluteUri });
                }
                catch { }
            if (fresh.Count == 0) return false;

            var all = fresh.Concat(Load().Where(o => !fresh.Any(f => f.File == o.File))).Take(Keep).ToList();
            System.IO.File.WriteAllLines(ListFile, all.Select(p => Path.GetFileName(p.File) + "\t" + p.Title + "\t" + p.Credit + "\t" + p.Link).ToArray(), new UTF8Encoding(false));
            foreach (var f in Directory.GetFiles(Dir)) if (f != ListFile && !all.Any(p => p.File == f)) try { System.IO.File.Delete(f); } catch { }
            return true;
        }

        static object Get(object o, params string[] path)
        {
            foreach (var p in path) o = ((Dictionary<string, object>)o)[p];
            return o;
        }

        static string Line(string s) { return (s ?? "").Split('\r', '\n')[0]; }
        static string Clean(string s) { return Regex.Replace(s ?? "", "\\s+", " ").Trim(); }
    }

    // Ser efter en ny version i repoet. Versionen læses direkte i kildefilen på main,
    // så den altid passer til det, Opdater.bat henter. Uden net, eller hvis repoet er privat, sker der intet.
    static class Updates
    {
        const string Source = "https://raw.githubusercontent.com/kennethhandersen/easydesktop/main/EasyDesktop.cs";
        static Version latest;

        // Den nye version, eller null hvis der ikke er en
        public static string Newer { get { return latest != null && latest > new Version(Program.Version) ? latest.ToString() : null; } }
        public static bool Checked { get { return latest != null; } }

        public static void Check(Control ui, Action done)
        {
            ThreadPool.QueueUserWorkItem(x =>
            {
                try
                {
                    ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;     // TLS 1.2
                    string code;
                    using (var c = new SiteIcon.Client()) code = c.DownloadString(Source);
                    var m = Regex.Match(code, "const string Version = \"([0-9.]+)\"");
                    if (!m.Success) return;
                    latest = new Version(m.Groups[1].Value);
                    ui.BeginInvoke((MethodInvoker)delegate { done(); });
                }
                catch { }
            });
        }
    }

    static class Store
    {
        public static readonly string Dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "EasyDesktop");
        static readonly string ListFile = Path.Combine(Dir, "genveje.txt");
        static readonly string SettingsFile = Path.Combine(Dir, "indstillinger.txt");
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        static readonly string CopyDir = Path.Combine(Dir, "Kopier");
        const string First = "# EasyDesktop", Last = "# slut";
        const int MaxCopies = 30;

        public static int TileSize;         // 0 lille, 1 mellem, 2 stor
        public static bool Dark, FullScreen;
        public static string PictureFolder = "";    // en mappe, der laves collager af
        public static string Lang = "";     // tom = samme sprog som Windows

        // Pinkode til Tilpas og til at lukke programmet: "salt:kontroltal", tom = ingen. Ligger i sin egen fil, så den ikke kommer med i en backup.
        // Er koden glemt, slettes pin.txt. Den beskytter mod uheld og nysgerrighed, ikke mod en, der vil ind.
        public static string Pin = "";
        static readonly string PinFile = Path.Combine(Dir, "pin.txt");

        static string PinSum(string code, byte[] salt)
        {
            using (var d = new System.Security.Cryptography.Rfc2898DeriveBytes(code, salt, 20000)) return Convert.ToBase64String(d.GetBytes(20));
        }

        public static void SetPin(string code)
        {
            var salt = new byte[16];
            using (var r = System.Security.Cryptography.RandomNumberGenerator.Create()) r.GetBytes(salt);
            Pin = Convert.ToBase64String(salt) + ":" + PinSum(code, salt);
        }

        public static bool IsPin(string code)
        {
            var p = Pin.Split(':');
            try { return p.Length == 2 && PinSum(code, Convert.FromBase64String(p[0])) == p[1]; }
            catch (FormatException) { return false; }
        }
        public static bool IsNew { get { return !File.Exists(ListFile) && Copies().Length == 0; } }

        public static List<Shortcut> Load()
        {
            TileSize = 1; Dark = false; FullScreen = true; Lang = ""; PictureFolder = "";
            try
            {
                if (File.Exists(SettingsFile))
                    foreach (var line in File.ReadAllLines(SettingsFile, Encoding.UTF8))
                    {
                        int n;
                        if (line.StartsWith("stoerrelse=") && int.TryParse(line.Substring(11), out n)) TileSize = Math.Max(0, Math.Min(2, n));
                        if (line.StartsWith("moerk=")) Dark = line.Substring(6) == "1";
                        if (line.StartsWith("fuldskaerm=")) FullScreen = line.Substring(11) == "1";
                        if (line.StartsWith("mappe=")) PictureFolder = line.Substring(6).Trim().Replace("windows:", Spotlight.Choice);     // "windows:" er fra 1.8
                        if (line.StartsWith("sprog=")) Lang = line.Substring(6).Trim();
                    }
            }
            catch { }
            L.Use(Lang);
            try { Pin = File.Exists(PinFile) ? File.ReadAllText(PinFile).Trim() : ""; } catch { }

            // Mangler filen, eller er den ødelagt, bruges den nyeste kopi, der er hel
            var list = Read(ListFile);
            if (list != null) return list;
            foreach (var copy in Copies())
            {
                list = Read(copy);
                if (list != null) return list;
            }
            return new List<Shortcut>
            {
                new Shortcut("web", L.T("Internet"), L.Code == "da" ? "https://www.google.dk" : "https://www.google.com"),
                Outlook.Default(),
                new Shortcut("mappe", L.T("Billeder"), "shell:My Pictures"),
                new Shortcut("mappe", L.T("Dokumenter"), "shell:Personal")
            };
        }

        // Giver null, hvis filen ikke er hel: første og sidste linje skal være der
        public static List<Shortcut> Read(string file)
        {
            try
            {
                var lines = File.ReadAllLines(file, Encoding.UTF8);
                if (lines.Length < 2 || lines[0] != First || lines[lines.Length - 1] != Last) return null;
                // En linje med et fjerde felt hører til i gruppen lige ovenover
                var list = new List<Shortcut>();
                foreach (var line in lines)
                {
                    var p = line.Split('\t');
                    if (p.Length != 3 && p.Length != 4) continue;
                    var s = new Shortcut(p[0], p[1], p[2]);
                    bool inside = p.Length == 4 && !s.IsGroup && list.Count > 0 && list[list.Count - 1].IsGroup;
                    if (inside) list[list.Count - 1].Children.Add(s); else list.Add(s);
                }
                return list;
            }
            catch { return null; }
        }

        // Nyeste først
        public static string[] Copies()
        {
            try { return Directory.GetFiles(CopyDir, "genveje *.txt").OrderByDescending(f => f, StringComparer.Ordinal).ToArray(); }
            catch { return new string[0]; }
        }

        public static bool Save(List<Shortcut> list)
        {
            try
            {
                Directory.CreateDirectory(CopyDir);
                foreach (var s in Shortcut.Flat(list)) OwnIcon.Commit(s);
                var lines = new List<string> { First };
                foreach (var s in list)
                {
                    lines.Add(s.Kind + "\t" + Clean(s.Name) + "\t" + Clean(s.Target));
                    lines.AddRange(s.Children.Select(c => c.Kind + "\t" + Clean(c.Name) + "\t" + Clean(c.Target) + "\ti gruppen"));
                }
                lines.Add(Last);

                // Kopien først, og kun når noget er ændret. De ældste ryddes væk.
                var old = Copies();
                if (old.Length == 0 || !File.ReadAllLines(old[0], Encoding.UTF8).SequenceEqual(lines))
                {
                    File.WriteAllLines(Path.Combine(CopyDir, "genveje " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture) + ".txt"),
                        lines.ToArray(), new UTF8Encoding(false));
                    foreach (var f in Copies().Skip(MaxCopies)) File.Delete(f);
                }

                string temp = ListFile + ".ny";
                File.WriteAllLines(temp, lines.ToArray(), new UTF8Encoding(false));
                if (File.Exists(ListFile)) File.Delete(ListFile);
                File.Move(temp, ListFile);
                File.WriteAllText(SettingsFile, "stoerrelse=" + TileSize + "\r\nmoerk=" + (Dark ? "1" : "0") +
                    "\r\nfuldskaerm=" + (FullScreen ? "1" : "0") + "\r\nsprog=" + Lang + "\r\nmappe=" + PictureFolder + "\r\n", new UTF8Encoding(false));
                if (Pin != "") File.WriteAllText(PinFile, Pin); else File.Delete(PinFile);
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(L.T("Ændringen kunne ikke gemmes.\n\n") + ex.Message, "EasyDesktop");
                return false;
            }
        }

        // Egne billeder først, ellers background.png/jpg ved siden af programmet
        static readonly string PictureDir = Path.Combine(Dir, "Baggrunde");
        static readonly string OldPicture = Path.Combine(Dir, "baggrund.img");      // fra version 1.0

        static string[] PictureFiles()
        {
            try
            {
                if (Directory.Exists(PictureDir))
                {
                    var own = Directory.GetFiles(PictureDir).OrderBy(f => f, StringComparer.Ordinal).ToArray();
                    if (own.Length > 0) return own;
                }
            }
            catch { }
            return new[] { OldPicture, Path.Combine(Application.StartupPath, "background.png"), Path.Combine(Application.StartupPath, "background.jpg") }
                .Where(File.Exists).Take(1).ToArray();
        }

        // Der begyndes altid med det første billede (efter filnavn). Er der flere, skiftes der, hver gang klokken er hel.
        static DateTime pictureStart = DateTime.UtcNow;
        public static int PictureStep { get { return Math.Max(0, (int)(DateTime.UtcNow.Ticks / TimeSpan.TicksPerHour - pictureStart.Ticks / TimeSpan.TicksPerHour)); } }
        public static void RestartPictures() { pictureStart = DateTime.UtcNow; }

        public static string PictureNow()
        {
            var files = PictureFiles();
            if (files.Length == 0) return "";
            return files[PictureStep % files.Length];
        }

        public static Image LoadPicture(string file)
        {
            // Indlæs via hukommelse, så filen ikke bliver låst
            try { return file == "" ? null : Image.FromStream(new MemoryStream(File.ReadAllBytes(file))); }
            catch { return null; }
        }

        // Kopierer billederne, så de bliver, selv om originalerne flyttes
        public static void SetPictures(string[] files)
        {
            files = files.OrderBy(f => Path.GetFileName(f), StringComparer.CurrentCultureIgnoreCase).ToArray();
            string temp = PictureDir + ".ny";
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
            Directory.CreateDirectory(temp);
            for (int i = 0; i < files.Length; i++)
            {
                using (Image.FromFile(files[i])) { }      // fejler, hvis det ikke er et billede
                File.Copy(files[i], Path.Combine(temp, i.ToString("000") + Path.GetExtension(files[i])));
            }
            if (Directory.Exists(PictureDir)) Directory.Delete(PictureDir, true);
            Directory.Move(temp, PictureDir);
            File.Delete(OldPicture);
        }

        static string Clean(string s) { return s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim(); }

        // Behold en kopi af genvejsfiler, så de virker, selv om skrivebordet ryddes
        public static string Keep(string file)
        {
            string ext = Path.GetExtension(file).ToLowerInvariant();
            if (ext != ".lnk" && ext != ".url") return file;
            string dir = Path.Combine(Dir, "Genveje");
            Directory.CreateDirectory(dir);
            string copy = Path.Combine(dir, Path.GetFileName(file));
            if (string.Equals(copy, file, StringComparison.OrdinalIgnoreCase)) return file;
            for (int n = 2; File.Exists(copy); n++)
                copy = Path.Combine(dir, Path.GetFileNameWithoutExtension(file) + " " + n + ext);
            File.Copy(file, copy);
            return copy;
        }

        // ---------- Backup: alt i én zip-fil, som også kan hentes på en anden pc ----------

        static readonly string[] BackupDirs = { "Baggrunde", "Ikoner", "Genveje" };

        public static void Backup(string file)
        {
            string temp = file + ".ny";
            using (var zip = new ZipArchive(File.Create(temp), ZipArchiveMode.Create))
            {
                foreach (var f in new[] { ListFile, SettingsFile }) if (File.Exists(f)) Put(zip, f, Path.GetFileName(f));
                foreach (var d in BackupDirs)
                    if (Directory.Exists(Path.Combine(Dir, d)))
                        foreach (var f in Directory.GetFiles(Path.Combine(Dir, d))) Put(zip, f, d + "/" + Path.GetFileName(f));
                if (File.Exists(OldPicture)) Put(zip, OldPicture, "Baggrunde/000.jpg");
            }
            if (File.Exists(file)) File.Delete(file);
            File.Move(temp, file);
        }

        static void Put(ZipArchive zip, string file, string name)
        {
            using (var to = zip.CreateEntry(name).Open()) { var b = File.ReadAllBytes(file); to.Write(b, 0, b.Length); }
        }

        // Henter en backup (zip) eller bare en liste med genveje (txt). Giver false, hvis filen ikke er en af delene.
        public static bool Restore(string file)
        {
            bool zipped = Path.GetExtension(file).ToLowerInvariant() == ".zip";
            string temp = Path.Combine(Dir, "Henter");
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
            Directory.CreateDirectory(temp);
            try
            {
                // Pak først ud ved siden af, og tag kun de filer og mapper, der hører til
                if (!zipped) File.Copy(file, Path.Combine(temp, "genveje.txt"));
                else using (var zip = new ZipArchive(File.OpenRead(file), ZipArchiveMode.Read))
                    foreach (var e in zip.Entries)
                    {
                        var part = e.FullName.Replace('\\', '/').Split('/');
                        string to = null;
                        if (part.Length == 1 && (part[0] == "genveje.txt" || part[0] == "indstillinger.txt")) to = Path.Combine(temp, part[0]);
                        if (part.Length == 2 && BackupDirs.Contains(part[0]) && part[1] != "" && part[1] == Path.GetFileName(part[1]) && part[1] != "..")
                            to = Path.Combine(temp, part[0], part[1]);
                        if (to == null) continue;
                        Directory.CreateDirectory(Path.GetDirectoryName(to));
                        using (var from = e.Open()) using (var o = File.Create(to)) from.CopyTo(o);
                    }

                var list = Read(Path.Combine(temp, "genveje.txt"));
                if (list == null) return false;

                // Kopierede genvejsfiler ligger i en anden brugers mappe, hvis backuppen er fra en anden pc
                foreach (var s in Shortcut.Flat(list))
                {
                    var m = Regex.Match(s.Target, @"\\EasyDesktop\\Genveje\\([^\\]+)$");
                    if (m.Success) s.Target = Path.Combine(Dir, "Genveje", m.Groups[1].Value);
                }
                if (zipped)
                {
                    foreach (var d in BackupDirs)
                    {
                        string from = Path.Combine(temp, d), to = Path.Combine(Dir, d);
                        if (d != "Genveje" && Directory.Exists(to)) Directory.Delete(to, true);     // gamle kopier bruger stadig filerne i Genveje
                        if (!Directory.Exists(from)) continue;
                        Directory.CreateDirectory(to);
                        foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
                    }
                    File.Delete(OldPicture);
                    string settings = Path.Combine(temp, "indstillinger.txt");
                    if (File.Exists(settings)) { File.Copy(settings, SettingsFile, true); Load(); }
                }
                return Save(list);
            }
            finally { Directory.Delete(temp, true); }
        }

        public static bool AutoStart
        {
            get
            {
                try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("EasyDesktop") != null; }
                catch { return false; }
            }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                    if (value) k.SetValue("EasyDesktop", "\"" + Application.ExecutablePath + "\"");
                    else k.DeleteValue("EasyDesktop", false);
            }
        }
    }

    // =====================================================================
    //  Udseende
    // =====================================================================
    static class Ui
    {
        public static Color Bg, Card, Hover, Border, Txt, Dim, Accent;
        static readonly float Scale;

        static Ui()
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) Scale = g.DpiX / 96f;
        }

        public static int U(int px) { return (int)Math.Round(px * Scale); }

        public static void Use(bool dark)
        {
            Bg = dark ? Color.FromArgb(19, 25, 34) : Color.FromArgb(232, 238, 244);
            Card = dark ? Color.FromArgb(36, 45, 58) : Color.White;
            Hover = dark ? Color.FromArgb(47, 60, 78) : Color.FromArgb(246, 250, 255);
            Border = dark ? Color.FromArgb(66, 80, 99) : Color.FromArgb(198, 208, 219);
            Txt = dark ? Color.FromArgb(244, 247, 250) : Color.FromArgb(22, 32, 44);
            Dim = dark ? Color.FromArgb(178, 190, 204) : Color.FromArgb(76, 90, 106);
            Accent = dark ? Color.FromArgb(92, 170, 255) : Color.FromArgb(0, 92, 184);
        }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // Baggrunden skaleres én gang; alle dele af vinduet tegner deres eget udsnit af den
        static Bitmap back;
        static Form backForm;

        public static void MakeBack(Form f, Image picture, int header)
        {
            if (back != null) back.Dispose();
            back = null;
            backForm = f;
            if (picture == null || f.ClientSize.Width < 1 || f.ClientSize.Height < 1) return;
            int w = f.ClientSize.Width, h = f.ClientSize.Height;
            back = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            float k = Math.Max((float)w / picture.Width, (float)h / picture.Height);
            using (var g = Graphics.FromImage(back))
            using (var b = new SolidBrush(Color.FromArgb(215, Bg)))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(picture, (w - picture.Width * k) / 2, (h - picture.Height * k) / 2, picture.Width * k, picture.Height * k);
                g.FillRectangle(b, 0, 0, w, header);    // så ur og knapper altid kan læses
            }
        }

        public static bool HasBack { get { return back != null; } }

        public static void PaintBack(Graphics g, Control c)
        {
            if (back == null || c.FindForm() != backForm) { g.Clear(Bg); return; }
            int x = 0, y = 0;
            for (var p = c; p != null && p != backForm; p = p.Parent) { x += p.Left; y += p.Top; }
            g.DrawImage(back, new Rectangle(0, 0, c.Width, c.Height), new Rectangle(x, y, c.Width, c.Height), GraphicsUnit.Pixel);
        }

        public static void Box(Graphics g, Rectangle r, int radius, Color fill, Color line, float width)
        {
            using (var p = Round(new RectangleF(r.X + 1, r.Y + 1, r.Width - 3, r.Height - 3), U(radius)))
            using (var b = new SolidBrush(fill))
            using (var pen = new Pen(line, width * Scale))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
            }
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public static void Title(Form f)
        {
            try { int on = Store.Dark ? 1 : 0; DwmSetWindowAttribute(f.Handle, 20, ref on, 4); } catch { }
        }
    }

    class BackPanel : Panel
    {
        public BackPanel() { DoubleBuffered = true; ResizeRedraw = true; }
        protected override void OnPaintBackground(PaintEventArgs e) { Ui.PaintBack(e.Graphics, this); }
    }

    class BackFlow : FlowLayoutPanel
    {
        public BackFlow() { DoubleBuffered = true; ResizeRedraw = true; }
        protected override void OnPaintBackground(PaintEventArgs e) { Ui.PaintBack(e.Graphics, this); }
    }

    // Nogle programmer starter først en lille opstarter, som så åbner det rigtige vindue (fx spil).
    // Det må Windows ikke altid lægge forrest, og så havner det bag EasyDesktop. Her hentes det frem.
    static class Front
    {
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);

        static Timer timer;
        static DateTime until;
        static HashSet<IntPtr> known;

        // Almindelige vinduer: synlige, med titel og ikke hjælpevinduer eller skjulte apps
        static HashSet<IntPtr> Windows()
        {
            var found = new HashSet<IntPtr>();
            EnumWindows((h, l) =>
            {
                int hidden;
                if (IsWindowVisible(h) && !IsIconic(h) && GetWindow(h, 4) == IntPtr.Zero && GetWindowTextLength(h) > 0 && (GetWindowLong(h, -20) & 0x08000080) == 0
                    && (DwmGetWindowAttribute(h, 14, out hidden, 4) != 0 || hidden == 0)) found.Add(h);
                return true;
            }, IntPtr.Zero);
            return found;
        }

        // Kaldes, når der er klikket på et felt. Kun vinduer, der åbner i de næste tre minutter, hentes frem,
        // og kun mens EasyDesktop selv er forrest, så et vindue aldrig lægger sig over noget, der er i brug.
        public static void Follow(Form form)
        {
            try
            {
                AllowSetForegroundWindow(-1);
                known = Windows();
                until = DateTime.UtcNow.AddMinutes(3);
                if (timer == null)
                {
                    timer = new Timer { Interval = 500 };
                    timer.Tick += (s, e) =>
                    {
                        if (DateTime.UtcNow > until) { timer.Stop(); return; }
                        try
                        {
                            var now = Windows();
                            var fresh = now.FirstOrDefault(h => !known.Contains(h));
                            known = now;
                            if (fresh != IntPtr.Zero && form.IsHandleCreated && GetForegroundWindow() == form.Handle) SetForegroundWindow(fresh);
                        }
                        catch { timer.Stop(); }
                    };
                }
                timer.Start();
            }
            catch { }
        }
    }

    // Sluk og genstart. Venter Windows på at gøre en opdatering færdig, kommer den med.
    static class Power
    {
        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct Privilege { public int Count; public long Luid; public int Attr; }
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr process, int access, out IntPtr token);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool LookupPrivilegeValue(string system, string name, out long luid);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool AdjustTokenPrivileges(IntPtr token, bool all, ref Privilege p, int size, IntPtr old, IntPtr oldSize);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern uint InitiateShutdown(string machine, string message, int seconds, int flags, uint reason);

        // Windows laver de her nøgler, når en opdatering mangler en genstart. De læses kun.
        public static bool UpdateReady
        {
            get
            {
                try
                {
                    using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                        foreach (string name in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired",
                                                        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending" })
                            using (var k = root.OpenSubKey(name)) if (k != null) return true;
                }
                catch { }
                return false;
            }
        }

        public static void Off(bool restart, bool update)
        {
            if (update && WithUpdate(restart)) return;
            Process.Start(new ProcessStartInfo("shutdown.exe", (restart ? "/r" : "/s") + " /t 0") { UseShellExecute = false, CreateNoWindow = true });
        }

        static bool WithUpdate(bool restart)
        {
            try
            {
                IntPtr token;
                if (!OpenProcessToken(GetCurrentProcess(), 0x28, out token)) return false;      // ret og læs rettigheder
                try
                {
                    var p = new Privilege { Count = 1, Attr = 2 };
                    if (!LookupPrivilegeValue(null, "SeShutdownPrivilege", out p.Luid)) return false;
                    AdjustTokenPrivileges(token, false, ref p, 0, IntPtr.Zero, IntPtr.Zero);
                }
                finally { CloseHandle(token); }
                // 0x40 = installér opdateringer, 4 = genstart, 8 = sluk. Årsagen er "planlagt".
                return InitiateShutdown(null, null, 0, 0x40 | (restart ? 4 : 8), 0x80000000) == 0;
            }
            catch { return false; }
        }
    }

    class Btn : Button
    {
        bool over;
        public bool Main;

        public Btn(string text, EventHandler click)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            Text = text;
            Font = new Font("Segoe UI", 12f);
            Cursor = Cursors.Hand;
            Margin = new Padding(0, 0, Ui.U(8), Ui.U(8));
            Fit();
            TextChanged += (s, e) => Fit();
            MouseEnter += (s, e) => { over = true; Invalidate(); };
            MouseLeave += (s, e) => { over = false; Invalidate(); };
            if (click != null) Click += click;
        }

        // I hovedvinduet må mellemrum og Enter ikke ramme en knap ved et uheld
        public Btn NoFocus() { SetStyle(ControlStyles.Selectable, false); TabStop = false; return this; }

        void Fit()
        {
            Size = new Size(TextRenderer.MeasureText(Text, Font).Width + Ui.U(28), Ui.U(44));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.PaintBack(g, this);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Ui.Box(g, ClientRectangle, 10, Main ? Ui.Accent : over ? Ui.Hover : Ui.Card,
                over || Focused ? Ui.Accent : Main ? Ui.Accent : Ui.Border, over || Focused ? 2 : 1);
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, Main ? (Store.Dark ? Color.Black : Color.White) : Ui.Txt,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    // =====================================================================
    //  Ikoner - det samme store ikon, som Windows selv viser
    // =====================================================================
    static class Icons
    {
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int W, H; }

        [StructLayout(LayoutKind.Sequential)]
        struct BITMAP { public int Type, Width, Height, WidthBytes; public short Planes, BitsPixel; public IntPtr Bits; }

        [StructLayout(LayoutKind.Sequential)]
        struct BITMAPINFO
        {
            public int Size, Width, Height; public short Planes, BitCount;
            public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant, Colors;
        }

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory
        {
            [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr bitmap);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string path, IntPtr ctx, ref Guid iid,
            [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
        [DllImport("gdi32.dll")] static extern int GetObject(IntPtr h, int size, out BITMAP bm);
        [DllImport("gdi32.dll")]
        static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint start, uint lines, byte[] bits, ref BITMAPINFO info, uint usage);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);

        static readonly Color[] Colors =
        {
            Color.FromArgb(0, 92, 184), Color.FromArgb(190, 58, 38), Color.FromArgb(22, 122, 76),
            Color.FromArgb(124, 66, 168), Color.FromArgb(176, 88, 0), Color.FromArgb(0, 118, 132)
        };

        public static Image Get(Shortcut s, int size)
        {
            string own = s.NewIcon ?? OwnIcon.Find(s.Name);
            if (!string.IsNullOrEmpty(own))
                try { using (var img = OwnIcon.Load(own)) return Fit(img, size); } catch { }

            // Feltet "Internet" får browserens eget ikon, andre hjemmesider deres logo
            string path = s.Kind == "mail" ? Outlook.Find() : s.Kind != "web" ? s.ShellPath : s.Name == "Internet" ? Browser.Exe() : null;
            if (path != null)
                try { return FromShell(path, size); } catch { }
            if (s.Kind == "web" && s.Name != "Internet")
                using (var logo = SiteIcon.Cached(s.Target))
                    if (logo != null) return Fit(logo, size);
            return Letter(s, size);
        }

        // Windows' eget miniaturebillede: hurtigt, vendt rigtigt, og kan også vise iPhone-billeder, hvis Windows kan
        public static Image Thumbnail(string file, int size) { return FromShell(file, size, 9); }     // 8 = kun miniature, 1 = må være større

        static Image FromShell(string path, int size) { return FromShell(path, size, 4); }    // 4 = kun ikon

        static Image FromShell(string path, int size, int flags)
        {
            var iid = typeof(IShellItemImageFactory).GUID;
            IShellItemImageFactory item;
            SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out item);
            IntPtr h;
            int hr = item.GetImage(new SIZE { W = size, H = size }, flags, out h);
            Marshal.ReleaseComObject(item);
            if (hr != 0) throw new Exception("Intet ikon");
            try
            {
                BITMAP bm;
                GetObject(h, Marshal.SizeOf(typeof(BITMAP)), out bm);
                int w = bm.Width, ht = Math.Abs(bm.Height);
                var info = new BITMAPINFO { Size = 40, Width = w, Height = -ht, Planes = 1, BitCount = 32 };
                var bits = new byte[w * ht * 4];
                IntPtr dc = GetDC(IntPtr.Zero);
                int lines = GetDIBits(dc, h, 0, (uint)ht, bits, ref info, 0);
                ReleaseDC(IntPtr.Zero, dc);
                if (lines == 0) throw new Exception("Intet ikon");

                // Gamle ikoner har ingen gennemsigtighed; vis dem som helt dækkende
                bool alpha = false;
                for (int i = 3; i < bits.Length && !alpha; i += 4) alpha = bits[i] != 0;
                if (!alpha) for (int i = 3; i < bits.Length; i += 4) bits[i] = 255;

                // Windows leverer farverne enten ganget med gennemsigtigheden eller ej. Er en farve
                // større end gennemsigtigheden, er de ikke ganget; ellers bliver kanterne takkede.
                var format = PixelFormat.Format32bppPArgb;
                for (int i = 0; i < bits.Length; i += 4)
                    if (bits[i] > bits[i + 3] || bits[i + 1] > bits[i + 3] || bits[i + 2] > bits[i + 3]) { format = PixelFormat.Format32bppArgb; break; }

                var bmp = new Bitmap(w, ht, format);
                var d = bmp.LockBits(new Rectangle(0, 0, w, ht), ImageLockMode.WriteOnly, format);
                for (int y = 0; y < ht; y++) Marshal.Copy(bits, y * w * 4, new IntPtr(d.Scan0.ToInt64() + y * d.Stride), w * 4);
                bmp.UnlockBits(d);
                return bmp;
            }
            finally { DeleteObject(h); }
        }

        static Image Fit(Image img, int size)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            float k = Math.Min((float)size / img.Width, (float)size / img.Height), w = img.Width * k, h = img.Height * k;
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(img, (size - w) / 2, (size - h) / 2, w, h);
            }
            return bmp;
        }

        // Er der intet logo, vises en farvet cirkel med det første bogstav
        static Image Letter(Shortcut s, int size)
        {
            int sum = 0;
            foreach (char c in s.Target) sum = (sum * 31 + c) % 9973;
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            using (var b = new SolidBrush(Colors[sum % Colors.Length]))
            using (var f = new Font("Segoe UI", size * 0.5f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.FillEllipse(b, 1, 1, size - 3, size - 3);
                g.DrawString(s.Name.Length > 0 ? s.Name.Substring(0, 1).ToUpper() : "?", f, Brushes.White, new RectangleF(0, 0, size, size), sf);
            }
            return bmp;
        }
    }

    // =====================================================================
    //  Tavlen med de store felter
    // =====================================================================
    class Board : Control
    {
        public List<Shortcut> Items;
        public bool Editing;
        public event Action AddClicked;
        public event Action<Shortcut> EditClicked, RemoveClicked;

        public void Reset(List<Shortcut> items)
        {
            foreach (var s in Shortcut.Flat(Items)) if (s.Icon != null) { s.Icon.Dispose(); s.Icon = null; }
            Items = items;
            group = null;
            over = grabbed = -1;
            dragging = false;
        }

        Shortcut group;     // den gruppe, der er åbnet, så dens genveje vises store
        int over = -1, grabbed = -1;
        bool dragging;
        bool pressedOutside;
        DateTime groupOpened;
        Point down, mouse;
        readonly Timer feedback = new Timer { Interval = 300 };

        public Board(List<Shortcut> items)
        {
            Items = items;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            feedback.Tick += (s, e) =>
            {
                Invalidate();
                if (Shortcut.Flat(Items).Concat(Items.SelectMany(n => n.News)).Any(IsOpening) || (place != null && IsOpening(place))) return;
                feedback.Stop();
                CloseGroup();
            };
        }

        static bool IsOpening(Shortcut s) { return (DateTime.UtcNow - s.Opened).TotalSeconds < 2.5; }

        static int W { get { return Ui.U(new[] { 170, 220, 290 }[Store.TileSize]); } }
        int H { get { return Ui.U(new[] { 160, 205, 265 }[Store.TileSize]) + (Editing ? Ui.U(50) : 0); } }
        static int IconSize { get { return Ui.U(new[] { 64, 92, 128 }[Store.TileSize]); } }
        static int Gap { get { return Ui.U(20); } }

        int Count { get { return Items.Count + (Editing ? 1 : 0); } }
        int Columns { get { return Math.Max(1, (Width - Gap) / (W + Gap)); } }

        // Højden af én række felter til daglig
        public int RowHeight { get { return Ui.U(new[] { 160, 205, 265 }[Store.TileSize]) + Gap; } }

        public int NeededHeight { get { int rows, used; Slot(-1, out rows, out used); return Gap + rows * (H + Gap); } }

        // Nyheder og grupper med mere end 8 ikoner fylder to pladser
        int Span(int i) { return i < Items.Count && (Items[i].IsNews || Items[i].Children.Count > 8) ? Math.Min(2, Columns) : 1; }

        // Pladsen til felt i (X = kolonne, Y = række), og hvor mange rækker og kolonner der bruges i alt
        Point Slot(int i, out int rows, out int used)
        {
            int x = 0, y = 0;
            var found = Point.Empty;
            used = 1;
            for (int n = 0; n < Count; n++)
            {
                int span = Span(n);
                if (x + span > Columns) { x = 0; y++; }
                if (n == i) found = new Point(x, y);
                x += span;
                used = Math.Max(used, x);
            }
            rows = y + 1;
            return found;
        }

        public void LoadIcons()
        {
            foreach (var s in Shortcut.Flat(Items).Where(i => !i.IsNews))
            {
                if (s.Icon != null && s.Icon.Width == IconSize) continue;
                if (s.Icon != null) s.Icon.Dispose();
                s.Icon = Icons.Get(s, IconSize);
                if (s.Kind == "web" && s.Name != "Internet") FetchLogo(s);
            }
        }

        void FetchLogo(Shortcut s)
        {
            SiteIcon.Fetch(s.Target, () =>
            {
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        // Alle felter til samme side får logoet
                        foreach (var t in Shortcut.Flat(Items).Where(i => i.Kind == "web" && i.Icon != null)) { t.Icon.Dispose(); t.Icon = null; }
                        LoadIcons();
                        Invalidate();
                    });
                }
                catch (InvalidOperationException) { }    // vinduet er lukket eller ikke klar; logoet er gemt til næste gang
            });
        }

        Rectangle Cell(int i)
        {
            int rows, used;
            var at = Slot(i, out rows, out used);
            int left = (Width - used * (W + Gap) + Gap) / 2;
            // Med et billede bagved står felterne i bunden, så ansigter ikke bliver dækket
            int down = Ui.HasBack ? Math.Max(0, Height - Gap - rows * (H + Gap)) : 0;
            return new Rectangle(left + at.X * (W + Gap), down + Gap + at.Y * (H + Gap), Span(i) * (W + Gap) - Gap, H);
        }

        Rectangle EditBtn(Rectangle r) { return new Rectangle(r.X + Ui.U(10), r.Bottom - Ui.U(50), r.Width / 2 - Ui.U(14), Ui.U(40)); }
        Rectangle RemoveBtn(Rectangle r) { return new Rectangle(r.X + r.Width / 2 + Ui.U(4), r.Bottom - Ui.U(50), r.Width / 2 - Ui.U(14), Ui.U(40)); }

        // Navnet på stedet i baggrunden. Et klik åbner en side, hvor man kan læse mere.
        Shortcut place;
        string credit = "";
        bool overPlace;

        public void ShowPlace(Spotlight.Place p)
        {
            place = p == null ? null : new Shortcut("web", p.Title, p.Link);
            credit = p == null ? "" : p.Credit;
            Invalidate();
        }

        // Øverst til højre på billedet. Tom, når den ikke skal vises, eller hvis den ville dække et felt.
        Rectangle PlaceBox()
        {
            if (place == null || Editing || group != null || Parent == null) return Rectangle.Empty;
            int w = Math.Min(Ui.U(430), Width - 2 * Gap);
            var r = new Rectangle(Width - w - Ui.U(24), -Top + Ui.U(18), w, Ui.U(104));
            for (int i = 0; i < Count; i++) if (Cell(i).IntersectsWith(r)) return Rectangle.Empty;
            return r;
        }

        void PaintPlace(Graphics g)
        {
            var r = PlaceBox();
            if (r.IsEmpty) return;
            bool opening = IsOpening(place);
            Ui.Box(g, r, 14, Color.FromArgb(overPlace ? 255 : 225, Ui.Card), overPlace || opening ? Ui.Accent : Ui.Border, overPlace || opening ? 3 : 1);
            int x = r.X + Ui.U(16), w = r.Width - Ui.U(32);
            using (var big = new Font("Segoe UI", 14f, FontStyle.Bold))
            using (var mid = new Font("Segoe UI", 12f))
            using (var small = new Font("Segoe UI", 8.5f))
            {
                var how = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
                TextRenderer.DrawText(g, place.Name, big, new Rectangle(x, r.Y + Ui.U(8), w, Ui.U(34)), Ui.Txt, how);
                TextRenderer.DrawText(g, opening ? L.T("Åbner…") : L.T("Tryk her for at læse mere"), mid, new Rectangle(x, r.Y + Ui.U(42), w, Ui.U(28)), Ui.Accent, how);
                TextRenderer.DrawText(g, credit, small, new Rectangle(x, r.Y + Ui.U(72), w, Ui.U(22)), Ui.Dim, how);
            }
        }

        // Det, der vises i den åbne gruppe eller det åbne nyhedsfelt
        List<Shortcut> Shown { get { return group.IsNews ? group.News.Take(NewsRows).ToList() : group.Children; } }
        int NewsH { get { return Ui.U(72); } }
        int NewsRows { get { return Math.Max(1, (Parent.ClientSize.Height - Ui.U(60 + 76 + 24)) / NewsH); } }

        // En gruppe vises med fire i hver række. Felterne gøres lavere, hvis de ellers ikke kan være der.
        int GroupCols { get { return Math.Max(1, Math.Min(group.Children.Count, Math.Min(4, Columns))); } }
        int GroupRows { get { return Math.Max(1, (group.Children.Count + GroupCols - 1) / GroupCols); } }
        int GroupH { get { return Math.Max(Ui.U(110), Math.Min(H, (Parent.ClientSize.Height - Ui.U(60 + 72)) / GroupRows - Gap)); } }

        // Den åbne gruppe ligger i det, der kan ses af tavlen
        Rectangle GroupBox()
        {
            if (group.IsNews)
            {
                int nw = Math.Min(Width - 2 * Gap, Ui.U(1100)), nh = Ui.U(60 + 76) + Math.Max(1, Shown.Count) * NewsH;
                return new Rectangle((Width - nw) / 2, -Top + Math.Max(0, (Parent.ClientSize.Height - nh) / 2), nw, nh);
            }
            int w = GroupCols * (W + Gap) + Gap, h = Ui.U(60 + 66) + GroupRows * (GroupH + Gap), view = Parent.ClientSize.Height;
            return new Rectangle((Width - w) / 2, -Top + Math.Max(0, (view - h) / 2), w, h);
        }

        Rectangle GroupCell(int i)
        {
            var b = GroupBox();
            if (group.IsNews) return new Rectangle(b.X + Ui.U(16), b.Y + Ui.U(60) + i * NewsH, b.Width - Ui.U(32), NewsH - Ui.U(6));
            return new Rectangle(b.X + Gap + i % GroupCols * (W + Gap), b.Y + Ui.U(60) + i / GroupCols * (GroupH + Gap), W, GroupH);
        }

        Rectangle CloseBtn()
        {
            var b = GroupBox();
            return new Rectangle(b.X + (b.Width - Ui.U(170)) / 2, b.Bottom - Ui.U(66), Ui.U(170), Ui.U(50));
        }

        public bool CloseGroup()
        {
            if (group == null) return false;
            group = null;
            over = -1;
            Invalidate();
            return true;
        }

        int Hit(Point p)
        {
            if (group != null)
            {
                int n = Shown.Count;
                for (int i = 0; i < n; i++) if (GroupCell(i).Contains(p)) return i;
                return CloseBtn().Contains(p) ? n : -1;
            }
            for (int i = 0; i < Count; i++) if (Cell(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.PaintBack(g, this);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            for (int i = 0; i < Items.Count; i++)
                if (!(dragging && i == grabbed)) Tile(g, Items[i], Cell(i), group == null && i == over);

            if (Editing)
            {
                var r = Cell(Items.Count);
                Ui.Box(g, r, 18, Ui.Bg, over == Items.Count ? Ui.Accent : Ui.Dim, 2);
                int cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2 - Ui.U(18), a = Ui.U(24);
                using (var pen = new Pen(Ui.Accent, Ui.U(6)))
                {
                    g.DrawLine(pen, cx - a, cy, cx + a, cy);
                    g.DrawLine(pen, cx, cy - a, cx, cy + a);
                }
                Label(g, L.T("Tilføj"), new Rectangle(r.X, cy + a, r.Width, Ui.U(50)), Ui.Txt, 14f, FontStyle.Bold);
            }
            if (dragging && grabbed >= 0)
            {
                var r = Cell(grabbed);
                Tile(g, Items[grabbed], new Rectangle(mouse.X - r.Width / 2, mouse.Y - r.Height / 3, r.Width, r.Height), true);
            }
            if (!Editing && Items.Count == 0)
                Label(g, L.T("Tryk Ctrl+Shift+T for at tilføje genveje"), ClientRectangle, Ui.Dim, 16f, FontStyle.Regular);
            PaintPlace(g);
            if (group != null) PaintGroup(g);
        }

        void PaintGroup(Graphics g)
        {
            var r = GroupBox();
            using (var b = new SolidBrush(Color.FromArgb(150, 0, 0, 0))) g.FillRectangle(b, ClientRectangle);
            Ui.Box(g, r, 22, Ui.Bg, Ui.Border, 1);
            Label(g, group.Name, new Rectangle(r.X, r.Y, r.Width, Ui.U(60)), Ui.Txt, 20f, FontStyle.Bold);
            var shown = Shown;
            for (int i = 0; i < shown.Count; i++)
                if (group.IsNews) NewsLine(g, shown[i], GroupCell(i), i == over);
                else Tile(g, shown[i], GroupCell(i), i == over);
            PaintClose(g);
        }

        void PaintClose(Graphics g)
        {
            var c = CloseBtn();
            Ui.Box(g, c, 10, Ui.Card, over == Shown.Count ? Ui.Accent : Ui.Border, over == Shown.Count ? 3 : 1);
            Label(g, L.T("Tilbage"), c, Ui.Txt, 14f, FontStyle.Regular);
        }

        // En overskrift i et nyhedsfelt
        Rectangle NewsRow(Rectangle r, int i)
        {
            int head = Ui.U(new[] { 30, 36, 44 }[Store.TileSize]), h = (r.Height - (Editing ? Ui.U(50) : 0) - head - Ui.U(8)) / 3;
            return new Rectangle(r.X + Ui.U(8), r.Y + head + i * h, r.Width - Ui.U(16), h);
        }

        // En stor overskrift, når nyhedsfeltet er åbnet
        static void NewsLine(Graphics g, Shortcut s, Rectangle r, bool hot)
        {
            bool opening = IsOpening(s);
            Ui.Box(g, r, 12, hot ? Ui.Hover : Ui.Card, hot || opening ? Ui.Accent : Ui.Border, hot || opening ? 3 : 1);
            using (var f = new Font("Segoe UI", 16f))
            using (var b = new SolidBrush(opening ? Ui.Accent : Ui.Txt))
            using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord })
                g.DrawString(opening ? L.T("Åbner…") : s.Name, f, b, new Rectangle(r.X + Ui.U(16), r.Y + Ui.U(3), r.Width - Ui.U(32), r.Height - Ui.U(6)), sf);
        }

        void NewsTile(Graphics g, Shortcut s, Rectangle r, bool hot)
        {
            Ui.Box(g, r, 18, hot ? Ui.Hover : Ui.Card, hot ? Ui.Accent : Ui.Border, hot ? 3 : 1);
            float size = new[] { 10.5f, 12.5f, 16f }[Store.TileSize];
            var first = NewsRow(r, 0);
            Label(g, s.Name, new Rectangle(r.X + Ui.U(8), r.Y + Ui.U(4), r.Width - Ui.U(16), first.Y - r.Y - Ui.U(4)), Ui.Accent, size + 1, FontStyle.Bold);
            if (s.News.Count == 0)
                Label(g, L.T(s.NewsFailed ? "Nyhederne kunne ikke hentes" : "Henter…"), new Rectangle(first.X, first.Y, first.Width, first.Height * 3), Ui.Dim, size, FontStyle.Regular);
            using (var f = new Font("Segoe UI", size))
            using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord })
                for (int i = 0; i < Math.Min(3, s.News.Count); i++)
                {
                    var row = NewsRow(r, i);
                    if (i > 0) using (var pen = new Pen(Ui.Border)) g.DrawLine(pen, row.X + Ui.U(8), row.Y, row.Right - Ui.U(8), row.Y);
                    using (var b = new SolidBrush(Ui.Txt))
                        g.DrawString(s.News[i].Name, f, b, new Rectangle(row.X + Ui.U(8), row.Y + Ui.U(2), row.Width - Ui.U(16), row.Height - Ui.U(4)), sf);
                }
            if (!Editing) return;
            Small(g, L.T("Ret"), EditBtn(r));
            Small(g, L.T("Fjern"), RemoveBtn(r));
        }

        public void FetchNews()
        {
            foreach (var s in Items.Where(i => i.IsNews)) Feed.Fetch(s, this, Invalidate);
        }

        // Et gruppefelt viser alle sine ikoner i to rækker
        static void MiniIcons(Graphics g, Shortcut s, Rectangle r)
        {
            int n = Math.Min(s.Children.Count, Shortcut.MaxChildren);
            if (n == 0) return;
            int cols = n <= 4 ? Math.Min(n, 2) : (n + 1) / 2, rows = (n + cols - 1) / cols, gap = Ui.U(n <= 4 ? 10 : 7);
            int m = Math.Min((r.Height - gap) / 2, (r.Width - Ui.U(16) - (cols - 1) * gap) / cols);
            int top = r.Y + (r.Height - rows * m - (rows - 1) * gap) / 2;
            for (int i = 0; i < n; i++)
            {
                int inRow = Math.Min(cols, n - i / cols * cols), wide = inRow * m + (inRow - 1) * gap;    // den sidste række står i midten
                if (s.Children[i].Icon != null)
                    g.DrawImage(s.Children[i].Icon, new Rectangle(r.X + (r.Width - wide) / 2 + i % cols * (m + gap), top + i / cols * (m + gap), m, m));
            }
        }

        void Tile(Graphics g, Shortcut s, Rectangle r, bool hot)
        {
            if (s.IsNews) { NewsTile(g, s, r, hot); return; }
            bool opening = IsOpening(s);
            Ui.Box(g, r, 18, hot ? Ui.Hover : Ui.Card, hot || opening ? Ui.Accent : Ui.Border, hot || opening ? 3 : 1);
            int area = r.Height - (Editing ? Ui.U(50) : 0), text = Ui.U(new[] { 58, 66, 76 }[Store.TileSize]);
            if (s.IsGroup) MiniIcons(g, s, new Rectangle(r.X, r.Y + Ui.U(14), r.Width, area - text - Ui.U(12)));
            if (s.Icon != null)
            {
                int m = Math.Min(IconSize, area - text - Ui.U(10));
                g.DrawImage(s.Icon, new Rectangle(r.X + (r.Width - m) / 2, r.Y + Ui.U(8) + (area - text - m) / 2, m, m));
            }
            Label(g, opening ? L.T("Åbner…") : s.Name, new Rectangle(r.X + Ui.U(8), r.Y + area - text, r.Width - Ui.U(16), text - Ui.U(4)),
                opening ? Ui.Accent : Ui.Txt, new[] { 13f, 16f, 20f }[Store.TileSize], FontStyle.Bold);
            if (Editing)
            {
                Small(g, L.T("Ret"), EditBtn(r));
                Small(g, L.T("Fjern"), RemoveBtn(r));
            }
        }

        static void Small(Graphics g, string text, Rectangle r)
        {
            Ui.Box(g, r, 8, Ui.Bg, Ui.Border, 1);
            Label(g, text, r, Ui.Txt, 11f, FontStyle.Regular);
        }

        static void Label(Graphics g, string text, Rectangle r, Color c, float size, FontStyle style)
        {
            using (var f = new Font("Segoe UI", size, style))
            using (var b = new SolidBrush(c))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord })
                g.DrawString(text, f, b, r, sf);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            mouse = e.Location;
            if (grabbed >= 0 && !dragging && Math.Abs(e.X - down.X) + Math.Abs(e.Y - down.Y) > Ui.U(10)) dragging = true;
            int hit = Hit(e.Location);
            bool on = PlaceBox().Contains(e.Location);
            if (on != overPlace) { overPlace = on; Cursor = on ? Cursors.Hand : Cursors.Default; Invalidate(); }
            if (dragging)
            {
                if (hit >= 0 && hit < Items.Count && hit != grabbed)
                {
                    var s = Items[grabbed];
                    Items.RemoveAt(grabbed);
                    Items.Insert(hit, s);
                    grabbed = hit;
                }
                Invalidate();
            }
            else if (hit != over)
            {
                over = hit;
                Cursor = hit < 0 ? Cursors.Default : Editing && hit < Items.Count ? Cursors.SizeAll : Cursors.Hand;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            over = -1;
            overPlace = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            down = e.Location;
            int hit = Hit(e.Location);
            if (Editing && hit >= 0 && hit < Items.Count) grabbed = hit;
            if (group != null) pressedOutside = hit < 0;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            bool moved = dragging;
            dragging = false;
            grabbed = -1;
            Invalidate();
            if (moved) return;

            int hit = Hit(e.Location);
            if (group != null)
            {
                // Tilbage, eller et klik ved siden af gruppen, lukker den igen
                if ((DateTime.UtcNow - groupOpened).TotalMilliseconds < 600) return;
                if (hit == Shown.Count && hit == Hit(down)) CloseGroup();
                else if (hit < 0) { if (pressedOutside && !GroupBox().Contains(e.Location)) CloseGroup(); }
                else if (hit == Hit(down)) Launch(Shown[hit]);
                return;
            }
            if (PlaceBox().Contains(e.Location) && PlaceBox().Contains(down)) { Launch(place); return; }
            if (hit < 0 || hit != Hit(down)) return;
            if (hit == Items.Count) { if (AddClicked != null) AddClicked(); return; }
            var s = Items[hit];
            if (Editing)
            {
                var r = Cell(hit);
                if (RemoveBtn(r).Contains(e.Location)) RemoveClicked(s);
                else if (EditBtn(r).Contains(e.Location)) EditClicked(s);
                return;
            }
            if (s.IsNews && s.News.Count == 0) { s.NewsFailed = false; FetchNews(); Invalidate(); return; }     // prøv igen
            if (s.IsGroup || s.IsNews) { group = s; over = -1; groupOpened = DateTime.UtcNow; Invalidate(); return; }
            Launch(s);
        }

        void Launch(Shortcut s)
        {
            // Et dobbeltklik må ikke åbne det samme to gange, eller ramme noget i en gruppe, der lige er åbnet
            if (group != null && (DateTime.UtcNow - groupOpened).TotalMilliseconds < 600) return;
            if (IsOpening(s)) return;
            try
            {
                s.Opened = DateTime.UtcNow;
                feedback.Start();
                Front.Follow(FindForm());
                s.Open();
            }
            catch (Exception ex)
            {
                s.Opened = DateTime.MinValue;
                MessageBox.Show(FindForm(), L.T("\"{0}\" kunne ikke åbnes.", s.Name) + "\n\n" + ex.Message, "EasyDesktop");
            }
        }
    }

    // =====================================================================
    //  Hovedvindue
    // =====================================================================
    class MainForm : Form
    {
        readonly Board board;
        readonly Panel top, scroll;
        readonly FlowLayoutPanel tools;
        readonly Label clock, date, hint;
        bool updateReady;       // Windows har en opdatering klar
        readonly Btn overBtn, nextBtn, offBtn, doneBtn, helpBtn, sizeBtn, lookBtn, fullBtn, autoBtn, pinBtn, picBtn, copyBtn, updateBtn, closeBtn, langBtn;
        readonly Timer timer = new Timer { Interval = 1000 }, checkTimer = new Timer { Interval = 5000 }, newsTimer = new Timer { Interval = 10 * 60 * 1000 };
        bool allowClose;
        Image picture;
        string pictureFile = "";
        string backKey = "";
        int pictureStep = -1;
        string noPictures = "";     // en mappe uden brugbare billeder; prøv ikke igen og igen

        List<Shortcut> Items { get { return board.Items; } }

        public MainForm()
        {
            bool isNew = Store.IsNew;
            board = new Board(Store.Load());
            Ui.Use(Store.Dark);
            Text = "EasyDesktop";
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            AutoScaleMode = AutoScaleMode.None;
            MinimumSize = new Size(Ui.U(640), Ui.U(440));
            Size = new Size(Ui.U(1100), Ui.U(720));
            StartPosition = FormStartPosition.CenterScreen;
            AllowDrop = true;

            clock = new Label { BackColor = Color.Transparent, AutoSize = true, Font = new Font("Segoe UI", 32f, FontStyle.Bold), Location = new Point(Ui.U(24), Ui.U(8)) };
            date = new Label { BackColor = Color.Transparent, AutoSize = true, Font = new Font("Segoe UI", 16f), Location = new Point(Ui.U(30), Ui.U(74)) };
            helpBtn = new Btn("?", (s, e) => { using (var d = new HelpDialog()) d.ShowDialog(this); }).NoFocus();
            overBtn = new Btn(L.T("Start forfra"), (s, e) => StartOver()).NoFocus();
            offBtn = new Btn(L.T("Sluk"), (s, e) => TurnOff()).NoFocus();
            nextBtn = new Btn(L.T("Næste billeder"), (s, e) => { Collage.Next(); Tick(); }).NoFocus();
            doneBtn = new Btn(L.T("Gem og lås"), (s, e) => { if (Store.Save(Items)) SetEditing(false); }).NoFocus();
            doneBtn.Main = true;
            top = new BackPanel { Dock = DockStyle.Top, Height = Ui.U(116) };
            top.Controls.AddRange(new Control[] { clock, date, overBtn, offBtn, doneBtn, helpBtn, nextBtn });
            top.Resize += (s, e) => PlaceButtons();

            sizeBtn = new Btn("", (s, e) => { Store.TileSize = (Store.TileSize + 1) % 3; ShowAll(); }).NoFocus();
            lookBtn = new Btn("", (s, e) => { Store.Dark = !Store.Dark; ShowAll(); }).NoFocus();
            fullBtn = new Btn("", (s, e) => { Store.FullScreen = !Store.FullScreen; ShowAll(); }).NoFocus();
            autoBtn = new Btn("", (s, e) => ToggleAuto()).NoFocus();
            picBtn = new Btn(L.T("Baggrund"), (s, e) => PickPicture()).NoFocus();
            pinBtn = new Btn("", (s, e) => PickPin()).NoFocus();
            copyBtn = new Btn(L.T("Backup"), (s, e) => Backup()).NoFocus();
            updateBtn = new Btn(L.T("Hent ny version"), (s, e) => RunUpdate()).NoFocus();
            closeBtn = new Btn(L.T("Luk programmet"), (s, e) => Quit()).NoFocus();
            langBtn = new Btn("", (s, e) => PickLanguage()).NoFocus();
            tools = new BackFlow { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(Ui.U(24), Ui.U(4), Ui.U(16), 0), Visible = false };
            tools.Controls.AddRange(new Control[] { sizeBtn, lookBtn, picBtn, langBtn, fullBtn, autoBtn, pinBtn, copyBtn, updateBtn, closeBtn });
            tools.Controls.Add(hint = new Label
            {
                BackColor = Color.Transparent, AutoSize = true, Font = new Font("Segoe UI", 11f), Margin = new Padding(Ui.U(6), Ui.U(12), 0, 0),
                Text = ""
            });

            board.AddClicked += ShowAdd;
            board.EditClicked += Edit;
            board.RemoveClicked += Remove;
            scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            scroll.Controls.Add(board);
            scroll.Resize += (s, e) => FitBoard();
            scroll.Scroll += (s, e) => board.Invalidate();
            board.LocationChanged += (s, e) => board.Invalidate();

            Controls.Add(scroll);
            Controls.Add(tools);
            Controls.Add(top);

            timer.Tick += (s, e) => Tick();
            timer.Start();
            newsTimer.Tick += (s, e) => board.FetchNews();
            newsTimer.Start();
            checkTimer.Tick += (s, e) => { checkTimer.Interval = 6 * 60 * 60 * 1000; Updates.Check(this, ShowUpdate); };
            checkTimer.Start();     // kort efter start og derefter hver sjette time
            DragEnter += (s, e) => { if (board.Editing && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            DragDrop += (s, e) => { if (board.Editing) foreach (var f in (string[])e.Data.GetData(DataFormats.FileDrop)) AddPath(f); };
            Tick();
            Shown += (s, e) => { board.FetchNews(); UsePicture(); };
            SetEditing(isNew);      // første gang er der noget at sætte op; ellers altid låst
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            if (keys == (Keys.Control | Keys.Shift | Keys.T)) { if (!board.Editing && PinOk()) SetEditing(true); return true; }
            if (keys == (Keys.Control | Keys.Shift | Keys.Q)) { if (board.Editing || PinOk()) Quit(); return true; }
            if (keys == Keys.Escape && board.CloseGroup()) return true;
            return base.ProcessCmdKey(ref msg, keys);
        }

        bool PinOk()
        {
            if (Store.Pin == "") return true;
            using (var d = new PinDialog(false)) return d.ShowDialog(this) == DialogResult.OK;
        }

        // Gemmes som alt andet i Tilpas først ved "Gem og lås"
        void PickPin()
        {
            string what = "ny";
            if (Store.Pin != "")
                using (var d = new ChoiceDialog(L.T("Pinkode"), L.T("Hvad vil du?"), new[] { L.T("Skift pinkoden"), L.T("Fjern pinkoden"), L.T("Fortryd") }, new[] { "ny", "fjern", "" }))
                    what = d.ShowDialog(this) == DialogResult.OK ? d.Choice : "";
            if (what == "fjern") Store.Pin = "";
            if (what == "ny") using (var d = new PinDialog(true)) if (d.ShowDialog(this) == DialogResult.OK) Store.SetPin(d.Code);
            ShowAll();
        }

        void Quit() { allowClose = true; Close(); }

        // Alt+F4 lukker ikke, men Windows må gerne lukke ned
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!allowClose && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            base.OnFormClosing(e);
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Ui.Title(this); }

        void Tick()
        {
            string t = DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture), d = DateTime.Now.ToString(L.T("dddd 'den' d. MMMM"), L.Culture);
            if (clock.Text != t)
            {
                clock.Text = t;
                if (updateReady != Power.UpdateReady) { updateReady = !updateReady; ShowOff(); PlaceButtons(); }
            }
            d = char.ToUpper(d[0]) + d.Substring(1);
            if (date.Text != d) date.Text = d;
            if (Collage.Page != pictureStep) { pictureStep = Collage.Page; UsePicture(); }
        }

        void ShowOff() { offBtn.Text = L.T(updateReady ? "Opdater og sluk" : "Sluk"); }

        void PlaceButtons()
        {
            int x = top.Width - Ui.U(24);
            string folder = Store.PictureFolder;
            nextBtn.Visible = folder == Spotlight.Choice ? Spotlight.Now(0) != null : folder != "" && folder != noPictures && Directory.Exists(folder);
            foreach (var b in board.Editing ? new[] { doneBtn, overBtn, helpBtn, nextBtn } : new[] { offBtn, overBtn, nextBtn })
            {
                x -= b.Width;
                b.Location = new Point(x, Ui.U(24));
                x -= Ui.U(10);
            }
        }

        void FitBoard()
        {
            string key = ClientSize + "|" + scroll.Top + "|" + Store.Dark + "|" + (picture == null ? 0 : picture.GetHashCode());
            if (key != backKey && WindowState != FormWindowState.Minimized)
            {
                backKey = key;
                Ui.MakeBack(this, picture, scroll.Top);
                Invalidate(true);
            }
            UseFolder();    // laver kun en ny collage, hvis vinduet eller felterne har fået en anden størrelse
            board.Location = new Point(0, scroll.AutoScrollPosition.Y);
            // Gør plads til rullebjælken på forhånd, så der ikke også kommer en vandret
            board.Width = scroll.Width;
            if (board.NeededHeight > scroll.Height) board.Width = scroll.Width - SystemInformation.VerticalScrollBarWidth;
            board.Height = Math.Max(board.NeededHeight, scroll.Height);
            board.Invalidate();
        }

        // Vis alt igen efter en ændring
        void ShowAll()
        {
            Ui.Use(Store.Dark);
            BackColor = scroll.BackColor = Ui.Bg;
            ForeColor = clock.ForeColor = Ui.Txt;
            date.ForeColor = Ui.Dim;
            ShowOff();
            doneBtn.Text = L.T("Gem og lås");
            overBtn.Text = L.T(board.Editing ? "Fortryd alt" : L.T("Start forfra"));
            picBtn.Text = L.T("Baggrund");
            nextBtn.Text = L.T(Store.PictureFolder == Spotlight.Choice ? "Næste billede" : "Næste billeder");
            copyBtn.Text = L.T("Backup");
            ShowUpdate();
            closeBtn.Text = L.T("Luk programmet");
            langBtn.Text = L.T("Sprog: {0}", L.Name);
            hint.Text = L.T("Træk et felt for at flytte det. Ctrl+Shift+T åbner Tilpas igen.") + "  Version " + Program.Version;
            Tick();
            PlaceButtons();
            sizeBtn.Text = L.T(new[] { "Størrelse: Lille", "Størrelse: Mellem", "Størrelse: Stor" }[Store.TileSize]);
            lookBtn.Text = L.T(Store.Dark ? "Udseende: Mørkt" : "Udseende: Lyst");
            fullBtn.Text = L.T(Store.FullScreen ? "Fuld skærm: Ja" : "Fuld skærm: Nej");
            autoBtn.Text = L.T(Store.AutoStart ? "Start med Windows: Ja" : "Start med Windows: Nej");

            pinBtn.Text = L.T(Store.Pin != "" ? "Pinkode: Ja" : "Pinkode: Nej");

            var border = Store.FullScreen ? FormBorderStyle.None : FormBorderStyle.Sizable;
            if (FormBorderStyle != border)
            {
                // Skal ud af maksimeret først, ellers dækker vinduet ikke proceslinjen
                WindowState = FormWindowState.Normal;
                FormBorderStyle = border;
            }
            if (WindowState != FormWindowState.Maximized) WindowState = FormWindowState.Maximized;
            if (IsHandleCreated) Ui.Title(this);
            board.LoadIcons();
            FitBoard();
            Invalidate(true);
        }

        void SetEditing(bool on)
        {
            board.CloseGroup();
            board.Editing = tools.Visible = doneBtn.Visible = helpBtn.Visible = on;
            offBtn.Visible = !on;
            ShowAll();
        }

        // Hent det sidst gemte igen og lås. Intet af det, der er sket siden, tæller.
        void StartOver()
        {
            if (board.Editing && MessageBox.Show(this, L.T("Gå tilbage til det, der sidst blev gemt?"), "EasyDesktop",
                MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            if (!board.Editing && Browser.AnyOpen)
            {
                if (MessageBox.Show(this, L.T("Luk de åbne sider, og begynd forfra?"), "EasyDesktop", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                Browser.CloseAll();
            }
            board.Reset(Store.Load());
            board.FetchNews();
            Store.RestartPictures();
            UsePicture();
            scroll.AutoScrollPosition = Point.Empty;
            SetEditing(false);
        }

        // Collage af en mappe. Laves i baggrunden, og det gamle billede bliver stående imens.
        // Giver false, hvis der ikke er valgt en mappe, eller den ikke kan findes (fx en USB-nøgle, der er taget ud).
        bool UseFolder()
        {
            string folder = Store.PictureFolder;
            if (folder == "" || folder == Spotlight.Choice || noPictures == folder || !Directory.Exists(folder)) return false;
            if (!IsHandleCreated || WindowState == FormWindowState.Minimized) return true;
            var size = ClientSize;
            int bottom = board.RowHeight;
            string key = "mappe|" + folder + "|" + Collage.Page + "|" + size + "|" + bottom;
            if (key == pictureFile) return true;
            pictureFile = key;
            Collage.Make(folder, Collage.Page, size, top.Height, bottom, this, img =>
            {
                if (pictureFile != key) { if (img != null) img.Dispose(); return; }     // der er valgt noget andet imens
                if (img == null)
                {
                    noPictures = folder;
                    if (board.Editing) MessageBox.Show(this, L.T("Der er ingen billeder i mappen, som kan vises."), "EasyDesktop");
                    UsePicture();
                    return;
                }
                if (picture != null) picture.Dispose();
                picture = img;
                backKey = "";
                FitBoard();
            });
            return true;
        }

        void UsePicture()
        {
            Spotlight.Place place = null;
            if (Store.PictureFolder == Spotlight.Choice)
            {
                place = Spotlight.Now(Collage.Page);
                Spotlight.Refresh(this, ok =>
                {
                    if (Store.PictureFolder != Spotlight.Choice) return;
                    if (ok) UsePicture();
                    else if (board.Editing && Spotlight.Now(0) == null)
                        MessageBox.Show(this, L.T("Billederne kunne ikke hentes. Programmet prøver selv igen senere."), "EasyDesktop");
                });
            }
            board.ShowPlace(place);
            PlaceButtons();
            if (UseFolder()) return;
            string file = place != null ? place.File : Store.PictureNow();
            string key = file == "" ? "" : file + "|" + File.GetLastWriteTimeUtc(file).Ticks;     // samme fil kan få nyt indhold
            if (key == pictureFile && picture != null) return;
            if (picture != null) { picture.Dispose(); picture = null; }
            pictureFile = key;
            picture = Store.LoadPicture(file);
            backKey = "";
            if (IsHandleCreated) FitBoard();
        }

        void PickPicture()
        {
            using (var d = new ChoiceDialog(L.T("Baggrund"), L.T("Hvad skal være i baggrunden?"), 
                new[] { L.T("Vælg et eller flere billeder"), L.T("Vælg en mappe med billeder"), L.T("Steder fra hele verden"), L.T("Fjern mine billeder") }, new[] { "vælg", "mappe", "windows", "fjern" }))
            using (var f = new OpenFileDialog { Title = L.T("Vælg et eller flere billeder"), Multiselect = true, Filter = L.T("Billeder") + "|*.jpg;*.jpeg;*.png;*.bmp" })
                try
                {
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    if (d.Choice == "vælg" && f.ShowDialog(this) != DialogResult.OK) return;
                    noPictures = "";
                    if (d.Choice == "mappe")
                    {
                        using (var m = new FolderBrowserDialog { Description = L.T("10 billeder ad gangen, også fra undermapper. Der skiftes hvert kvarter."), SelectedPath = Store.PictureFolder == Spotlight.Choice ? "" : Store.PictureFolder })
                        {
                            if (m.ShowDialog(this) != DialogResult.OK) return;
                            Store.PictureFolder = m.SelectedPath;
                        }
                        UsePicture();
                        ShowAll();
                        return;
                    }
                    if (d.Choice == "windows")
                    {
                        Spotlight.RetryNow();
                        Store.PictureFolder = Spotlight.Choice;
                        pictureFile = "";
                        UsePicture();
                        ShowAll();
                        return;
                    }
                    Store.PictureFolder = "";
                    Store.SetPictures(d.Choice == "vælg" ? f.FileNames : new string[0]);
                    Store.RestartPictures();
                    pictureFile = "";
                    UsePicture();
                    ShowAll();
                }
                catch (Exception ex) { MessageBox.Show(this, L.T("Billedet kunne ikke bruges.\n\n") + ex.Message, "EasyDesktop"); }
        }

        // Vises kun i Tilpas, så brugeren ikke bliver forstyrret til daglig
        void ShowUpdate()
        {
            string v = Updates.Newer;
            helpBtn.Main = updateBtn.Main = v != null;
            updateBtn.Text = v != null ? L.T("Hent version {0}", v) : L.T("Hent ny version");
            helpBtn.Invalidate();
            updateBtn.Invalidate();
        }

        void PickLanguage()
        {
            var codes = L.Available();
            using (var d = new ChoiceDialog(L.T("Sprog"), L.T("Vælg sprog"), codes.Select(L.NameOf).ToArray(), codes))
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    Store.Lang = d.Choice;
                    L.Use(d.Choice);
                    ShowAll();
                }
        }

        void Backup()
        {
            string what;
            using (var d = new ChoiceDialog(L.T("Backup"), L.T("Hvad vil du?"),
                new[] { L.T("Gem en backup"), L.T("Hent en backup"), L.T("Gå tilbage til en tidligere udgave"), L.T("Åbn mappen med filerne") },
                new[] { "gem", "hent", "kopi", "mappe" }))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                what = d.Choice;
            }
            try
            {
                if (what == "kopi") PickCopy();
                else if (what == "mappe")
                {
                    Directory.CreateDirectory(Store.Dir);
                    Process.Start("explorer.exe", "\"" + Store.Dir + "\"");
                }
                else if (what == "gem")
                    using (var f = new SaveFileDialog { Title = L.T("Gem en backup"), Filter = L.T("Backup") + "|*.zip",
                        FileName = "EasyDesktop backup " + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".zip" })
                    {
                        if (f.ShowDialog(this) != DialogResult.OK || !Store.Save(Items)) return;
                        Store.Backup(f.FileName);
                        MessageBox.Show(this, L.T("Backuppen er gemt. Den indeholder genveje, ikoner, baggrund og indstillinger, men ingen adgangskoder."), "EasyDesktop");
                    }
                else
                    using (var f = new OpenFileDialog { Title = L.T("Hent en backup"), Filter = L.T("Backup") + "|*.zip;*.txt" })
                    {
                        if (f.ShowDialog(this) != DialogResult.OK) return;
                        if (MessageBox.Show(this, L.T("Erstat det, der er her nu, med backuppen?"), "EasyDesktop", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                        if (!Store.Restore(f.FileName)) { MessageBox.Show(this, L.T("Filen er ikke en backup fra EasyDesktop."), "EasyDesktop"); return; }
                        board.Reset(Store.Load());
                        board.FetchNews();
                        Store.RestartPictures();
                        pictureFile = "";
                        UsePicture();
                        ShowAll();
                    }
            }
            catch (Exception ex) { MessageBox.Show(this, L.T("Det lykkedes ikke.") + "\n\n" + ex.Message, "EasyDesktop"); }
        }

        void PickCopy()
        {
            using (var d = new CopyDialog())
                if (d.ShowDialog(this) == DialogResult.OK) { board.Reset(d.Result); board.FetchNews(); ShowAll(); }
        }

        void TurnOff()
        {
            bool update = Power.UpdateReady;
            using (var d = new ChoiceDialog(L.T("Sluk computeren"), L.T(update ? "Windows har en opdatering klar" : "Hvad vil du?"),
                new[] { L.T(update ? "Opdater og sluk" : "Sluk"), L.T(update ? "Opdater og genstart" : "Genstart"), L.T("Fortryd") }, new[] { "/s", "/r", "" }))
            {
                if (d.ShowDialog(this) != DialogResult.OK || d.Choice == "") return;
                try { Power.Off(d.Choice == "/r", update); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "EasyDesktop"); }
            }
        }

        void ToggleAuto()
        {
            try { Store.AutoStart = !Store.AutoStart; }
            catch (Exception ex) { MessageBox.Show(this, L.T("Det kunne ikke ændres.\n\n") + ex.Message, "EasyDesktop"); }
            ShowAll();
        }

        void RunUpdate()
        {
            if (!Store.Save(Items)) return;
            string bat = Path.Combine(Application.StartupPath, "Opdater.bat");
            if (!File.Exists(bat))
            {
                // Hentet som færdigt program: den nye version ligger under Releases
                try { Process.Start(new ProcessStartInfo("https://github.com/kennethhandersen/easydesktop/releases/latest") { UseShellExecute = true }); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "EasyDesktop"); }
                return;
            }
            if (MessageBox.Show(this, L.T("Hent den nyeste version nu?\n\nProgrammet lukker og åbner igen. Genvejene bliver, som de er."),
                "EasyDesktop", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            try { Process.Start(new ProcessStartInfo(bat) { UseShellExecute = true, WorkingDirectory = Application.StartupPath }); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "EasyDesktop"); }
        }

        void Add(Shortcut s) { Items.Add(s); ShowAll(); }

        void AddPath(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    string name = Path.GetFileName(path.TrimEnd('\\'));
                    Add(new Shortcut("mappe", name.Length > 0 ? name : path, path));
                }
                else Add(new Shortcut("fil", Path.GetFileNameWithoutExtension(path), Store.Keep(path)));
            }
            catch (Exception ex) { MessageBox.Show(this, L.T("Den kunne ikke tilføjes.\n\n") + ex.Message, "EasyDesktop"); }
        }

        void ShowAdd()
        {
            string what;
            using (var d = new ChoiceDialog(L.T("Tilføj genvej"), L.T("Hvad vil du tilføje?"),
                new[] { L.T("Program"), L.T("Hjemmeside"), L.T("Mappe"), L.T("Fil"), L.T("Favoritter samlet i ét felt"), L.T("Nyheder eller sport") }, new[] { "app", "web", "mappe", "fil", "gruppe", "nyheder" }))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                what = d.Choice;
            }
            if (what == "gruppe") EditGroup(null);
            else if (what == "nyheder") AddNews();
            else if (what == "app")
                using (var d = new AppDialog()) { if (d.ShowDialog(this) == DialogResult.OK) Add(d.Result); }
            else if (what == "web")
            {
                var s = new Shortcut("web", "", "");
                using (var d = new EditDialog(s)) if (d.ShowDialog(this) == DialogResult.OK) Add(s);
            }
            else if (what == "fil")
                using (var d = new OpenFileDialog { Title = L.T("Vælg en fil"), DereferenceLinks = false })
                { if (d.ShowDialog(this) == DialogResult.OK) AddPath(d.FileName); }
            else
                using (var d = new FolderBrowserDialog { Description = L.T("Vælg en mappe") })
                { if (d.ShowDialog(this) == DialogResult.OK) AddPath(d.SelectedPath); }
        }

        void AddNews()
        {
            var all = Feed.Suggestions();
            Shortcut s;
            using (var d = new ChoiceDialog(L.T("Nyheder eller sport"), L.T("Hvor skal overskrifterne komme fra?"),
                all.Select(a => a[0]).Concat(new[] { L.T("En anden side (RSS)") }).ToArray(), all.Select(a => a[1]).Concat(new[] { "" }).ToArray()))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                s = new Shortcut("nyheder", d.Choice == "" ? "" : all.First(a => a[1] == d.Choice)[0], d.Choice);
            }
            if (s.Target == "")
                using (var d = new EditDialog(s)) if (d.ShowDialog(this) != DialogResult.OK) return;
            Add(s);
            board.FetchNews();
        }

        void EditGroup(Shortcut g)
        {
            // Der kan vælges mellem det, der ligger i gruppen, og felterne på tavlen
            var all = (g == null ? new List<Shortcut>() : g.Children).Concat(Items.Where(i => !i.IsGroup && !i.IsNews)).ToList();
            using (var d = new GroupDialog(g, all))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                if (g == null)
                {
                    g = new Shortcut("gruppe", "", "-");
                    int at = Items.FindIndex(i => d.Chosen.Contains(i));
                    Items.Insert(at < 0 ? Items.Count : at, g);
                }
                g.Name = d.GroupName;
                // Det, der er valgt fra, lægges tilbage på tavlen lige efter gruppen
                Items.InsertRange(Items.IndexOf(g) + 1, g.Children.Where(c => !d.Chosen.Contains(c)).ToList());
                Items.RemoveAll(i => d.Chosen.Contains(i));
                g.Children.Clear();
                g.Children.AddRange(d.Chosen);
            }
            ShowAll();
        }

        void Edit(Shortcut s)
        {
            if (s.IsGroup) { EditGroup(s); return; }
            using (var d = new EditDialog(s))
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    if (s.Icon != null) { s.Icon.Dispose(); s.Icon = null; }
                    if (s.IsNews) { s.News.Clear(); s.NewsFailed = false; board.FetchNews(); }
                    ShowAll();
                }
        }

        void Remove(Shortcut s)
        {
            if (s.IsGroup)
            {
                if (MessageBox.Show(this, L.T("Del \"{0}\" op igen?\n\nGenvejene i den bliver til almindelige felter.", s.Name),
                    "EasyDesktop", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                Items.InsertRange(Items.IndexOf(s), s.Children);
                Items.Remove(s);
                ShowAll();
                return;
            }
            if (MessageBox.Show(this, L.T("Fjern \"{0}\" fra EasyDesktop?\n\nKun genvejen fjernes, ikke selve programmet eller filerne.", s.Name),
                "EasyDesktop", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            Items.Remove(s);
            ShowAll();
        }
    }

    // =====================================================================
    //  Små vinduer
    // =====================================================================
    class Dialog : Form
    {
        protected Dialog(string title, int w, int h)
        {
            Text = title;
            BackColor = Ui.Bg;
            ForeColor = Ui.Txt;
            Font = new Font("Segoe UI", 12f);
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Ui.U(w), Ui.U(h));
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Ui.Title(this); }

        protected Label Txt(string text, int y)
        {
            var l = new Label { Text = text, AutoSize = true, Location = new Point(Ui.U(20), Ui.U(y)) };
            Controls.Add(l);
            return l;
        }

        protected TextBox Box(string text, int y)
        {
            var t = new TextBox { Text = text, BackColor = Ui.Card, ForeColor = Ui.Txt, BorderStyle = BorderStyle.FixedSingle };
            t.SetBounds(Ui.U(20), Ui.U(y), ClientSize.Width - Ui.U(40), t.Height);
            Controls.Add(t);
            return t;
        }

        // OK til højre, Fortryd ved siden af
        protected void Buttons(string ok, EventHandler click)
        {
            var o = new Btn(ok, click) { Main = true };
            var c = new Btn(L.T("Fortryd"), null) { DialogResult = DialogResult.Cancel };
            int y = ClientSize.Height - o.Height - Ui.U(16);
            o.Location = new Point(ClientSize.Width - o.Width - Ui.U(20), y);
            c.Location = new Point(o.Left - c.Width - Ui.U(8), y);
            Controls.Add(o);
            Controls.Add(c);
            AcceptButton = o;
            CancelButton = c;
        }
    }

    // Pinkoden til Tilpas: vælg en ny (skrives to gange), eller skriv den for at komme ind
    class PinDialog : Dialog
    {
        readonly TextBox first, second;
        readonly Label message;
        public string Code { get { return first.Text; } }

        public PinDialog(bool create) : base(L.T("Pinkode"), 380, create ? 280 : 190)
        {
            Txt(L.T(create ? "Vælg en pinkode på 4-8 tal" : "Skriv pinkoden"), 14);
            first = Digits(44);
            if (create) { Txt(L.T("Skriv den igen"), 104); second = Digits(134); }
            message = Txt("", create ? 184 : 94);
            Buttons("OK", (s, e) => Check());
        }

        TextBox Digits(int y)
        {
            var t = Box("", y);
            t.UseSystemPasswordChar = true;
            t.MaxLength = 8;
            t.Font = new Font("Segoe UI", 16f);
            t.KeyPress += (s, e) => { if (!char.IsControl(e.KeyChar) && (e.KeyChar < '0' || e.KeyChar > '9')) e.Handled = true; };
            return t;
        }

        void Check()
        {
            string wrong = second == null ? (Store.IsPin(first.Text) ? null : "Pinkoden er forkert")
                : !Regex.IsMatch(first.Text, "^[0-9]{4,8}$") ? "Den skal være på 4-8 tal"
                : first.Text != second.Text ? "De to er ikke ens" : null;
            if (wrong == null) { DialogResult = DialogResult.OK; return; }
            message.Text = L.T(wrong);
            first.Text = "";
            if (second != null) second.Text = "";
            first.Focus();
        }
    }

    class HelpDialog : Dialog
    {
        public HelpDialog() : base(L.T("Hjælp"), 600, 400)
        {
            var head = Txt("EasyDesktop " + Program.Version, 16);
            head.Font = new Font("Segoe UI", 18f, FontStyle.Bold);
            string v = Updates.Newer;
            string news = v != null ? L.T("Version {0} er klar. Tryk på Hent version {0}.", v) :
                Updates.Checked ? L.T("Du har den nyeste version.") : "";
            var update = Txt(news, 56);
            update.ForeColor = v != null ? Ui.Accent : Ui.Dim;
            var text = Txt(L.T("Klik på et felt for at åbne det.\n\nStart forfra lukker de sider, programmet har åbnet, og henter det sidst gemte.\n\nCtrl+Shift+T åbner Tilpas. Her kan du tilføje, rette, flytte og fjerne felter og vælge baggrund og sprog. Slut med Gem og lås.\n\nCtrl+Shift+Q lukker programmet."), news == "" ? 62 : 96);
            text.MaximumSize = new Size(ClientSize.Width - Ui.U(40), 2000);
            int textHeight = TextRenderer.MeasureText(text.Text, text.Font, new Size(text.MaximumSize.Width - Ui.U(8), 0), TextFormatFlags.WordBreak).Height + Ui.U(26);     // en linje ekstra, hvis teksten brydes anderledes på skærmen
            text.AutoSize = false;
            text.Size = new Size(text.MaximumSize.Width, textHeight);
            var ok = new Btn(L.T("Luk"), null) { DialogResult = DialogResult.OK, Main = true };
            ClientSize = new Size(ClientSize.Width, text.Top + textHeight + ok.Height + Ui.U(24));
            ok.Location = new Point(ClientSize.Width - ok.Width - Ui.U(20), ClientSize.Height - ok.Height - Ui.U(16));
            Controls.Add(ok);
            AcceptButton = CancelButton = ok;
            var web = new Btn("GitHub", (s, e) =>
            {
                try { Process.Start(new ProcessStartInfo("https://github.com/kennethhandersen/easydesktop") { UseShellExecute = true }); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "EasyDesktop"); }
            });
            web.Location = new Point(Ui.U(20), ok.Top);
            Controls.Add(web);
        }
    }

    // Et spørgsmål med store knapper under hinanden
    class ChoiceDialog : Dialog
    {
        public string Choice;

        public ChoiceDialog(string title, string question, string[] names, string[] values) : base(title, 380, 68 + names.Length * 62)
        {
            Txt(question, 18);
            for (int i = 0; i < names.Length; i++)
            {
                string value = values[i];
                var b = new Btn(names[i], (s, e) => { Choice = value; DialogResult = DialogResult.OK; }).NoFocus();
                b.SetBounds(Ui.U(20), Ui.U(56 + i * 62), ClientSize.Width - Ui.U(40), Ui.U(54));
                Controls.Add(b);
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            if (keys == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, keys);
        }
    }

    // Tidligere udgaver af genvejene
    class CopyDialog : Dialog
    {
        public List<Shortcut> Result;

        public CopyDialog() : base(L.T("Hent en kopi"), 480, 460)
        {
            Txt(L.T("Vælg en tidligere udgave"), 14);
            var lists = new List<List<Shortcut>>();
            var box = new ListBox { BackColor = Ui.Card, ForeColor = Ui.Txt, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI", 13f), IntegralHeight = false };
            box.SetBounds(Ui.U(20), Ui.U(48), ClientSize.Width - Ui.U(40), ClientSize.Height - Ui.U(48 + 76));
            foreach (var file in Store.Copies())
            {
                var list = Store.Read(file);
                DateTime t;
                if (list == null || !DateTime.TryParseExact(Path.GetFileNameWithoutExtension(file).Substring(8), "yyyy-MM-dd HH.mm.ss",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) continue;
                lists.Add(list);
                box.Items.Add(t.ToString(L.T("d. MMMM yyyy 'kl.' HH:mm"), L.Culture) + L.T(" ({0} genveje)", Shortcut.Flat(list).Count()));
            }
            if (box.Items.Count > 0) box.SelectedIndex = 0;
            Controls.Add(box);
            EventHandler pick = (s, e) =>
            {
                if (box.SelectedIndex < 0) return;
                Result = lists[box.SelectedIndex];
                DialogResult = DialogResult.OK;
            };
            box.DoubleClick += pick;
            Buttons(L.T("Hent"), pick);
        }
    }

    class EditDialog : Dialog
    {
        readonly Shortcut item;
        readonly TextBox name, url;
        string icon;

        public EditDialog(Shortcut s) : base(s.Name == "" ? s.IsNews ? L.T("Nyheder eller sport") : L.T("Tilføj hjemmeside") : L.T("Ret genvej"), 640, s.Kind == "web" || s.IsNews ? 250 : 170)
        {
            item = s;
            Txt(L.T("Navn"), 14);
            name = Box(s.Name, 42);
            if (s.Kind == "web" || s.IsNews)
            {
                Txt(s.IsNews ? L.T("Adresse på RSS-feed") : L.T("Adresse, for eksempel dr.dk"), 92);
                url = Box(s.Target, 120);
            }
            Buttons(L.T("Gem"), (o, e) => Save());
            icon = s.NewIcon;
            if (s.IsNews) return;
            var pick = new Btn(L.T("Vælg ikon"), null);
            var normal = new Btn(L.T("Almindeligt ikon"), null);
            pick.Click += (o, e) =>
            {
                using (var f = new OpenFileDialog { Title = L.T("Vælg et ikon"), Filter = L.T("Ikoner og billeder") + "|*.png;*.ico;*.jpg;*.jpeg" })
                {
                    if (f.ShowDialog(this) != DialogResult.OK) return;
                    try { using (OwnIcon.Load(f.FileName)) { } }
                    catch { MessageBox.Show(this, L.T("Filen kan ikke bruges som ikon."), "EasyDesktop"); return; }
                    icon = f.FileName;
                    pick.Text = L.T("Ikon valgt");
                }
            };
            normal.Click += (o, e) => { icon = ""; pick.Text = L.T("Vælg ikon"); normal.Text = L.T("Almindeligt valgt"); };
            pick.Location = new Point(Ui.U(20), ClientSize.Height - pick.Height - Ui.U(16));
            normal.Location = new Point(pick.Right + Ui.U(8), pick.Top);
            Controls.Add(pick);
            if (OwnIcon.Find(s.Name) != null || !string.IsNullOrEmpty(s.NewIcon)) Controls.Add(normal);
        }

        void Save()
        {
            string n = name.Text.Trim(), target = item.Target;
            if (url != null)
            {
                target = url.Text.Trim();
                if (target.IndexOf("://") < 0) target = "https://" + target;
                Uri u;
                if (!Uri.TryCreate(target, UriKind.Absolute, out u) || (u.Scheme != "http" && u.Scheme != "https") || u.Host.IndexOf('.') < 0)
                {
                    MessageBox.Show(this, L.T("Adressen ser ikke rigtig ud. Skriv for eksempel dr.dk"), "EasyDesktop");
                    url.Focus();
                    return;
                }
                if (n == "") n = u.Host.StartsWith("www.") ? u.Host.Substring(4) : u.Host;
            }
            if (n == "") { name.Focus(); return; }
            // Ikonet hører til navnet, så det følger med, når feltet omdøbes
            if (icon == null && item.Name != "" && n != item.Name) icon = OwnIcon.Find(item.Name);
            item.NewIcon = icon;
            item.Name = n;
            item.Target = target;
            DialogResult = DialogResult.OK;
        }
    }

    // Navn på en gruppe og hvilke genveje, der ligger i den
    class GroupDialog : Dialog
    {
        public string GroupName;
        public readonly List<Shortcut> Chosen = new List<Shortcut>();

        public GroupDialog(Shortcut g, List<Shortcut> all) : base(g == null ? L.T("Saml favoritter i ét felt") : L.T("Ret samlet felt"), 560, 640)
        {
            Txt(L.T("Navn"), 14);
            var name = Box(g == null ? L.T("Favoritter") : g.Name, 42);
            Txt(L.T("Sæt flueben ved op til {0}", Shortcut.MaxChildren), 92);
            var list = new CheckedListBox
            {
                BackColor = Ui.Card, ForeColor = Ui.Txt, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI", 13f),
                IntegralHeight = false, CheckOnClick = true
            };
            list.SetBounds(Ui.U(20), Ui.U(122), ClientSize.Width - Ui.U(40), ClientSize.Height - Ui.U(122 + 76));
            foreach (var s in all) list.Items.Add(s.Name, g != null && g.Children.Contains(s));
            list.ItemCheck += (s, e) =>
            {
                if (e.NewValue == CheckState.Checked && list.CheckedIndices.Count >= Shortcut.MaxChildren) e.NewValue = CheckState.Unchecked;
            };
            Controls.Add(list);
            // Nye sider kan lægges direkte i feltet uden først at stå på tavlen
            var add = new Btn(L.T("Ny hjemmeside"), (s, e) =>
            {
                if (list.CheckedIndices.Count >= Shortcut.MaxChildren) { MessageBox.Show(this, L.T("Der er ikke plads til flere."), "EasyDesktop"); return; }
                var n = new Shortcut("web", "", "");
                using (var d = new EditDialog(n))
                    if (d.ShowDialog(this) == DialogResult.OK) { all.Add(n); list.Items.Add(n.Name, true); }
            });
            add.Location = new Point(Ui.U(20), ClientSize.Height - add.Height - Ui.U(16));
            Controls.Add(add);
            Buttons(L.T("Gem"), (s, e) =>
            {
                if (name.Text.Trim() == "") { name.Focus(); return; }
                if (list.CheckedIndices.Count < 2) { MessageBox.Show(this, L.T("Vælg mindst to."), "EasyDesktop"); return; }
                GroupName = name.Text.Trim();
                foreach (int i in list.CheckedIndices) Chosen.Add(all[i]);
                DialogResult = DialogResult.OK;
            });
        }
    }

    // Alle programmer fra Start-menuen
    class AppDialog : Dialog
    {
        public Shortcut Result;
        readonly List<KeyValuePair<string, string>> apps = new List<KeyValuePair<string, string>>();
        readonly List<KeyValuePair<string, string>> shown = new List<KeyValuePair<string, string>>();
        readonly ListBox list;
        readonly TextBox search;

        public AppDialog() : base(L.T("Vælg program"), 480, 560)
        {
            Txt(L.T("Søg"), 14);
            search = Box("", 42);
            list = new ListBox { BackColor = Ui.Card, ForeColor = Ui.Txt, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI", 13f), IntegralHeight = false };
            list.SetBounds(Ui.U(20), Ui.U(86), ClientSize.Width - Ui.U(40), ClientSize.Height - Ui.U(86 + 76));
            list.DoubleClick += (s, e) => Pick();
            Controls.Add(list);
            search.TextChanged += (s, e) => Fill();
            search.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Down && list.SelectedIndex < list.Items.Count - 1) { list.SelectedIndex++; e.Handled = true; }
                if (e.KeyCode == Keys.Up && list.SelectedIndex > 0) { list.SelectedIndex--; e.Handled = true; }
            };
            Buttons(L.T("Tilføj"), (s, e) => Pick());
            Cursor.Current = Cursors.WaitCursor;
            try { Read(); }
            catch (Exception ex) { list.Items.Add(L.T("Listen kunne ikke hentes: ") + ex.Message); return; }
            Fill();
        }

        static object Get(object o, string name, BindingFlags how, params object[] args)
        {
            return o.GetType().InvokeMember(name, how, null, o, args);
        }

        void Read()
        {
            object shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            object folder = Get(shell, "NameSpace", BindingFlags.InvokeMethod, "shell:AppsFolder");
            object all = Get(folder, "Items", BindingFlags.InvokeMethod);
            int count = (int)Get(all, "Count", BindingFlags.GetProperty);
            for (int i = 0; i < count; i++)
            {
                object it = Get(all, "Item", BindingFlags.InvokeMethod, i);
                if (it == null) continue;
                apps.Add(new KeyValuePair<string, string>((string)Get(it, "Name", BindingFlags.GetProperty), (string)Get(it, "Path", BindingFlags.GetProperty)));
            }
            apps.Sort((a, b) => string.Compare(a.Key, b.Key, StringComparison.CurrentCultureIgnoreCase));
        }

        void Fill()
        {
            shown.Clear();
            shown.AddRange(apps.Where(a => a.Key.IndexOf(search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase) >= 0));
            list.BeginUpdate();
            list.Items.Clear();
            foreach (var a in shown) list.Items.Add(a.Key);
            if (list.Items.Count > 0) list.SelectedIndex = 0;
            list.EndUpdate();
        }

        void Pick()
        {
            int i = list.SelectedIndex;
            if (i < 0 || i >= shown.Count) return;
            Result = new Shortcut("app", shown[i].Key, shown[i].Value);
            DialogResult = DialogResult.OK;
        }
    }
}
