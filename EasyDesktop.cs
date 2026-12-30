// EasyDesktop - big, clear shortcuts for Windows.
// Built by GitHub Actions (.github/workflows/build.yml); the finished program is under Releases.
//
// The tiles are locked in daily use, so they cannot be moved or deleted by accident.
//   Ctrl+Shift+T  opens the editing view
//   Ctrl+Shift+Q  closes the program
//
// Start options:
//   --folder "\\server\share\easydesktop"   shortcuts and settings are read from this folder, so several PCs can share them
//   --wait                                  shows a waiting screen until a start-up script is done (see WaitScreen)
//   --autoupdate                            installs the newest version and closes again, without opening. For scripts (see Updates.Auto)
//
// Add-ons: .dll files in the folder "addons" next to the program can add more without changing this file (see Addon).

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
using MethodInvoker = System.Windows.Forms.MethodInvoker;
using Timer = System.Windows.Forms.Timer;

[assembly: AssemblyTitle("EasyDesktop")]
[assembly: AssemblyProduct("EasyDesktop")]
[assembly: AssemblyDescription("A calm, locked start screen for Windows 11 with big shortcuts")]
[assembly: AssemblyCompany("Kenneth Andersen")]
[assembly: AssemblyCopyright("Copyright (c) 2026 Kenneth Andersen. MIT licence.")]
[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyFileVersion("2.0.0.0")]

namespace EasyDesktop
{
    static class Program
    {
        public const string Version = "2.0.0";

        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);

        [STAThread]
        static void Main(string[] args)
        {
            if (args.Contains(Updates.Test)) return;
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);      // older news sites use windows-1252 and the like
            if (args.Contains("--autoupdate")) { Environment.ExitCode = Updates.Auto(); return; }
            try { SetProcessDPIAware(); } catch { }
            bool first;
            // "one window" in Danish. An update waits for the old version by this name, so it cannot be changed.
            using (var mutex = new Mutex(true, "EasyDesktop.EtVindue", out first))
            {
                // Just updated: wait for the old version to close
                if (!first && args.Contains(Updates.Restarted))
                    try { first = mutex.WaitOne(15000); } catch (AbandonedMutexException) { first = true; }
                if (!first) { ShowRunning(); return; }
                Updates.CleanUp();
                Addons.CleanUp();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
        }

        // If the program is already open, just bring its window forward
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

    // The edition from Microsoft Store: the same program in a package (store/AppxManifest.xml). Windows then looks after
    // updates and signing, the program's own folder cannot be written to, and the data lies in the folder of the package.
    static class StoreApp
    {
        const string Task = "EasyDesktop";      // the TaskId in the manifest
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetCurrentPackageFamilyName(ref int length, StringBuilder name);
        static readonly string Family = FindFamily();
        public static bool Is { get { return Family != null; } }
        public static string Data { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages", Family, "LocalState"); } }

        static string FindFamily()
        {
            try
            {
                int length = 256;
                var name = new StringBuilder(length);
                return GetCurrentPackageFamilyName(ref length, name) == 0 ? name.ToString() : null;     // 15700 = not in a package
            }
            catch { return null; }
        }

        // The first time: bring along what the ordinary edition has saved on this PC. It is only copied, never changed.
        public static void BringAlong(string from)
        {
            try
            {
                if (Directory.Exists(Data) && Directory.GetFileSystemEntries(Data).Length > 0 || !Directory.Exists(from)) return;
                foreach (var f in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
                {
                    string to = Path.Combine(Data, f.Substring(from.Length + 1));
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    File.Copy(f, to, true);
                }
            }
            catch { }
        }

        // Start with Windows. A program from the Store must use Windows' own list, which the user can also see in Settings.
        public static bool AutoStart
        {
            get { return On(Run(() => Windows.ApplicationModel.StartupTask.GetAsync(Task).AsTask()).State); }
            set
            {
                var t = Run(() => Windows.ApplicationModel.StartupTask.GetAsync(Task).AsTask());
                if (!value) { t.Disable(); return; }
                if (!On(Run(() => t.RequestEnableAsync().AsTask()))) throw new InvalidOperationException(L.T("It is turned off in Windows. Turn it on under Settings → Apps → Startup."));
            }
        }

        static bool On(Windows.ApplicationModel.StartupTaskState s)
        {
            return s == Windows.ApplicationModel.StartupTaskState.Enabled || s == Windows.ApplicationModel.StartupTaskState.EnabledByPolicy;
        }

        // Away from the window's own thread, so waiting cannot block it for good
        static T Run<T>(Func<System.Threading.Tasks.Task<T>> work)
        {
            var t = System.Threading.Tasks.Task.Run(work);
            if (!t.Wait(10000)) throw new TimeoutException();
            return t.Result;
        }
    }

    // Languages. The texts in the code are in English and are also the keys to the translations, which are
    // in the folder "languages", one file per language (da.txt, de.txt ...). A missing text is shown in English.
    static class L
    {
        static Dictionary<string, string> texts = new Dictionary<string, string>();
        public static string Code = "en";
        public static CultureInfo Culture = CultureInfo.GetCultureInfo("en-US");
        public static string Name { get { return NameOf(Code); } }

        static string FileOf(string code) { return Path.Combine(Application.StartupPath, "languages", code + ".txt"); }

        public static string[] Available()
        {
            var codes = new List<string> { "en" };
            try { codes.AddRange(Directory.GetFiles(Path.GetDirectoryName(FileOf("x")), "*.txt").Select(Path.GetFileNameWithoutExtension).OrderBy(c => c)); }
            catch { }
            return codes.Distinct().ToArray();
        }

        public static string NameOf(string code)
        {
            string name;
            return code == "en" ? "English" : Read(code).TryGetValue("English", out name) ? name : code;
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

        // Empty code = the language of Windows if we have it, otherwise English
        public static void Use(string code)
        {
            var have = Available();
            if (!have.Contains(code)) code = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            if (!have.Contains(code)) code = "en";
            Code = code;
            texts = code == "en" ? new Dictionary<string, string>() : Read(code);
            try { Culture = CultureInfo.CreateSpecificCulture(code); } catch { }
        }

        public static string T(string text)
        {
            string t;
            return texts.TryGetValue(text, out t) ? t : text;
        }

        public static string T(string text, params object[] values)
        {
            try { return string.Format(T(text), values); }
            catch (FormatException) { return string.Format(text, values); }
        }
    }

    // =====================================================================
    //  Shortcuts and settings - stored in %AppData%\EasyDesktop
    // =====================================================================
    class Shortcut
    {
        public string Kind;     // web, app, file, folder, mail (Outlook), group or news (RSS)
        public string Name;
        public string Target;
        public const int Picture = 1, Small = 2, Column = 3;
        public PointF? At;          // a place of its own on the screen, like Store.Place; null = in the list or among the tiles
        public int Look;            // 0 = tile with an icon, 1 = tile filled by a picture, 2 = small shortcut in the list, 3 = a group that is always open as a column of small shortcuts
        public Image Icon;
        public Image Cover;     // a wide picture that fills the tile; only with the setting "covers"
        public string NewIcon;  // icon chosen in the editing view but not saved yet; "" = back to the default
        public DateTime Opened;
        public string[] Ask;    // question, button 1, button 2 and the command for button 2 (see Command); null = opens without asking
        public readonly List<Shortcut> Children = new List<Shortcut>();     // only in a group
        public const int MaxChildren = 16;    // 4 x 4
        public bool IsGroup { get { return Kind == "group"; } }
        public bool IsNews { get { return Kind == "news"; } }
        public List<Shortcut> News = new List<Shortcut>();     // the newest headlines; not saved
        public bool NewsFailed;

        // All shortcuts, including those inside groups
        public static IEnumerable<Shortcut> Flat(IEnumerable<Shortcut> list)
        {
            return list.SelectMany(s => s.IsGroup ? s.Children.AsEnumerable() : new[] { s });
        }

        public IntPtr Window;   // the website's window while it is open

        public Shortcut(string kind, string name, string target) { Kind = English(kind); Name = name; Target = target; }

        // The kinds had Danish names in the files before 1.20
        static string English(string kind) { return kind == "fil" ? "file" : kind == "mappe" ? "folder" : kind == "gruppe" ? "group" : kind == "nyheder" ? "news" : kind; }

        public string ShellPath { get { return Kind == "app" ? "shell:AppsFolder\\" + Target : Target; } }

        public bool IsOutlook
        {
            get
            {
                return Kind == "mail" || (Kind == "app" && Regex.IsMatch(Target, @"OUTLOOK\.EXE|OutlookForWindows", RegexOptions.IgnoreCase))
                    || (Kind == "file" && Regex.IsMatch(Target, @"\\[^\\]*outlook[^\\]*\.(exe|lnk)$", RegexOptions.IgnoreCase));
            }
        }

        public void Open()
        {
            // Outlook added as a program opens one more window every time, so the open one is used instead
            if (IsOutlook && Outlook.Raise(Target)) return;
            if (Kind == "mail") Outlook.Open();
            else if (Kind == "web") Browser.Open(this);
            else if (Kind == "app" && Front.RaiseProgram(this)) return;
            else if (Kind == "app" || Target.StartsWith("shell:"))
                Process.Start("explorer.exe", "\"" + ShellPath + "\"");
            else
            {
                string near = Store.Near(Target);
                if (!File.Exists(near) && !Directory.Exists(near)) throw new FileNotFoundException(L.T("It no longer exists."));
                if (Front.RaiseProgram(this)) return;
                var i = new ProcessStartInfo(near) { UseShellExecute = true };
                if (File.Exists(Target)) i.WorkingDirectory = Path.GetDirectoryName(Target);
                Process.Start(i);
            }
        }
    }

    // Websites open in their own window without tabs, address bar or bookmarks bar,
    // so there is nothing to move or delete by accident. Logins are the same as in the browser.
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

        // Chrome if it is the default browser; otherwise Edge, which is always on Windows 11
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
            // If the site is already open, bring it forward instead of opening another one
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

            // Find the new window and let it fill the screen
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

        // Close only the windows that EasyDesktop opened itself
        public static void CloseAll()
        {
            foreach (var h in opened) if (IsOpen(h)) PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero);
            opened.Clear();
        }
    }

    // The Outlook on this computer: the classic one or the new one from Windows 11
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

        // If both are installed, use the default mail program; otherwise the classic one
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

        // Brings the open Outlook forward. It is slow to start, so this is also true while it is starting.
        // The target can tell which of the two it is; otherwise it is the one that is open.
        public static bool Raise(string target)
        {
            if (target == "outlook") return Front.Raise(Find() == NewPath ? "olk" : "OUTLOOK");
            bool isNew = target.IndexOf("OutlookForWindows", StringComparison.OrdinalIgnoreCase) >= 0, isClassic = target.IndexOf("OUTLOOK.EXE", StringComparison.OrdinalIgnoreCase) >= 0;
            return (!isNew && Front.Raise("OUTLOOK")) || (!isClassic && Front.Raise("olk"));
        }

        public static void Open()
        {
            string path = Find();
            if (path == null) throw new FileNotFoundException(L.T("Outlook is not installed."));
            if (path == NewPath) Process.Start("explorer.exe", "\"" + path + "\"");
            else Process.Start(new ProcessStartInfo(path, "/recycle") { UseShellExecute = true });    // use the window that is already open
        }
    }

    // The second button of a tile that asks first, for example "My own account". It runs a script or a program with the target of the
    // tile as its only parameter. In settings.txt: ask.<name of the tile>=<question>|<button 1>|<button 2>|<command>
    static class Command
    {
        // question, button 1, button 2, command
        public static string[] Read(string value)
        {
            var part = value.Split(new[] { '|' }, 4).Select(p => p.Trim()).ToArray();
            return part.Length == 4 && part.All(p => p != "") ? part : null;
        }

        // Without a full path, the file is next to settings.txt, which is the shared folder with --folder
        public static string FullPath(string command) { return Path.Combine(Store.Dir, Environment.ExpandEnvironmentVariables(command.Trim('"'))); }

        // A process of its own, so in the edition from Microsoft Store it is not inside the package
        public static void Run(Shortcut s)
        {
            string file = FullPath(s.Ask[3]), target = s.Kind == "file" ? Store.Near(s.Target) : s.Target;
            if (!File.Exists(file)) throw new FileNotFoundException(L.T("It no longer exists.") + "\n" + file);
            var i = new ProcessStartInfo(file) { UseShellExecute = false, CreateNoWindow = true };
            if (file.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase))
            {
                i.FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
                foreach (var a in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-WindowStyle", "Hidden", "-File", file }) i.ArgumentList.Add(a);
            }
            i.ArgumentList.Add(target);
            using (Process.Start(i)) { }
        }
    }

    // Own icons: a file with the name of the tile, e.g. internet.png or mail.png.
    // They are in %AppData%\EasyDesktop\Icons or in the folder "icons" next to the program.
    static class OwnIcon
    {
        static string Dir { get { return Store.In(Store.Dir, "Icons"); } }

        static string FileName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Trim().ToLowerInvariant();
        }

        public static string Find(string name)
        {
            if (name.Trim() == "") return null;
            foreach (var dir in new[] { Dir, Path.Combine(Application.StartupPath, "icons"), Path.Combine(Application.StartupPath, "ikoner") })
                foreach (var ext in new[] { ".png", ".ico", ".jpg" })
                {
                    string f = Path.Combine(dir, FileName(name) + ext);
                    if (File.Exists(f)) return f;
                }
            return null;
        }

        public static Image Load(string file) { return SiteIcon.Decode(File.ReadAllBytes(file)); }

        // Called by "Save and lock"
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

    // The website's own logo. Fetched once from the site itself and stored on the computer.
    static class SiteIcon
    {
        internal class Client : WebClient
        {
            public Uri Last;
            public string Agent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) EasyDesktop";
            protected override WebRequest GetWebRequest(Uri u)
            {
                var q = base.GetWebRequest(u);
                q.Timeout = 8000;
                var h = q as HttpWebRequest;
                if (h != null)
                {
                    h.UserAgent = Agent;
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

        const int Smallest = 48;    // smaller logos look too rough when enlarged
        static readonly HashSet<string> tried = new HashSet<string>();

        static string CacheFile(string url)
        {
            var u = new Uri(url);
            return Path.Combine(Store.In(Store.Local, "Logos"), u.Host + (u.IsDefaultPort ? "" : "-" + u.Port) + ".png");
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

        // Runs in the background; done is called only when a logo has been found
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

    // News is fetched as RSS or Atom directly from the chosen site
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
                        if (s.Target != url) return;        // the address was changed in the meantime
                        s.NewsFailed = news == null || news.Count == 0;
                        if (!s.NewsFailed) s.News = news;   // otherwise the old headlines are kept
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
            // Not every site sends the newest first
            return list.OrderByDescending(n => n.Key).Select(n => n.Value).Take(10).ToList();
        }

        // Suggestions in the user's language: name, address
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

    // Makes a collage of 10 pictures at a time from a folder (and its subfolders)
    static class Collage
    {
        const int PerPage = 10;
        static readonly string[] Types = { ".jpg", ".jpeg", ".png", ".bmp", ".heic" };

        const long Quarter = 15 * TimeSpan.TicksPerMinute;
        static long shift;      // moved when Next pictures is pressed

        // A new page every 15 minutes
        public static int Page { get { return (int)((DateTime.UtcNow.Ticks + shift) / Quarter); } }

        // Go to the next page now. It stays for a full 15 minutes.
        public static void Next() { shift += Quarter - (DateTime.UtcNow.Ticks + shift) % Quarter; }

        // Runs in the background. done gets null if there are no pictures that can be shown.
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
            t.SetApartmentState(ApartmentState.STA);    // required by the Windows thumbnails
            t.Start();
        }

        static void Find(string dir, List<string> files, int depth)
        {
            try
            {
                files.AddRange(Directory.GetFiles(dir).Where(f => Types.Contains(Path.GetExtension(f).ToLowerInvariant())));
                if (depth < 6) foreach (var d in Directory.GetDirectories(dir)) if (files.Count < 20000) Find(d, files, depth + 1);
            }
            catch { }     // a folder that may not be read is skipped
        }

        // Shuffles the pictures, but the same way each time, so all are shown before the first ones return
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
                // If a picture cannot be read, the next one is used instead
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
                    // Phones often store the picture sideways together with a note about how to turn it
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

        // A strongly blurred and dark part behind the pictures
        static void Blur(Graphics g, Image img, Size size)
        {
            // Enlarged in several steps, so the transitions are soft
            var now = Resize(img, 12, 7);
            foreach (int w in new[] { 24, 48, 96, 192, 384 }) { var next = Resize(now, w, w * 9 / 16); now.Dispose(); now = next; }
            using (now) g.DrawImage(now, -size.Width / 8, -size.Height / 8, size.Width * 5 / 4, size.Height * 5 / 4);
            using (var b = new SolidBrush(Color.FromArgb(130, 0, 0, 0))) g.FillRectangle(b, 0, 0, size.Width, size.Height);
        }

        // Fills the cell. For tall pictures most of the top is kept, since that is usually where the faces are.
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

    // Places around the world: the same pictures as Windows spotlight, with a name and a link to read more.
    // Fetched from Microsoft, four at a time, and stored so they can also be shown offline.
    static class Spotlight
    {
        public const string Choice = "spotlight:";
        const string Source = "https://fd.api.iris.microsoft.com/v4/api/selection?&placement=88000820&bcnt=4&fmt=json&country={0}&locale={1}";
        const int Keep = 24;
        static string Dir { get { return Store.In(Store.Local, "Places"); } }
        static string ListFile { get { return Path.Combine(Dir, "places.txt"); } }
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

        // Fetches new pictures every six hours. done is called only after an attempt and tells whether it went well.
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
            string text;
            using (var c = new SiteIcon.Client()) text = Encoding.UTF8.GetString(c.DownloadData(string.Format(Source, culture.Substring(culture.Length - 2), culture)));
            foreach (var item in (System.Collections.IEnumerable)Get(Json(text), "batchrsp", "items"))
                try
                {
                    // Each picture is itself a JSON text inside the answer
                    var ad = Get(Json((string)Get(item, "item")), "ad");
                    var image = new Uri((string)Get(ad, "landscapeImage", "asset"));
                    var link = new Uri(((string)Get(ad, "ctaUri")).Replace("microsoft-edge:", ""));
                    if (image.Scheme != Uri.UriSchemeHttps || link.Scheme != Uri.UriSchemeHttps) continue;

                    // The name in the user's language is in the link's search words; otherwise the English text is used
                    var q = Regex.Match(link.Query, "[?&]q=([^&]+)");
                    string title = q.Success ? Uri.UnescapeDataString(q.Groups[1].Value.Replace('+', ' ')) : Line((string)Get(ad, "iconHoverText"));
                    string name = Regex.Replace(Path.GetFileName(image.AbsolutePath), "[^A-Za-z0-9._-]", "_"), file = Path.Combine(Dir, name);
                    if (!System.IO.File.Exists(file))
                    {
                        byte[] data;
                        using (var c = new SiteIcon.Client()) data = c.DownloadData(image);
                        using (Image.FromStream(new MemoryStream(data))) { }      // fails if it is not a picture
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

        // The article about the place in Wikipedia: first in the user's language, then in English. null if there is none.
        // Looked up only when somebody clicks the name of the place.
        public static string Story(string title, string language)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;     // TLS 1.2
            string first = title.Split(',')[0].Trim(), own = Words(first).Where(w => !w.StartsWith("national")).OrderByDescending(w => w.Length).FirstOrDefault();
            if (own == null) return null;
            var start = DateTime.UtcNow;
            foreach (var l in new[] { language, "en" }.Distinct())
                foreach (var q in new[] { title, first }.Distinct())
                    try
                    {
                        if ((DateTime.UtcNow - start).TotalSeconds > 6) return null;
                        string text, site = "https://" + l + ".wikipedia.org/";
                        using (var c = new SiteIcon.Client { Agent = "EasyDesktop/" + Program.Version + " (https://github.com/kennethhandersen/easydesktop)" })
                            text = Encoding.UTF8.GetString(c.DownloadData(site + "w/api.php?action=query&list=search&format=json&srlimit=5&srprop=&srsearch=" + Uri.EscapeDataString(q)));
                        // The article must carry the place's own name, otherwise it can be about something nearby
                        foreach (var hit in (System.Collections.IEnumerable)Get(Json(text), "query", "search"))
                            if (Words((string)Get(hit, "title")).Any(w => w == own || (w.Length > 5 && own.StartsWith(w))))
                                return site + "?curid=" + Get(hit, "pageid");
                    }
                    catch { }
            return null;
        }

        static IEnumerable<string> Words(string s) { return Regex.Matches(s.ToLowerInvariant(), "[\\p{L}\\p{Nd}]+").Cast<Match>().Select(m => m.Value); }

        // Objects become dictionaries and lists become arrays
        static object Json(string text) { using (var d = System.Text.Json.JsonDocument.Parse(text)) return Json(d.RootElement); }
        static object Json(System.Text.Json.JsonElement e)
        {
            switch (e.ValueKind)
            {
                case System.Text.Json.JsonValueKind.Object:
                    var all = new Dictionary<string, object>();
                    foreach (var p in e.EnumerateObject()) all[p.Name] = Json(p.Value);
                    return all;
                case System.Text.Json.JsonValueKind.Array: return e.EnumerateArray().Select(Json).ToArray();
                case System.Text.Json.JsonValueKind.String: return e.GetString();
                case System.Text.Json.JsonValueKind.Null: return null;
                default: return e.GetRawText();
            }
        }

        static object Get(object o, params string[] path)
        {
            foreach (var p in path) o = ((Dictionary<string, object>)o)[p];
            return o;
        }

        static string Line(string s) { return (s ?? "").Split('\r', '\n')[0]; }
        static string Clean(string s) { return Regex.Replace(s ?? "", "\\s+", " ").Trim(); }
    }

    // Looks for a new version in the repo. The version is read directly from the source file on main,
    // and the finished program is downloaded from Releases, so everyone runs the same file. Offline, nothing happens.
    static class Updates
    {
        const string Source = "https://raw.githubusercontent.com/kennethhandersen/easydesktop/main/EasyDesktop.cs";
        const string Download = "https://github.com/kennethhandersen/easydesktop/releases/download/v{0}/EasyDesktop-{0}.zip";
        public const string Restarted = "/updated", Test = "/test";
        static Version latest;

        // The new version, or null if there is none
        public static string Newer { get { return latest != null && latest > new Version(Program.Version) ? latest.ToString() : null; } }
        public static bool Checked { get { return latest != null; } }

        public static void Check(Control ui, Action done)
        {
            if (StoreApp.Is) return;        // Microsoft Store does it
            ThreadPool.QueueUserWorkItem(x =>
            {
                try
                {
                    if (Look()) ui.BeginInvoke((MethodInvoker)delegate { done(); });
                }
                catch { }
            });
        }

        static bool Look()
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;     // TLS 1.2
            string code;
            using (var c = new SiteIcon.Client()) code = c.DownloadString(Source);
            var m = Regex.Match(code, "const string Version = \"([0-9.]+)\"");
            if (m.Success) latest = new Version(m.Groups[1].Value);
            return m.Success;
        }

        // Downloads and starts the new version in the background. done gets null when the new version is
        // running and this one must close; otherwise a message, and nothing has been changed.
        public static void Install(Control ui, Action<string> done)
        {
            ThreadPool.QueueUserWorkItem(x =>
            {
                string message = null, work = Path.Combine(Path.GetTempPath(), "EasyDesktop-" + Guid.NewGuid().ToString("N"));
                try
                {
                    Look();
                    if (Newer == null) message = L.T("You already have the newest version.");
                    else { Unpack(Newer, work); Replace(work, () => Process.Start(new ProcessStartInfo(Application.ExecutablePath, Restarted + Store.StartOptions) { UseShellExecute = false, WorkingDirectory = Application.StartupPath })); }
                }
                catch (Exception ex) { message = L.T("The new version could not be installed. The one you have stays as it is.\n\n") + ex.Message; }
                try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch { }
                try { ui.BeginInvoke((MethodInvoker)delegate { done(message); }); } catch { }
            });
        }

        // --autoupdate: installs without opening anything, also when nobody is signed in. A program that is already open
        // carries on, and the new version is used the next time it starts. Shortcuts and settings are not touched.
        // Exit code 0 = updated or already the newest, 1 = failed and nothing changed. autoupdate-log.txt says what happened.
        public static int Auto()
        {
            if (StoreApp.Is) return 1;      // Microsoft Store does it
            string result, work = Path.Combine(Path.GetTempPath(), "EasyDesktop-" + Guid.NewGuid().ToString("N"));
            int code = 0;
            try
            {
                if (!Look()) throw new InvalidDataException("No version number was found.");
                if (Newer == null) result = Program.Version + " is the newest version.";
                else { Unpack(Newer, work); Replace(work, TryNew); result = "Updated from " + Program.Version + " to " + Newer + "."; }
            }
            catch (Exception ex) { code = 1; result = "Failed, " + Program.Version + " stays: " + ex.GetType().Name + " " + ex.Message; }
            try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch { }
            try
            {
                string log = Path.Combine(Application.StartupPath, "autoupdate-log.txt");
                var lines = File.Exists(log) ? File.ReadAllLines(log).ToList() : new List<string>();
                lines.Add(DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + "  " + result);
                File.WriteAllLines(log, lines.Skip(lines.Count - 50).ToArray());
            }
            catch { }
            return code;
        }

        // Fails if Windows will not start the new version. It closes again at once.
        static void TryNew()
        {
            using (var p = Process.Start(new ProcessStartInfo(Application.ExecutablePath, Test) { UseShellExecute = false, WorkingDirectory = Application.StartupPath }))
            {
                if (!p.WaitForExit(30000)) { p.Kill(); p.WaitForExit(5000); throw new TimeoutException("The new version did not answer."); }
                if (p.ExitCode != 0) throw new InvalidOperationException("The new version could not start.");
            }
        }

        static void Unpack(string version, string work)
        {
            Directory.CreateDirectory(Path.Combine(work, "languages"));
            string zip = Path.Combine(work, "new.zip"), exe = Path.Combine(work, "EasyDesktop.exe");
            using (var c = new WebClient()) c.DownloadFile(string.Format(Download, version), zip);
            using (var file = File.OpenRead(zip))
            using (var z = new ZipArchive(file, ZipArchiveMode.Read))
                foreach (var e in z.Entries)
                {
                    // Only the files that belong to the program
                    var m = Regex.Match(e.FullName.Replace('\\', '/'), @"^EasyDesktop/(EasyDesktop\.exe|README\.md|LICENSE|languages/[a-z-]+\.txt)$");
                    if (m.Success) using (var from = e.Open()) using (var to = File.Create(Path.Combine(work, m.Groups[1].Value))) from.CopyTo(to);
                }
            File.Delete(zip);
            if (!File.Exists(exe) || FileVersionInfo.GetVersionInfo(exe).FileVersion != version + ".0") throw new InvalidDataException("EasyDesktop.exe");
        }

        // A running program can be renamed but not overwritten. If Windows will not start the new one, the old one is put back.
        static void Replace(string work, Action start)
        {
            string exe = Application.ExecutablePath, old = exe + ".old";
            LoadAll();
            File.Delete(old);
            File.Move(exe, old);
            try
            {
                File.Copy(Path.Combine(work, "EasyDesktop.exe"), exe);
                start();
            }
            catch { File.Delete(exe); File.Move(old, exe); throw; }

            // The new version waits for this one to close before it reads its texts
            foreach (string f in Directory.GetFiles(work, "*", SearchOption.AllDirectories))
                try
                {
                    string to = Path.Combine(Application.StartupPath, f.Substring(work.Length + 1));
                    if (f.EndsWith(".exe")) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    File.Copy(f, to, true);
                }
                catch { }
        }

        public static void CleanUp() { try { File.Delete(Application.ExecutablePath + ".old"); } catch { } }

        // .NET lies inside EasyDesktop.exe and is read from there when a part is needed. When the file is replaced while the
        // program runs, for example by --autoupdate, parts that are not loaded yet would be read from the wrong file.
        // So everything the program uses is loaded beforehand.
        public static void LoadAll()
        {
            var seen = new HashSet<string>();
            var next = new Queue<Assembly>();
            next.Enqueue(typeof(Updates).Assembly);
            while (next.Count > 0)
                foreach (var name in next.Dequeue().GetReferencedAssemblies())
                    if (seen.Add(name.Name)) try { next.Enqueue(Assembly.Load(name)); } catch { }
        }
    }

    static class Store
    {
        // Before 1.20 the files and folders had Danish names. They are renamed, but the old ones can still be read.
        static readonly Dictionary<string, string> OldNames = new Dictionary<string, string>
        {
            { "shortcuts.txt", "genveje.txt" }, { "settings.txt", "indstillinger.txt" }, { "Copies", "Kopier" }, { "Backgrounds", "Baggrunde" },
            { "Icons", "Ikoner" }, { "Shortcuts", "Genveje" }, { "Logos", "Logoer" }, { "Places", "Steder" }, { "background.img", "baggrund.img" }
        };
        static readonly Dictionary<string, string> found = new Dictionary<string, string>();

        static bool Exists(string path) { return File.Exists(path) || Directory.Exists(path); }

        // The path of one of the files or folders above, with the old name if only that one is there
        public static string In(string dir, string name)
        {
            string path = Path.Combine(dir, name), result;
            lock (found)
            {
                if (found.TryGetValue(path, out result)) return result;
                string old = Path.Combine(dir, OldNames[name]);
                return found[path] = !Exists(path) && Exists(old) ? old : path;
            }
        }

        public static string NewName(string name) { return OldNames.Where(n => n.Value == name).Select(n => n.Key).DefaultIfEmpty(name).First(); }

        static void Rename(string dir)
        {
            foreach (var n in OldNames)
                try
                {
                    string from = Path.Combine(dir, n.Value), to = Path.Combine(dir, n.Key);
                    if (Exists(to)) continue;
                    if (Directory.Exists(from)) Directory.Move(from, to); else if (File.Exists(from)) File.Move(from, to);
                }
                catch { }       // for example no right to change it; then the old name is used
            try
            {
                string copies = Path.Combine(dir, "Copies");
                if (Directory.Exists(copies))
                    foreach (var f in Directory.GetFiles(copies, "genveje *.txt")) File.Move(f, Path.Combine(copies, "shortcuts" + Path.GetFileName(f).Substring(7)));
            }
            catch { }
            try
            {
                string places = Path.Combine(dir, "Places", "places.txt"), old = Path.Combine(dir, "Places", "steder.txt");     // the name before 1.21.0
                if (File.Exists(old) && !File.Exists(places)) File.Move(old, places);
            }
            catch { }
            lock (found) found.Clear();
        }

        // What belongs to this PC only. Also the folder for everything else, unless a shared folder is given.
        public static readonly string Local = FindLocal();
        // The shared folder was given with --folder, so it can only be changed where the program is started
        public static bool FromOptions;
        // The PC where the shared setup was made. Only a name and the button for the editing view: the others can change it too, if they may write there.
        public static bool IsServer;
        public static string Role { get { return L.T(Shared == null ? "standalone" : IsServer ? "server" : "client"); } }
        // A folder that several PCs share, given with --folder or chosen in the program (shared-folder.txt). Null in ordinary use.
        public static readonly string Shared = FolderOption();
        // The shared folder cannot be reached, so the copy on this PC is used and nothing can be changed
        public static bool Offline;
        static readonly object copying = new object();
        static readonly string SharedCopy = Path.Combine(Local, "Shared copy");
        public static string Dir = FindDir();

        public static string StartOptions { get { return !FromOptions ? "" : " --folder \"" + Shared + "\""; } }

        static string FindLocal()
        {
            string ordinary = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "EasyDesktop");
            if (!StoreApp.Is) return ordinary;
            StoreApp.BringAlong(ordinary);
            return StoreApp.Data;
        }

        static string FolderOption()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "--folder");
            string folder = i > 0 && i + 1 < args.Length ? args[i + 1].Trim().Trim('"').TrimEnd('\\') : "";
            if (StoreApp.Is || i < 0) folder = Remember(i > 0, folder);
            FromOptions = i > 0 && folder != "" && !StoreApp.Is;
            return folder == "" ? null : folder;
        }

        // A folder chosen in the program is remembered on this PC. The edition from the Store also remembers --folder, because it is
        // started without options by the start menu and with Windows. --folder "" forgets it again.
        static string Remember(bool given, string folder)
        {
            string file = Path.Combine(Local, "shared-folder.txt");
            try
            {
                var lines = File.Exists(file) ? File.ReadAllLines(file).Select(l => l.Trim()).ToArray() : new string[0];
                if (!given)
                {
                    IsServer = lines.Length > 1 && lines[1] == "server";
                    return lines.Length > 0 ? lines[0] : "";
                }
                IsServer = lines.Length > 1 && lines[1] == "server" && lines[0] == folder;
                if (IsServer) return folder;
                Directory.CreateDirectory(Local);
                if (folder == "") File.Delete(file); else File.WriteAllText(file, folder);
            }
            catch { }
            return folder;
        }

        // Used from the next start. "" = no shared folder
        public static void UseFolder(string folder, bool server)
        {
            string file = Path.Combine(Local, "shared-folder.txt");
            Directory.CreateDirectory(Local);
            if (folder == "") File.Delete(file); else File.WriteAllText(file, folder + (server ? "\r\nserver" : ""));
        }

        public static bool HasSetup(string folder) { return Newest(folder, "shortcuts.txt") != null; }

        // The file with the new name, or with the old one. Null if there is none.
        static FileInfo Newest(string folder, string name)
        {
            return new[] { name, OldNames[name] }.Select(n => new FileInfo(Path.Combine(folder, n))).FirstOrDefault(f => f.Exists);
        }

        // What this PC has saved becomes the setup in the shared folder
        public static void CopyTo(string folder)
        {
            foreach (var d in BackupDirs.Where(d => Directory.Exists(In(Dir, d))))
            {
                Directory.CreateDirectory(Path.Combine(folder, d));
                foreach (var f in Directory.GetFiles(In(Dir, d))) File.Copy(f, Path.Combine(folder, d, Path.GetFileName(f)), true);
            }
            foreach (var f in new[] { SettingsFile, PinFile, ListFile }.Where(File.Exists)) File.Copy(f, Path.Combine(folder, NewName(Path.GetFileName(f))), true);
        }

        // Says if the setup in the shared folder has been changed. Null if it cannot be reached right now.
        public static string Stamp()
        {
            try
            {
                var list = Newest(Shared, "shortcuts.txt");
                if (list == null) return null;
                var all = new[] { list, Newest(Shared, "settings.txt"), new FileInfo(Path.Combine(Shared, "pin.txt")) };
                return string.Join("|", all.Select(f => f == null || !f.Exists ? "" : f.LastWriteTimeUtc.Ticks + " " + f.Length));
            }
            catch { return null; }
        }
        public static string Seen = "";     // the stamp of what is shown

        static bool loaded;
        // The server may have gone or come back since the last time
        static void Reach()
        {
            if (Shared == null) return;
            if (loaded)
            {
                var look = System.Threading.Tasks.Task.Run(() => Directory.Exists(Shared));     // a server that does not answer can take long
                Offline = !(look.Wait(5000) && look.Result);
                Dir = Offline ? SharedCopy : Shared;
            }
            loaded = true;
            Seen = Offline ? "" : Stamp() ?? "";
        }

        static string FindDir()
        {
            Rename(Local);
            Rename(SharedCopy);
            if (Shared == null) return Local;       // a shared folder is renamed only when something is saved, so the other PCs can be updated first
            var watch = Stopwatch.StartNew();
            for (int i = 0; i < 5; i++)     // the network may not be ready right after Windows has started
            {
                if (watch.Elapsed.TotalSeconds > 10) break;     // a server that does not answer can take long each time
                if (i > 0) Thread.Sleep(1000);
                if (Directory.Exists(Shared)) return Shared;
            }
            Offline = true;
            return SharedCopy;
        }

        // Keeps a copy of the shared folder on this PC for when the server cannot be reached
        static void CopyShared()
        {
            if (Shared == null || Offline) return;
            ThreadPool.QueueUserWorkItem(o =>
            {
                lock (copying) try     // one copy at a time
                {
                    foreach (var d in new[] { "" }.Concat(BackupDirs))
                    {
                        // The copy always has the new names
                        string from = d == "" ? Dir : In(Dir, d), to = Path.Combine(SharedCopy, d);
                        var names = !Directory.Exists(from) ? new string[0] : d != "" ? Directory.GetFiles(from).Select(Path.GetFileName).ToArray() :
                            new[] { ListFile, SettingsFile, PinFile }.Where(File.Exists).Select(f => NewName(Path.GetFileName(f))).ToArray();
                        Directory.CreateDirectory(to);
                        foreach (var f in Directory.GetFiles(to)) if (!names.Contains(Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)) File.Delete(f);
                        foreach (var n in names)
                        {
                            var a = new FileInfo(d == "" && OldNames.ContainsKey(n) ? In(Dir, n) : Path.Combine(from, n));
                            var b = new FileInfo(Path.Combine(to, n));
                            if (!b.Exists || a.Length != b.Length || a.LastWriteTimeUtc != b.LastWriteTimeUtc) a.CopyTo(b.FullName, true);
                        }
                    }
                }
                catch { }
            });
        }

        // Shortcut files on a server can make Windows ask before opening them, so the copy on this PC is used if it is there
        public static string Near(string file)
        {
            if (Shared == null || !file.StartsWith(Shared + "\\", StringComparison.OrdinalIgnoreCase)) return file;
            string copy = Path.Combine(SharedCopy, Regex.Replace(file.Substring(Shared.Length + 1), @"^Genveje\\", "Shortcuts\\"));
            return File.Exists(copy) ? copy : file;
        }

        // The shortcut files lie in the shared folder, wherever it is and whatever it was called when they were added
        static List<Shortcut> Found(List<Shortcut> list)
        {
            foreach (var s in Shortcut.Flat(list))
            {
                // On one PC the whole path is right, except from a package or from before the folder was renamed
                if (Shared == null && !StoreApp.Is && !Regex.IsMatch(s.Target, @"^(Genveje|Shortcuts)\\") && !s.Target.StartsWith(Path.Combine(Dir, "Genveje") + "\\", StringComparison.OrdinalIgnoreCase)) continue;
                var m = Regex.Match(s.Target, @"(^|\\)(Genveje|Shortcuts)\\([^\\]+)$");
                string file = m.Success ? Path.Combine(In(Dir, "Shortcuts"), m.Groups[3].Value) : "";
                if (m.Success && File.Exists(file)) s.Target = file;
            }
            return list;
        }

        static string ListFile { get { return In(Dir, "shortcuts.txt"); } }
        static string SettingsFile { get { return In(Dir, "settings.txt"); } }
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        static string CopyDir { get { return In(Dir, "Copies"); } }
        const string First = "# EasyDesktop", Last = "# end", OldLast = "# slut";
        const int MaxCopies = 30;

        public static int TileSize;         // 0 small, 1 medium, 2 large
        public static bool Dark, FullScreen;
        public static bool ShowInfo = true;     // who is logged in and the name of the PC, at the bottom right
        public static string PictureFolder = "";    // a folder to make collages from, or the places around the world
        public static string OwnFolder = "";        // the user's own folder, remembered while the places are the background
        public static bool SwitchButton;            // a button in daily use that switches between the user's own pictures and the places
        public static bool Switched;                // it has been pressed. Not saved, so Start over brings back what was chosen.

        // What is shown right now, in the same form as PictureFolder
        public static string Background { get { return !Switched ? PictureFolder : PictureFolder == Spotlight.Choice ? OwnFolder : Spotlight.Choice; } }

        public static bool HasOwnPictures
        {
            get
            {
                string own = PictureFolder == Spotlight.Choice ? OwnFolder : PictureFolder;
                try { return own != "" ? Directory.Exists(own) : PictureNow() != ""; } catch { return false; }
            }
        }
        public static string Lang = "";     // empty = same language as Windows
        // Chosen under Look. In settings.txt: covers=1 (wide icons fill the tile), accent=#RRGGBB
        public static bool Covers;
        public static string Accent = "";

        // The layout. The blocks are 0 = tiles, 1 = the list of small shortcuts, 2 = the clock.
        // A place is the top left corner, from 0 to 1 across and down, so it fits any screen. 1 = against the right side or the bottom.
        // null = the program finds the place.
        public static readonly PointF?[] Place = new PointF?[3];
        public static readonly int[] Columns = new int[3];      // 0 = the program decides
        public static bool TopBar = true, ShowClock = true;
        public const string DefaultButtons = "restart,off";
        public static string Buttons = DefaultButtons;      // in the list when there is no top bar: start, restart, off
        public static bool HasButton(string name) { return Buttons.Split(',').Contains(name); }
        static readonly string[] Blocks = { "tiles", "list", "clock" };
        static readonly List<string> small = new List<string>(), wide = new List<string>(), column = new List<string>(), free = new List<string>();     // names of tiles with another look
        public static Size Screen;      // the size of the window the layout was made in, without Windows' own scaling. Empty = not decided yet
        public static int Monitor;      // which screen the program is on: 1 = the main screen, 2 = the next from the left ... 0 = not chosen
        public static bool BlackScreens;    // the other screens are black
        public static bool Moved { get { return Place.Any(p => p != null); } }

        // The look is in settings.txt, so older versions can still read the list
        public static List<Shortcut> Looks(List<Shortcut> list)
        {
            Found(list);        // an earlier version may have the old name of the folder with shortcut files
            foreach (var line in free)
            {
                var p = line.Split(new[] { ' ' }, 3);
                PointF? at = p.Length == 3 ? ReadPlace(p[0], p[1]) : null;
                foreach (var s in list) if (at != null && s.Name == p[2]) s.At = at;
            }
            foreach (var s in list) s.Look = small.Contains(s.Name) ? Shortcut.Small : wide.Contains(s.Name) ? Shortcut.Picture : s.IsGroup && column.Contains(s.Name) ? Shortcut.Column : 0;
            ReadAsk(list);
            return list;
        }

        // The questions stay among the other lines, so an add-on can still read them, and earlier versions keep them
        static readonly HashSet<string> asked = new HashSet<string>();
        static void ReadAsk(List<Shortcut> list)
        {
            foreach (var s in Shortcut.Flat(list))
            {
                string start = "ask." + Clean(s.Name) + "=", line = Other.FirstOrDefault(o => o.StartsWith(start, StringComparison.OrdinalIgnoreCase));
                s.Ask = line == null ? null : Command.Read(line.Substring(start.Length));
                if (s.Ask != null) asked.Add(line);
            }
        }

        // Lines that do not belong to a tile are left as they are
        static void KeepAsk(List<Shortcut> list)
        {
            Other.RemoveAll(asked.Contains);
            asked.Clear();
            foreach (var s in Shortcut.Flat(list).Where(s => s.Ask != null))
            {
                string line = "ask." + Clean(s.Name) + "=" + string.Join("|", s.Ask);
                if (asked.Add(line)) Other.Add(line);
            }
        }

        // The commands in a backup or a package, so the user can say no to them
        public static string[] CommandsIn(string file)
        {
            if (Path.GetExtension(file).ToLowerInvariant() != ".zip") return new string[0];
            using (var zip = new ZipArchive(File.OpenRead(file), ZipArchiveMode.Read))
                foreach (var e in zip.Entries.Where(e => NewName(e.FullName) == "settings.txt"))
                    using (var r = new StreamReader(e.Open(), Encoding.UTF8))
                        return r.ReadToEnd().Split('\n').Where(IsAsk).Select(l => Command.Read(l.Substring(l.IndexOf('=') + 1))[3]).Distinct().ToArray();
            return new string[0];
        }
        static bool IsAsk(string line) { return line.StartsWith("ask.", StringComparison.OrdinalIgnoreCase) && line.IndexOf('=') > 0 && Command.Read(line.Substring(line.IndexOf('=') + 1)) != null; }

        static PointF? ReadPlace(string across, string down)
        {
            float x, y;
            if (!float.TryParse(across, NumberStyles.Float, CultureInfo.InvariantCulture, out x) || !float.TryParse(down, NumberStyles.Float, CultureInfo.InvariantCulture, out y)) return null;
            if (!(x >= 0 && x <= 1 && y >= 0 && y <= 1)) return null;
            return new PointF(x, y);
        }
        static string PlaceText(PointF p) { return string.Format(CultureInfo.InvariantCulture, "{0:0.#####} {1:0.#####}", p.X, p.Y); }

        static void ReadLayout(string line)
        {
            int at = line.IndexOf('='), n;
            if (at < 0) return;
            string key = line.Substring(0, at), value = line.Substring(at + 1).Trim();
            if (key == "topbar") TopBar = value != "0";
            if (key == "buttons") Buttons = value;
            if (key == "clock") ShowClock = value != "0";
            if (key == "info") ShowInfo = value != "0";
            if (key == "monitor" && int.TryParse(value, out n)) Monitor = Math.Max(0, n);
            if (key == "monitor.black") BlackScreens = value == "1";
            if (key == "layout.screen")
            {
                var m = Regex.Match(value, @"^(\d{3,5})x(\d{3,5})$");
                if (m.Success) Screen = new Size(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value));
            }
            if (key == "tile.small") small.Add(value);
            if (key == "tile.picture") wide.Add(value);
            if (key == "tile.column") column.Add(value);
            if (key == "tile.at") free.Add(value);
            for (int i = 0; i < Blocks.Length; i++)
            {
                if (key == "columns." + Blocks[i] && int.TryParse(value, out n)) Columns[i] = Math.Max(0, Math.Min(12, n));
                if (key != "place." + Blocks[i]) continue;
                var p = value.Split(' ');
                if (p.Length == 2) Place[i] = ReadPlace(p[0], p[1]);
            }
        }

        static string LayoutLines(List<Shortcut> list)
        {
            small.Clear(); wide.Clear(); column.Clear(); free.Clear();
            free.AddRange(list.Where(s => s.At != null).Select(s => PlaceText(s.At.Value) + " " + Clean(s.Name)));
            small.AddRange(list.Where(s => s.Look == Shortcut.Small).Select(s => Clean(s.Name)));
            wide.AddRange(list.Where(s => s.Look == Shortcut.Picture).Select(s => Clean(s.Name)));
            column.AddRange(list.Where(s => s.Look == Shortcut.Column).Select(s => Clean(s.Name)));
            var lines = new List<string>();
            if (Monitor > 0) lines.Add("monitor=" + Monitor);
            if (BlackScreens) lines.Add("monitor.black=1");
            if (!TopBar) lines.Add("topbar=0");
            if (!Screen.IsEmpty && (Moved || !TopBar)) lines.Add("layout.screen=" + Screen.Width + "x" + Screen.Height);
            if (!ShowClock) lines.Add("clock=0");
            if (!ShowInfo) lines.Add("info=0");
            if (Buttons != DefaultButtons) lines.Add("buttons=" + Buttons);
            for (int i = 0; i < Blocks.Length; i++)
            {
                if (Place[i] != null) lines.Add("place." + Blocks[i] + "=" + PlaceText(Place[i].Value));
                if (Columns[i] > 0) lines.Add("columns." + Blocks[i] + "=" + Columns[i]);
            }
            lines.AddRange(small.Select(s => "tile.small=" + s));
            lines.AddRange(wide.Select(s => "tile.picture=" + s));
            lines.AddRange(column.Select(s => "tile.column=" + s));
            lines.AddRange(free.Select(s => "tile.at=" + s));
            return string.Concat(lines.Select(l => l + "\r\n"));
        }

        // Lines that are not ours, for example from an add-on. They are kept when saving.
        public static readonly List<string> Other = new List<string>();
        // Names from before 1.20
        static readonly Dictionary<string, string> OldKeys = new Dictionary<string, string>
        {
            { "stoerrelse", "tile.size" }, { "moerk", "view.dark" }, { "fuldskaerm", "view.full" }, { "sprog", "view.language" }, { "mappe", "view.background" }
        };
        static readonly string[] Known = { "tile.size", "view.dark", "view.full", "view.language", "view.background", "view.own", "view.switch", "covers", "accent", "topbar", "monitor", "monitor.black", "layout.screen", "clock", "info", "buttons", "tile.small", "tile.picture", "tile.column", "tile.at",
            "place.tiles", "place.list", "place.clock", "columns.tiles", "columns.list", "columns.clock" };

        // PIN for the editing view and for closing the program: "salt:checksum", empty = none. Kept in its own file, so it is not part of a backup.
        // If the PIN is forgotten, delete pin.txt. It protects against accidents and curiosity, not against someone determined to get in.
        public static string Pin = "";
        static string PinFile { get { return Path.Combine(Dir, "pin.txt"); } }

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
        public static bool IsNew { get { return !Offline && !File.Exists(ListFile) && Copies().Length == 0; } }

        public static List<Shortcut> Load()
        {
            lock (found) found.Clear();     // another PC may have renamed the shared folder
            Reach();
            TileSize = 1; Dark = false; FullScreen = true; Lang = ""; PictureFolder = OwnFolder = ""; SwitchButton = Switched = false; Covers = false; Accent = ""; Other.Clear(); asked.Clear();
            ShowInfo = true; Monitor = 0; BlackScreens = false; Screen = Size.Empty; TopBar = ShowClock = true; Buttons = DefaultButtons; small.Clear(); wide.Clear(); column.Clear(); free.Clear(); Array.Clear(Place, 0, Place.Length); Array.Clear(Columns, 0, Columns.Length);
            try
            {
                if (File.Exists(SettingsFile))
                    foreach (var text in File.ReadAllLines(SettingsFile, Encoding.UTF8))
                    {
                        int n, at = text.IndexOf('=');
                        string line = at > 0 && OldKeys.ContainsKey(text.Substring(0, at)) ? OldKeys[text.Substring(0, at)] + text.Substring(at) : text;
                        string key = at > 0 ? line.Substring(0, line.IndexOf('=')) : "", value = at > 0 ? text.Substring(at + 1).Trim() : "";
                        if (key == "tile.size" && int.TryParse(value, out n)) TileSize = Math.Max(0, Math.Min(2, n));
                        if (key == "view.dark") Dark = value == "1";
                        if (key == "view.full") FullScreen = value == "1";
                        if (key == "view.background") PictureFolder = value.Replace("windows:", Spotlight.Choice);     // "windows:" is from 1.8
                        if (key == "view.own") OwnFolder = value;
                        if (key == "view.switch") SwitchButton = value == "1";
                        if (key == "view.language") Lang = value;
                        ReadLayout(line);
                        if (line.StartsWith("covers=")) Covers = line.Substring(7).Trim() == "1";
                        if (line.StartsWith("accent=")) Accent = line.Substring(7).Trim();
                        if (line.Trim() != "" && !Known.Contains(line.Split('=')[0])) Other.Add(line);
                    }
            }
            catch { }
            L.Use(Lang);
            try { Pin = File.Exists(PinFile) ? File.ReadAllText(PinFile).Trim() : ""; } catch { }

            // If the file is missing or damaged, the newest intact copy is used
            var list = Read(ListFile);
            if (list != null) { CopyShared(); return Looks(Found(list)); }
            foreach (var copy in Copies())
            {
                list = Read(copy);
                if (list != null) return Looks(Found(list));
            }
            if (Offline) return new List<Shortcut>();
            return new List<Shortcut>
            {
                new Shortcut("web", L.T("Internet"), L.Code == "da" ? "https://www.google.dk" : "https://www.google.com"),
                Outlook.Default(),
                new Shortcut("folder", L.T("Pictures"), "shell:My Pictures"),
                new Shortcut("folder", L.T("Documents"), "shell:Personal")
            };
        }

        // Returns null if the file is not intact: the first and last line must be there
        public static List<Shortcut> Read(string file)
        {
            try
            {
                var lines = File.ReadAllLines(file, Encoding.UTF8);
                if (lines.Length < 2 || lines[0] != First || (lines[lines.Length - 1] != Last && lines[lines.Length - 1] != OldLast)) return null;
                // A line with a fourth field belongs to the group just above it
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

        // Newest first
        public static string[] Copies()
        {
            try { return Directory.GetFiles(CopyDir, "*.txt").Where(f => Regex.IsMatch(Path.GetFileName(f), "^(shortcuts|genveje) ")).OrderByDescending(f => Path.GetFileName(f).Substring(Path.GetFileName(f).IndexOf(' ')), StringComparer.Ordinal).ToArray(); }
            catch { return new string[0]; }
        }

        public static bool Save(List<Shortcut> list)
        {
            try
            {
                if (Offline) throw new IOException(L.T("The shared folder cannot be reached."));
                if (Shared != null) { Rename(Dir); Found(list); }
                Directory.CreateDirectory(CopyDir);
                foreach (var s in Shortcut.Flat(list)) OwnIcon.Commit(s);
                var lines = new List<string> { First };
                foreach (var s in list)
                {
                    lines.Add(s.Kind + "\t" + Clean(s.Name) + "\t" + Clean(s.Target));
                    lines.AddRange(s.Children.Select(c => c.Kind + "\t" + Clean(c.Name) + "\t" + Clean(c.Target) + "\tin group"));
                }
                lines.Add(Last);

                // The copy first, and only when something has changed. The oldest ones are cleaned up.
                var old = Copies();
                if (old.Length == 0 || !File.ReadAllLines(old[0], Encoding.UTF8).SequenceEqual(lines))
                {
                    File.WriteAllLines(Path.Combine(CopyDir, "shortcuts " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture) + ".txt"),
                        lines.ToArray(), new UTF8Encoding(false));
                    foreach (var f in Copies().Skip(MaxCopies)) File.Delete(f);
                }

                string temp = ListFile + ".new";
                File.WriteAllLines(temp, lines.ToArray(), new UTF8Encoding(false));
                if (File.Exists(ListFile)) File.Delete(ListFile);
                File.Move(temp, ListFile);
                KeepAsk(list);
                File.WriteAllText(SettingsFile, "tile.size=" + TileSize + "\r\nview.dark=" + (Dark ? "1" : "0") +
                    "\r\nview.full=" + (FullScreen ? "1" : "0") + "\r\nview.language=" + Lang + "\r\nview.background=" + PictureFolder + "\r\n" + (OwnFolder != "" ? "view.own=" + OwnFolder + "\r\n" : "") + (SwitchButton ? "view.switch=1\r\n" : "") +
                    (Covers ? "covers=1\r\n" : "") + (Accent != "" ? "accent=" + Accent + "\r\n" : "") + LayoutLines(list) + string.Concat(Other.Select(o => o + "\r\n")), new UTF8Encoding(false));
                if (Pin != "") File.WriteAllText(PinFile, Pin); else File.Delete(PinFile);
                CopyShared();
                if (Shared != null) Seen = Stamp() ?? "";
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(L.T("The change could not be saved.\n\n") + ex.Message, "EasyDesktop");
                return false;
            }
        }

        // Own pictures first, otherwise background.png/jpg next to the program
        static string PictureDir { get { return In(Dir, "Backgrounds"); } }
        static string OldPicture { get { return In(Dir, "background.img"); } }      // from version 1.0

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

        // Always begins with the first picture (by file name). With several, it changes on the hour.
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
            // Load through memory, so the file is not locked
            try { return file == "" ? null : Image.FromStream(new MemoryStream(File.ReadAllBytes(file))); }
            catch { return null; }
        }

        // Copies the pictures, so they stay even if the originals are moved
        public static void SetPictures(string[] files)
        {
            files = files.OrderBy(f => Path.GetFileName(f), StringComparer.CurrentCultureIgnoreCase).ToArray();
            string temp = PictureDir + ".new";
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
            Directory.CreateDirectory(temp);
            for (int i = 0; i < files.Length; i++)
            {
                using (Image.FromFile(files[i])) { }      // fails if it is not a picture
                File.Copy(files[i], Path.Combine(temp, i.ToString("000") + Path.GetExtension(files[i])));
            }
            if (Directory.Exists(PictureDir)) Directory.Delete(PictureDir, true);
            Directory.Move(temp, PictureDir);
            File.Delete(OldPicture);
        }

        static string Clean(string s) { return s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim(); }

        // Keep a copy of shortcut files, so they work even if the desktop is cleaned up
        public static string Keep(string file)
        {
            string ext = Path.GetExtension(file).ToLowerInvariant();
            if (ext != ".lnk" && ext != ".url") return file;
            string dir = In(Dir, "Shortcuts");
            Directory.CreateDirectory(dir);
            string copy = Path.Combine(dir, Path.GetFileName(file));
            if (string.Equals(copy, file, StringComparison.OrdinalIgnoreCase)) return file;
            for (int n = 2; File.Exists(copy); n++)
                copy = Path.Combine(dir, Path.GetFileNameWithoutExtension(file) + " " + n + ext);
            File.Copy(file, copy);
            return copy;
        }

        // ---------- Backup: everything in one zip file that can also be restored on another PC ----------

        static readonly string[] BackupDirs = { "Backgrounds", "Icons", "Shortcuts" };

        public static void Backup(string file)
        {
            string temp = file + ".new";
            using (var zip = new ZipArchive(File.Create(temp), ZipArchiveMode.Create))
            {
                foreach (var f in new[] { ListFile, SettingsFile }) if (File.Exists(f)) Put(zip, f, NewName(Path.GetFileName(f)));
                foreach (var d in BackupDirs)
                    if (Directory.Exists(In(Dir, d)))
                        foreach (var f in Directory.GetFiles(In(Dir, d))) Put(zip, f, d + "/" + Path.GetFileName(f));
                if (File.Exists(OldPicture)) Put(zip, OldPicture, "Backgrounds/000.jpg");
            }
            if (File.Exists(file)) File.Delete(file);
            File.Move(temp, file);
        }

        static void Put(ZipArchive zip, string file, string name)
        {
            using (var to = zip.CreateEntry(name).Open()) { var b = File.ReadAllBytes(file); to.Write(b, 0, b.Length); }
        }

        // Restores a backup (zip) or just a list of shortcuts (txt). Returns false if the file is neither.
        public static bool Restore(string file, bool commands)
        {
            if (Shared != null) Rename(Dir);
            bool zipped = Path.GetExtension(file).ToLowerInvariant() == ".zip";
            string temp = Path.Combine(Dir, "Restoring");
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
            Directory.CreateDirectory(temp);
            try
            {
                // Unpack next to it first, and take only the files and folders that belong
                if (!zipped) File.Copy(file, Path.Combine(temp, "shortcuts.txt"));
                else using (var zip = new ZipArchive(File.OpenRead(file), ZipArchiveMode.Read))
                    foreach (var e in zip.Entries)
                    {
                        var part = e.FullName.Replace('\\', '/').Split('/');
                        part[0] = NewName(part[0]);     // older backups
                        string to = null;
                        if (part.Length == 1 && (part[0] == "shortcuts.txt" || part[0] == "settings.txt")) to = Path.Combine(temp, part[0]);
                        if (part.Length == 2 && BackupDirs.Contains(part[0]) && part[1] != "" && part[1] == Path.GetFileName(part[1]) && part[1] != "..")
                            to = Path.Combine(temp, part[0], part[1]);
                        if (to == null) continue;
                        Directory.CreateDirectory(Path.GetDirectoryName(to));
                        using (var from = e.Open()) using (var o = File.Create(to)) from.CopyTo(o);
                    }

                var list = Read(Path.Combine(temp, "shortcuts.txt"));
                if (list == null) return false;

                // Copied shortcut files are in another user's folder if the backup is from another PC
                foreach (var s in Shortcut.Flat(list))
                {
                    var m = Regex.Match(s.Target, @"\\EasyDesktop\\(Genveje|Shortcuts)\\([^\\]+)$");
                    if (m.Success) s.Target = Path.Combine(In(Dir, "Shortcuts"), m.Groups[2].Value);
                }
                if (zipped)
                {
                    foreach (var d in BackupDirs)
                    {
                        string from = Path.Combine(temp, d), to = In(Dir, d);
                        if (d != "Shortcuts" && Directory.Exists(to)) Directory.Delete(to, true);     // old copies still use the files in Shortcuts
                        if (!Directory.Exists(from)) continue;
                        Directory.CreateDirectory(to);
                        foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
                    }
                    File.Delete(OldPicture);
                    string settings = Path.Combine(temp, "settings.txt");
                    if (File.Exists(settings) && !commands) File.WriteAllLines(settings, File.ReadAllLines(settings, Encoding.UTF8).Where(l => !IsAsk(l)).ToArray(), new UTF8Encoding(false));
                    if (File.Exists(settings)) { File.Copy(settings, SettingsFile, true); Load(); }
                }
                ReadAsk(list);
                return Save(list);
            }
            finally { Directory.Delete(temp, true); }
        }

        // The first time the program runs. If the user deletes the shortcut later, it does not come back.
        public static void DesktopShortcut()
        {
            if (StoreApp.Is) return;        // it is in the start menu
            try
            {
                string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "EasyDesktop.lnk");
                // Started directly from the zip file, the program lies in a temporary folder that disappears
                if (File.Exists(file) || Application.StartupPath.StartsWith(Path.GetTempPath().TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return;
                var type = Type.GetTypeFromProgID("WScript.Shell");
                object shell = Activator.CreateInstance(type);
                object link = type.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { file });
                Action<string, string> set = (name, value) => link.GetType().InvokeMember(name, System.Reflection.BindingFlags.SetProperty, null, link, new object[] { value });
                set("TargetPath", Application.ExecutablePath);
                set("Arguments", StartOptions.Trim());
                set("WorkingDirectory", Application.StartupPath);
                link.GetType().InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, link, null);
            }
            catch { }       // the program works without it
        }

        public static bool AutoStart
        {
            get
            {
                try { if (StoreApp.Is) return StoreApp.AutoStart; using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("EasyDesktop") != null; }
                catch { return false; }
            }
            set
            {
                if (StoreApp.Is) { StoreApp.AutoStart = value; return; }
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                    if (value) k.SetValue("EasyDesktop", "\"" + Application.ExecutablePath + "\"" + StartOptions + (WaitScreen.Wanted ? " " + WaitScreen.Option : ""));
                    else k.DeleteValue("EasyDesktop", false);
            }
        }
    }

    // =====================================================================
    //  Look
    // =====================================================================
    static class Ui
    {
        public static Color Bg, Card, Hover, Border, Txt, Dim, Accent;
        internal static readonly float Scale;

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
            if (Store.Accent != "") try { Accent = ColorTranslator.FromHtml(Store.Accent); } catch { }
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

        // The background is scaled once; every part of the window draws its own section of it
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
                g.FillRectangle(b, 0, 0, w, header);    // so the clock and buttons can always be read
            }
        }

        // Panels that lie on top of the board and need a calmer background
        public static readonly List<Control> Menu = new List<Control>();

        public static bool HasBack { get { return back != null; } }

        public static void PaintBack(Graphics g, Control c)
        {
            if (back == null || c.FindForm() != backForm) { g.Clear(Bg); return; }
            int x = 0, y = 0;
            bool menu = false;
            for (var p = c; p != null && p != backForm; p = p.Parent) { x += p.Left; y += p.Top; menu |= Menu.Contains(p); }
            g.DrawImage(back, new Rectangle(0, 0, c.Width, c.Height), new Rectangle(x, y, c.Width, c.Height), GraphicsUnit.Pixel);
            if (menu) using (var b = new SolidBrush(Color.FromArgb(225, Bg))) g.FillRectangle(b, 0, 0, c.Width, c.Height);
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

    // Holds the board. It scrolls only when FitBoard says so, never because something gets the focus.
    class BoardPanel : Panel
    {
        protected override Point ScrollToControl(Control c) { return DisplayRectangle.Location; }
    }

    // Small text at the bottom right: who is logged in, the name of the PC and what it is. The gear opens the editing view.
    class InfoLine : Control
    {
        static readonly Font Icons = new Font("Segoe MDL2 Assets", 11f);
        bool gear, over;
        public event Action GearClicked;

        public InfoLine()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            Font = new Font("Segoe UI", 9f);
        }

        Rectangle Gear { get { return gear ? new Rectangle(Width - Height, 0, Height, Height) : Rectangle.Empty; } }

        public void Set(string text, bool withGear)
        {
            Text = text;
            gear = withGear;
            int high = Ui.U(30);
            Size = new Size(TextRenderer.MeasureText(text, Font).Width + Ui.U(16) + (gear ? high : 0), high);
        }

        protected override void OnMouseMove(MouseEventArgs e) { Hover(Gear.Contains(e.Location)); base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { Hover(false); base.OnMouseLeave(e); }
        void Hover(bool on) { if (over == on) return; over = on; Cursor = on ? Cursors.Hand : Cursors.Default; Invalidate(); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Left && Gear.Contains(e.Location) && GearClicked != null) GearClicked();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.PaintBack(g, this);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Ui.Box(g, ClientRectangle, 8, Ui.Card, Ui.Border, 1);
            const TextFormatFlags middle = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Width - Gear.Width, Height), Ui.Dim, middle);
            if (gear) TextRenderer.DrawText(g, "\uE713", Icons, Gear, over ? Ui.Accent : Ui.Txt, middle);
        }
    }

    class BackFlow : FlowLayoutPanel
    {
        public BackFlow() { DoubleBuffered = true; ResizeRedraw = true; }
        protected override void OnPaintBackground(PaintEventArgs e) { Ui.PaintBack(e.Graphics, this); }
    }

    // Some programs first start a small launcher, which then opens the real window (e.g. games).
    // Windows does not always let that one come to the front, so it ends up behind EasyDesktop. Here it is brought forward.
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

        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);

        static Timer timer;
        static DateTime until;
        static HashSet<IntPtr> known;
        static readonly List<IntPtr> waiting = new List<IntPtr>();      // new windows that have not been in front yet
        static IntPtr last;
        static int inFront;     // how many times in a row the same window has been in front
        static int tries;       // Windows blinks on the taskbar when it says no, so it is not asked again and again
        public static DateTime Appeared;        // when something last came in front of EasyDesktop

        // Brings the window of a program forward. Also true if the program is just starting and has no window yet.
        public static bool Raise(string program)
        {
            try
            {
                var starting = false;
                var ids = new HashSet<int>();
                foreach (var p in Process.GetProcessesByName(program))
                    using (p)
                    {
                        ids.Add(p.Id);
                        try { starting |= (DateTime.Now - p.StartTime).TotalSeconds < 30; } catch { }
                    }
                if (ids.Count == 0) return false;
                var found = Windows(true).FirstOrDefault(h => { int id; GetWindowThreadProcessId(h, out id); return ids.Contains(id); });
                if (found == IntPtr.Zero) return starting;
                if (IsIconic(found)) ShowWindow(found, 9);
                SetForegroundWindow(found);
                return true;
            }
            catch { return false; }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder name, int size);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr process, ref int size, StringBuilder id);

        // If the program of the tile is already open with an ordinary window, that window is brought forward. Otherwise false.
        public static bool RaiseProgram(Shortcut s)
        {
            try
            {
                string exe = ProgramOf(s);
                if (exe == null && s.Kind != "app") return false;
                var found = Windows(true).FirstOrDefault(h => !IsDialog(h) && IsProgram(h, exe, s.Kind == "app" ? s.Target : null));
                if (found == IntPtr.Zero) return false;
                if (IsIconic(found)) ShowWindow(found, 9);
                SetForegroundWindow(found);
                return true;
            }
            catch { return false; }
        }

        // The .exe file that the tile starts. null if it is something else, or if it is started with options:
        // then the same program can be used for different things, such as a game in a launcher or a website in a browser.
        static string ProgramOf(Shortcut s)
        {
            string exe = s.Target;
            if (s.Kind == "app")
            {
                dynamic item = ((dynamic)Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"))).NameSpace("shell:AppsFolder").ParseName(s.Target);
                if (item == null) return null;
                exe = item.ExtendedProperty("System.Link.TargetParsingPath") as string;
                string options = item.ExtendedProperty("System.Link.Arguments") as string;
                if (!string.IsNullOrEmpty(options)) return Launched(exe, options);
            }
            else if (exe.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                dynamic link = ((dynamic)Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"))).CreateShortcut(Store.Near(exe));
                exe = link.TargetPath;
                if (!string.IsNullOrEmpty((string)link.Arguments)) return Launched(exe, (string)link.Arguments);
            }
            // Explorer is always running, because it is also the desktop, and the windows of a browser can be websites from other tiles
            if (string.IsNullOrEmpty(exe) || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                || Regex.IsMatch(Path.GetFileName(exe), @"^(explorer|msedge|chrome|firefox|brave|opera|vivaldi)\.exe$", RegexOptions.IgnoreCase)) return null;
            return Path.GetFullPath(exe);
        }

        // Discord and others are started by an updater: Update.exe --processStart Discord.exe. The program itself is in a folder
        // below with the version in its name, so that part is a *.
        static string Launched(string exe, string options)
        {
            var m = Regex.Match(options, @"^\s*--processStart[ =]+""?([^""\\/ ]+\.exe)""?\s*$", RegexOptions.IgnoreCase);
            if (!m.Success || string.IsNullOrEmpty(exe) || !Path.GetFileName(exe).Equals("Update.exe", StringComparison.OrdinalIgnoreCase)) return null;
            return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(exe)), "*", m.Groups[1].Value);
        }

        static bool IsFile(string path, string exe)
        {
            int star = exe.IndexOf('*');
            return star < 0 ? string.Equals(path, exe, StringComparison.OrdinalIgnoreCase)
                : path.StartsWith(exe.Substring(0, star), StringComparison.OrdinalIgnoreCase) && path.EndsWith(exe.Substring(star + 1), StringComparison.OrdinalIgnoreCase);
        }

        // EasyDesktop itself, or the taskbar and the desktop, which Windows can choose when a small start window closes
        static bool IsFree(IntPtr front, Form form)
        {
            if (front == form.Handle || front == IntPtr.Zero) return true;
            var name = new StringBuilder(64);
            GetClassName(front, name, name.Capacity);
            return new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Progman", "WorkerW" }.Contains(name.ToString());
        }

        static bool IsDialog(IntPtr h)
        {
            var name = new StringBuilder(64);
            GetClassName(h, name, name.Capacity);
            return name.ToString() == "#32770";
        }

        static bool IsProgram(IntPtr h, string exe, string app)
        {
            int id;
            GetWindowThreadProcessId(h, out id);
            var process = OpenProcess(0x1000, false, id);      // enough to see the name, also for programs run as administrator
            if (process == IntPtr.Zero) return false;
            try
            {
                int size = 1024;
                var text = new StringBuilder(size);
                if (exe != null && QueryFullProcessImageName(process, 0, text, ref size) && IsFile(text.ToString(), exe)) return true;
                size = 1024;
                return app != null && GetApplicationUserModelId(process, ref size, text) == 0 && string.Equals(text.ToString(), app, StringComparison.OrdinalIgnoreCase);
            }
            finally { CloseHandle(process); }
        }

        // The user has clicked in EasyDesktop, so nothing more may come in front by itself
        public static void Forget() { waiting.Clear(); }

        // Ordinary windows: visible, with a title, and not tool windows or hidden apps
        static HashSet<IntPtr> Windows(bool minimised = false)
        {
            var found = new HashSet<IntPtr>();
            EnumWindows((h, l) =>
            {
                int hidden;
                if (IsWindowVisible(h) && (minimised || !IsIconic(h)) && GetWindow(h, 4) == IntPtr.Zero && GetWindowTextLength(h) > 0 && (GetWindowLong(h, -20) & 0x08000080) == 0
                    && (DwmGetWindowAttribute(h, 14, out hidden, 4) != 0 || hidden == 0)) found.Add(h);
                return true;
            }, IntPtr.Zero);
            return found;
        }

        // Called when a tile has been clicked. Only windows that open within the next three minutes are brought forward,
        // and only while EasyDesktop itself is in front, so a window never covers something in use.
        public static void Follow(Form form)
        {
            try
            {
                AllowSetForegroundWindow(-1);
                known = Windows();
                waiting.Clear();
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
                            var fresh = now.Where(h => !known.Contains(h)).ToList();
                            if (fresh.Count > 0) tries = 0;
                            waiting.AddRange(fresh);
                            known = now;
                            // A program can show a small start window first. When that closes, EasyDesktop may get in front of the real one.
                            // So a window is waited for until it has been in front for a moment.
                            var front = GetForegroundWindow();
                            inFront = front == last ? inFront + 1 : 0;
                            waiting.RemoveAll(h => !now.Contains(h) || (h == front && inFront >= 5));
                            last = front;
                            if (!form.IsHandleCreated) return;
                            if (!IsFree(front, form)) Appeared = DateTime.UtcNow;
                            else if (waiting.Count > 0 && ++tries <= 4) SetForegroundWindow(waiting[waiting.Count - 1]);
                        }
                        catch { timer.Stop(); }
                    };
                }
                timer.Start();
            }
            catch { }
        }
    }

    // Turn off and restart. If Windows is waiting to finish an update, it is included.
    static class Power
    {
        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct Privilege { public int Count; public long Luid; public int Attr; }
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr process, int access, out IntPtr token);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool LookupPrivilegeValue(string system, string name, out long luid);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool AdjustTokenPrivileges(IntPtr token, bool all, ref Privilege p, int size, IntPtr old, IntPtr oldSize);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern uint InitiateShutdown(string machine, string message, int seconds, int flags, uint reason);

        static volatile bool asked;      // the answer from Windows Update

        // Asks Windows Update itself. It can be slow, so it is done in the background.
        public static void Ask()
        {
            ThreadPool.QueueUserWorkItem(o =>
            {
                try
                {
                    var type = Type.GetTypeFromProgID("Microsoft.Update.SystemInfo");
                    asked = type != null && (bool)type.InvokeMember("RebootRequired", System.Reflection.BindingFlags.GetProperty, null, Activator.CreateInstance(type), null);
                }
                catch { }
            });
        }

        // Windows sets these when an update is ready to be finished. They are only read.
        public static bool UpdateReady
        {
            get
            {
                if (StoreApp.Is) return false;      // the Store allows only documented ways, and there is none for this
                if (asked) return true;
                // The start menu uses this one to show "Update and shut down"
                try
                {
                    using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                    using (var k = root.OpenSubKey(@"SOFTWARE\Microsoft\WindowsUpdate\Orchestrator"))
                        if (k != null && Convert.ToInt32(k.GetValue("ShutdownFlyoutOptions", 0)) != 0) return true;
                }
                catch { }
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
            if (update) { WithUpdate(restart); return; }
            using (var p = Process.Start(new ProcessStartInfo("shutdown.exe", (restart ? "/r" : "/s") + " /t 0") { UseShellExecute = false, CreateNoWindow = true }))
                if (p.WaitForExit(4000) && p.ExitCode != 0 && p.ExitCode != 1115) throw new System.ComponentModel.Win32Exception(p.ExitCode);     // 1115 = already on its way
        }

        [DllImport("ole32.dll")] static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, int context, ref Guid iid, out IntPtr result);
        [DllImport("ole32.dll")] static extern int CoSetProxyBlanket(IntPtr proxy, uint authn, uint authz, IntPtr principal, uint level, uint impersonation, IntPtr identity, uint capabilities);
        delegate int CreateManager(IntPtr self, out IntPtr manager);
        delegate int ModifyFlags(IntPtr self, int flags, out int changed);

        static T Method<T>(IntPtr o, int slot) where T : class
        {
            return Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), slot * IntPtr.Size), typeof(T)) as T;
        }

        // Windows Update must be told before the PC turns off; otherwise Windows 11 leaves the update for later. The start menu does the same.
        // Microsoft has not documented it. The interfaces and their order are from Open-Shell (MIT licence), MenuCommands.cpp.
        static int TellWindowsUpdate(int flags, StringBuilder log)
        {
            IntPtr session = IntPtr.Zero, unknown = IntPtr.Zero;
            try
            {
                Guid clsid = new Guid("b91d5831-b1bd-4608-8198-d72e155020f7"), iid = new Guid("07F3AFAC-7C8A-4CE7-A5E0-3D24EE8A77E0");
                int hr = CoCreateInstance(ref clsid, IntPtr.Zero, 4, ref iid, out session);     // 4 = in its own process
                log.AppendLine("session 0x" + hr.ToString("X"));
                if (hr < 0) return flags;
                Allow(session);
                hr = Method<CreateManager>(session, 6)(session, out unknown);
                log.AppendLine("manager 0x" + hr.ToString("X"));
                if (hr < 0 || unknown == IntPtr.Zero) return flags;
                // Windows 11 first, then Windows 10: the same method lies in two different places
                var kinds = new[] { new KeyValuePair<string, int>("B96BA95F-9479-4656-B7A1-6F3A69091910", 34), new KeyValuePair<string, int>("833EE9A0-2999-432C-8EF2-87A8EC2D748D", 33) };
                foreach (var k in kinds)
                {
                    IntPtr manager;
                    var id = new Guid(k.Key);
                    if (Marshal.QueryInterface(unknown, in id, out manager) < 0) continue;
                    try
                    {
                        Allow(manager);
                        int changed;
                        hr = Method<ModifyFlags>(manager, k.Value)(manager, flags, out changed);
                        log.AppendLine("flags 0x" + hr.ToString("X") + " -> 0x" + changed.ToString("X"));
                        return hr >= 0 && (changed & 12) != 0 ? changed : flags;
                    }
                    finally { Marshal.Release(manager); }
                }
                log.AppendLine("no known manager");
            }
            catch (Exception ex) { log.AppendLine(ex.GetType().Name + " " + ex.Message); }
            finally
            {
                if (unknown != IntPtr.Zero) Marshal.Release(unknown);
                if (session != IntPtr.Zero) Marshal.Release(session);
            }
            return flags;
        }

        // Lets Windows Update see who is asking
        static void Allow(IntPtr proxy) { CoSetProxyBlanket(proxy, 0xFFFFFFFF, 0xFFFFFFFF, new IntPtr(-1), 0, 3, IntPtr.Zero, 0x800); }

        static void WithUpdate(bool restart)
        {
            var log = new StringBuilder(DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " EasyDesktop " + Program.Version + ", Windows " + Environment.OSVersion.Version + (restart ? ", restart\r\n" : ", turn off\r\n"));
            uint error;
            try
            {
                using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var k = root.OpenSubKey(@"SOFTWARE\Microsoft\WindowsUpdate\Orchestrator"))
                    foreach (var n in new[] { "ShutdownFlyoutOptions", "EnhancedShutdownEnabled" }) log.AppendLine(n + " " + (k == null ? "" : k.GetValue(n, "-")));
                IntPtr token;
                if (OpenProcessToken(GetCurrentProcess(), 0x28, out token))     // adjust and query privileges
                    try
                    {
                        var p = new Privilege { Count = 1, Attr = 2 };
                        if (LookupPrivilegeValue(null, "SeShutdownPrivilege", out p.Luid)) AdjustTokenPrivileges(token, false, ref p, 0, IntPtr.Zero, IntPtr.Zero);
                    }
                    finally { CloseHandle(token); }
                // 0x40 = install updates, 4 = restart, 8 = turn off, 0x2000 = sign in again afterwards if Windows is set to do so. The reason is "planned".
                int flags = TellWindowsUpdate(0x2040 | (restart ? 4 : 8), log);
                error = InitiateShutdown(null, null, 0, flags, 0x80000000);
                if (error == 1190) error = InitiateShutdown(null, null, 0, flags | 0x20, 0x80000000);     // instead of one that is already planned
                log.AppendLine("result " + error);
            }
            finally { try { File.WriteAllText(Path.Combine(Store.Local, "update-log.txt"), log.ToString()); } catch { } }     // only to find out why, if the update does not come
            if (error != 0 && error != 1115) throw new System.ComponentModel.Win32Exception((int)error);
        }
    }

    class Btn : Button
    {
        bool over;
        public bool Main;
        public string Symbol = "";      // "/s" = red turn-off icon, "/r" = yellow restart icon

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

        // In the main window, Space and Enter must not press a button by accident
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
            var room = ClientRectangle;
            if (Symbol == "/s" || Symbol == "/r") room = new Rectangle(Ui.U(52), 0, Width - Ui.U(60), Height);
            TextRenderer.DrawText(g, Text, Font, room, Main ? (Store.Dark ? Color.Black : Color.White) : Ui.Txt,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            if (Symbol == "/s" || Symbol == "/r") DrawSymbol(g);
        }

        void DrawSymbol(Graphics g)
        {
            bool restart = Symbol == "/r";
            int s = Ui.U(34);
            Sign(g, new Rectangle(Ui.U(12), (Height - s) / 2, s, s), restart);
        }

        // A turn-off sign or a round arrow
        static void Sign(Graphics g, Rectangle r, bool restart) { Sign(g, r, restart, restart ? Color.FromArgb(245, 184, 0) : Color.FromArgb(208, 40, 40), false); }
        public static void Sign(Graphics g, Rectangle r, bool restart, Color back, bool round)
        {
            int s = r.Width;
            var front = restart && !round ? Color.FromArgb(40, 32, 0) : Color.White;
            if (round) using (var b = new SolidBrush(back)) g.FillEllipse(b, r); else
            Ui.Box(g, r, 8, back, back, 1);
            float d = s * 0.5f, x = r.X + (s - d) / 2, y = r.Y + (s - d) / 2 + (restart ? 0 : s * 0.03f);
            using (var p = new Pen(front, s * 0.09f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                if (!restart)
                {
                    g.DrawArc(p, x, y, d, d, -50, 280);
                    g.DrawLine(p, x + d / 2, y - s * 0.06f, x + d / 2, y + d * 0.45f);
                    return;
                }
                g.DrawArc(p, x, y, d, d, 0, 290);
            }
            // The arrow head where the circle ends, pointing along the circle
            double a = 290 * Math.PI / 180;
            float ex = x + d / 2 + (float)Math.Cos(a) * d / 2, ey = y + d / 2 + (float)Math.Sin(a) * d / 2, h = s * 0.17f;
            float tx = -(float)Math.Sin(a), ty = (float)Math.Cos(a);
            using (var b = new SolidBrush(front))
                g.FillPolygon(b, new[] { new PointF(ex + tx * h * 1.3f, ey + ty * h * 1.3f), new PointF(ex - ty * h, ey + tx * h), new PointF(ex + ty * h, ey - tx * h) });
        }
    }

    // =====================================================================
    //  Icons - the same large icon that Windows itself shows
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

            // The tile "Internet" gets the browser's own icon, other websites their logo
            string path = s.Kind == "mail" ? Outlook.Find() : s.Kind != "web" ? s.ShellPath : s.Name == "Internet" ? Browser.Exe() : null;
            if (path != null)
                try { return FromShell(path, size); } catch { }
            if (s.Kind == "web" && s.Name != "Internet")
                using (var logo = SiteIcon.Cached(s.Target))
                    if (logo != null) return Fit(logo, size);
            return Letter(s, size);
        }

        // A wide picture (for example of a game) that fills the tile, or null
        public static Image Cover(Shortcut s, int width)
        {
            string own = s.NewIcon ?? OwnIcon.Find(s.Name);
            if ((!Store.Covers && s.Look != Shortcut.Picture) || string.IsNullOrEmpty(own)) return null;
            try
            {
                using (var img = OwnIcon.Load(own))
                {
                    if (s.Look != Shortcut.Picture && img.Width < img.Height * 1.2f) return null;
                    var bmp = new Bitmap(width, Math.Max(1, width * img.Height / img.Width), PixelFormat.Format32bppPArgb);
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(img, 0, 0, bmp.Width, bmp.Height);
                    }
                    return bmp;
                }
            }
            catch { return null; }
        }

        // Windows' own thumbnail: fast, turned the right way, and can also show iPhone pictures if Windows can
        public static Image Thumbnail(string file, int size) { return FromShell(file, size, 9); }     // 8 = thumbnail only, 1 = may be larger

        static Image FromShell(string path, int size) { return FromShell(path, size, 4); }    // 4 = icon only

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

                // Old icons have no transparency; show them as fully opaque
                bool alpha = false;
                for (int i = 3; i < bits.Length && !alpha; i += 4) alpha = bits[i] != 0;
                if (!alpha) for (int i = 3; i < bits.Length; i += 4) bits[i] = 255;

                // Windows delivers the colours either multiplied by the transparency or not. If a colour is
                // greater than the transparency, they are not multiplied; otherwise the edges become jagged.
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

        // Without a logo, a coloured circle with the first letter is shown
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
    //  The board with the big tiles
    // =====================================================================
    class Board : Control
    {
        // A layout of its own is scaled if the screen is not the one it was made on, so it looks the same everywhere
        public static float Zoom = 1;
        static int U(int px) { return Zoom == 1 ? Ui.U(px) : Math.Max(1, (int)Math.Round(Ui.U(px) * Zoom)); }

        public List<Shortcut> Items;
        public bool Editing;
        public event Action AddClicked;
        public event Action<Shortcut> EditClicked, RemoveClicked;

        public void Reset(List<Shortcut> items)
        {
            foreach (var s in Shortcut.Flat(Items))
            {
                if (s.Icon != null) { s.Icon.Dispose(); s.Icon = null; }
                if (s.Cover != null) { s.Cover.Dispose(); s.Cover = null; }
            }
            Items = items;
            group = null;
            over = grabbed = -1;
            dragging = false;
        }

        Shortcut group;     // the open group, whose shortcuts are shown large
        int over = -1, grabbed = -1;
        bool dragging;
        bool pressedOutside, handled, byKey;
        int look;           // the look of the dragged tile before it was moved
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

        // Until something has come in front. Programs can be slow, so they get longer than websites.
        static bool IsOpening(Shortcut s)
        {
            double seconds = (DateTime.UtcNow - s.Opened).TotalSeconds;
            return seconds < 2.5 || (seconds < (s.IsOutlook ? 20 : s.Kind == "app" || s.Kind == "file" ? 10 : 0) && Front.Appeared < s.Opened);
        }

        // Tiles filled by a picture are wider, and then all tiles are
        bool Wide { get { return Items.Any(IsPicture); } }
        bool IsPicture(Shortcut s) { return s.Look == Shortcut.Picture || (Exact && s.Look == 0 && s.Cover != null); }
        int W { get { return U((Wide ? new[] { 250, 300, 360 } : new[] { 170, 220, 290 })[Store.TileSize]); } }
        int High { get { return U((Wide ? new[] { 200, 235, 280 } : new[] { 160, 205, 265 })[Store.TileSize]); } }
        // With a layout of its own the tiles keep their size while editing, so everything can be placed exactly
        bool Exact { get { return Store.Moved || !Store.TopBar; } }
        int H { get { return High + (Editing && !Exact ? U(50) : 0); } }
        static int IconSize { get { return U(new[] { 64, 92, 128 }[Store.TileSize]); } }
        static int Gap { get { return U(20); } }

        int Count { get { return Items.Count + (Editing && !Exact ? 1 : 0); } }       // with a layout of its own, "Add" is a button in the menu
        int Total { get { return Editing ? Count : Items.Count + Extras.Count; } }
        int Fits(int width) { return Math.Max(1, (width - Gap) / (W + Gap)); }
        int Columns
        {
            get
            {
                int fits = Fits(Width - (HasList ? ListSize.Width : 0));
                return Store.Columns[TileBlock] > 0 ? Math.Min(fits, Store.Columns[TileBlock]) : fits;
            }
        }

        // The height of one row of tiles in daily use
        public int RowHeight { get { return High + Gap; } }

        // ----- The blocks: the tiles, the list of small shortcuts and, without the top bar, the clock -----
        const int TileBlock = 0, ListBlock = 1, ClockBlock = 2;

        // What the top bar otherwise has, as small buttons at the end of the list: text and symbol
        public class Extra { public string Text, Symbol; public Action Run; }
        public readonly List<Extra> Extras = new List<Extra>();
        public string Time = "", Date = "";
        public int Stage;       // the height in daily use. The places are counted from it.
        public event Action LayoutChanged;
        public event Action<bool> Dragging;     // the menu gets out of the way

        bool LooksSmall(int i) { return i < Items.Count && Items[i].Look == Shortcut.Small && !Items[i].IsNews; }
        bool IsFree(int i) { return Exact && i < Items.Count && Items[i].At != null; }
        // Up to 8 in one column, otherwise two
        bool IsColumn(int i) { return IsFree(i) && Items[i].IsGroup && Items[i].Look == Shortcut.Column; }
        static int ColumnRows(Shortcut s) { return s.Children.Count > 8 ? (s.Children.Count + 1) / 2 : Math.Max(1, s.Children.Count); }
        static Size ColumnSize(Shortcut s) { return new Size(SmallW * (s.Children.Count > 8 ? 2 : 1) + (s.Children.Count > 8 ? SmallGap : 0), ColumnRows(s) * (SmallH + SmallGap) - SmallGap); }
        static Rectangle ColumnCell(Shortcut s, Rectangle r, int n) { int rows = ColumnRows(s); return new Rectangle(r.X + n / rows * (SmallW + SmallGap), r.Y + n % rows * (SmallH + SmallGap), SmallW, SmallH); }
        int ChildAt(int i, Point p)
        {
            if (i < 0 || !IsColumn(i)) return -1;
            var r = Cell(i);
            return Items[i].Children.FindIndex(c => ColumnCell(Items[i], r, Items[i].Children.IndexOf(c)).Contains(p));
        }
        const int AllChildren = -2;     // marked with the keyboard
        int overChild = -1;

        // A group becomes a column where its tile is now
        public void Release(Shortcut s)
        {
            if (s.At != null) return;
            int i = Items.IndexOf(s);
            var at = Cell(i).Location;
            Fix();
            s.At = From(at, ColumnSize(s));
        }

        bool IsSmall(int i) { return LooksSmall(i) && !IsFree(i); }
        int SmallCount { get { return Enumerable.Range(0, Items.Count).Count(IsSmall); } }
        bool HasList { get { return Extras.Count > 0 || SmallCount > 0; } }
        bool Has(int block) { return block == TileBlock ? (Editing && !Exact) || Enumerable.Range(0, Items.Count).Any(i => !IsSmall(i) && !IsFree(i)) : block == ListBlock ? HasList : !Store.TopBar && Store.ShowClock; }

        static int SmallW { get { return U(new[] { 170, 185, 200 }[Store.TileSize]); } }
        static int SmallH { get { return U(new[] { 44, 46, 48 }[Store.TileSize]); } }
        static int SmallGap { get { return U(12); } }
        static bool Slim(Rectangle r) { return r.Height < U(80); }

        // One column, or two if one would be too high
        int ListColumns
        {
            get
            {
                if (Store.Columns[ListBlock] > 0) return Math.Min(2, Store.Columns[ListBlock]);
                return ListHeight(1) > Stage ? 2 : 1;
            }
        }
        // How many small shortcuts the first column has. The extra buttons come below them, after a gap.
        int FirstColumn(int columns) { return columns == 1 ? SmallCount : Math.Min(SmallCount, Math.Max(0, (SmallCount + Extras.Count + 1) / 2 - Extras.Count)); }
        int RowTop(int row, int columns)
        {
            int first = FirstColumn(columns);
            return Gap + row * (SmallH + SmallGap) + (Extras.Count > 0 && first > 0 && row >= first ? SmallH / 2 : 0);
        }
        int ListHeight(int columns)
        {
            int first = FirstColumn(columns), rows = Math.Max(first + Extras.Count, SmallCount - first);
            return RowTop(Math.Max(0, rows - 1), columns) + SmallH + Gap;
        }
        Size ListSize { get { int c = ListColumns; return new Size(2 * Gap - SmallGap + c * (SmallW + SmallGap), ListHeight(c)); } }

        static Size ClockSize(string time, string date)
        {
            using (var big = new Font("Segoe UI", Zoom * 44f, FontStyle.Bold))
            using (var mid = new Font("Segoe UI", Zoom * 17f))
                return new Size(Math.Max(TextRenderer.MeasureText(time, big).Width, TextRenderer.MeasureText(date, mid).Width) + 2 * Gap + U(48), 2 * Gap + U(126));
        }

        Size TilesSize(int count)
        {
            int rows, used;
            Slot(-1, count, out rows, out used);
            return new Size(Gap + used * (W + Gap), Gap + rows * (H + Gap));
        }

        Size BlockSize(int block)
        {
            return block == ListBlock ? ListSize : block == ClockBlock ? ClockSize(Time, Date) : TilesSize(Count);
        }

        // Where a block is. It includes the gap around it.
        Rectangle Block(int block)
        {
            var size = BlockSize(block);
            int high = Math.Max(Stage, size.Height);
            if (Store.Place[block] != null)
            {
                return new Rectangle(At(Store.Place[block].Value, size), size);
            }
            if (block == ClockBlock) return new Rectangle(Point.Empty, size);
            // With a picture behind them, the tiles are at the bottom, so faces are not covered
            int free = high - size.Height, top = !Has(ClockBlock) || Store.Place[ClockBlock] != null ? 0 : Math.Min(free, BlockSize(ClockBlock).Height - Gap);
            int left = block == ListBlock ? 0 : Math.Max(0, (Width + (HasList && Store.Place[ListBlock] == null ? ListSize.Width : 0) - size.Width) / 2);
            return new Rectangle(new Point(left, Ui.HasBack ? free : top), size);
        }

        public int NeededHeight
        {
            get
            {
                int most = 0;
                for (int b = 0; b < 3; b++) if (Has(b)) most = Math.Max(most, BlockSize(b).Height);
                if (Editing && Exact) most = Math.Max(most, Stage);
                return most;
            }
        }

        // The buttons on a block while editing: move, columns (not for the clock)
        Rectangle Grip(int block) { return Chip(block, 0); }
        Rectangle Chip(int block, int n)
        {
            if (n == 1 && block == ClockBlock) return Rectangle.Empty;
            var at = new[] { 0, 84, 224 };
            var r = Block(block);
            int all = U(at[block == ClockBlock ? 1 : 2]);
            int x = Math.Max(0, Math.Min(r.X + Gap, Width - all)), y = Math.Max(0, r.Y + U(2));
            return new Rectangle(x + U(at[n]), y, U(at[n + 1] - at[n] - 4), U(34));
        }

        int held = -1;      // the block that is being moved
        Point heldAt;
        int lineX = -1, lineY = -1;

        // Fix all blocks where they are, so the others do not jump when one is moved
        void Fix()
        {
            var now = Enumerable.Range(0, 3).Select(b => Has(b) ? Block(b) : Rectangle.Empty).ToArray();
            for (int b = 0; b < 3; b++) if (Store.Place[b] == null && Has(b)) Put(b, now[b].Location);
            if (LayoutChanged != null) LayoutChanged();
        }

        void Put(int block, Point at) { Store.Place[block] = From(at, BlockSize(block)); }

        Point At(PointF p, Size size)
        {
            int x = Math.Max(0, Width - size.Width), y = Math.Max(0, Stage - size.Height);
            return new Point(p.X >= 1 ? x : Math.Min(x, (int)Math.Round(p.X * Width)), p.Y >= 1 ? y : Math.Min(y, (int)Math.Round(p.Y * Stage)));
        }

        PointF From(Point at, Size size)
        {
            int x = Width - size.Width;
            return new PointF(x <= 0 ? 0 : at.X >= x - 1 ? 1 : Math.Max(0, at.X / (float)Width), Math.Max(0, Math.Min(1, at.Y / (float)Stage)));
        }

        // If the clock is behind the menu, it gets the first free place beside it
        public void FindClock(Rectangle menu)
        {
            var size = BlockSize(ClockBlock);
            if (!Block(ClockBlock).IntersectsWith(menu)) return;
            int from = menu.Y > Height / 2 ? 0 : menu.Bottom, to = menu.Y > Height / 2 ? menu.Y : Stage;
            var taken = Enumerable.Range(0, Items.Count + Extras.Count).Select(i => i < Items.Count ? Cell(i) : ListCell(i - Items.Count, true)).ToList();
            for (int y = from; y + size.Height <= to; y += Gap)
                for (int x = 0; x + size.Width <= Width; x += Gap)
                    if (!taken.Any(c => c.IntersectsWith(new Rectangle(x, y, size.Width, size.Height)))) { Put(ClockBlock, new Point(x, y)); return; }
            Put(ClockBlock, new Point((Width - size.Width) / 2, from));
        }

        // Close to an edge, the middle or another block, it falls into place
        static int Snap(int at, int size, int room, IEnumerable<int> starts, IEnumerable<int> ends, out int line)
        {
            line = -1;
            int best = U(16), to = at;
            var all = new List<int[]> { new[] { 0, 0 }, new[] { (room - size) / 2, room / 2 }, new[] { room - size, room - 1 } };
            foreach (int s in starts) { all.Add(new[] { s, s }); all.Add(new[] { s - size, s }); }
            foreach (int e in ends) { all.Add(new[] { e, e }); all.Add(new[] { e - size, e }); }
            foreach (var a in all)
                if (a[0] >= 0 && a[0] <= room - size && Math.Abs(a[0] - at) < best) { best = Math.Abs(a[0] - at); to = a[0]; line = a[1]; }
            return to;
        }

        void MoveBlock(Point p)
        {
            var size = BlockSize(held);
            var others = Enumerable.Range(0, 3).Where(b => b != held && Has(b)).Select(Block).ToList();
            int x = Snap(p.X - heldAt.X, size.Width, Width, others.Select(o => o.X), others.Select(o => o.Right), out lineX);
            int y = Snap(p.Y - heldAt.Y, size.Height, Math.Max(Stage, size.Height), others.Select(o => o.Y), others.Select(o => o.Bottom), out lineY);
            Put(held, new Point(x, y));
            // The view follows along near the edge
            var panel = Parent as ScrollableControl;
            if (panel != null && panel.AutoScroll)
            {
                int now = -panel.AutoScrollPosition.Y, seen = p.Y - now, step = U(24);
                if (seen < step * 2 && now > 0) panel.AutoScrollPosition = new Point(0, Math.Max(0, now - step));
                else if (seen > panel.ClientSize.Height - step * 2) panel.AutoScrollPosition = new Point(0, now + step);
            }
            Invalidate();
        }

        void PaintHandles(Graphics g)
        {
            if (held >= 0 || dragging)
                using (var pen = new Pen(Ui.Accent, 1))
                {
                    if (lineX >= 0) g.DrawLine(pen, lineX, 0, lineX, Height);
                    if (lineY >= 0) g.DrawLine(pen, 0, lineY, Width, lineY);
                }
            for (int b = 0; b < 3; b++)
            {
                if (!Has(b)) continue;
                var r = Grip(b);
                if (b == held)
                {
                    var all = Block(b);
                    using (var pen = new Pen(Ui.Accent, U(2)) { DashStyle = DashStyle.Dash }) g.DrawRectangle(pen, all.X + 1, all.Y + 1, all.Width - 3, all.Height - 3);
                }
                Ui.Box(g, r, 8, Ui.Accent, Ui.Accent, 1);
                Label(g, L.T("Move"), r, Store.Dark ? Color.Black : Color.White, 11f, FontStyle.Bold);
                int n = b == ListBlock ? ListColumns : Store.Columns[b];
                if (b != ClockBlock) Small(g, n == 0 ? L.T("Columns: Auto") : L.T("Columns: {0}", n), Chip(b, 1));
            }
        }

        bool OnChip(Point p)
        {
            return Editing && group == null && Enumerable.Range(0, 3).Any(b => Has(b) && Enumerable.Range(0, 2).Any(n => Chip(b, n).Contains(p)));
        }

        // Returns true if the point is on a handle or a columns button
        bool Grab(Point p)
        {
            if (!Editing || group != null) return false;
            for (int b = 2; b >= 0; b--)
            {
                if (!Has(b)) continue;
                if (Chip(b, 1).Contains(p))
                {
                    if (b == ListBlock) Store.Columns[b] = ListColumns == 1 ? 2 : 1;
                    else Store.Columns[b] = (Store.Columns[b] + 1) % (Math.Min(12, Fits(Width - (HasList ? ListSize.Width : 0))) + 1);
                    if (LayoutChanged != null) LayoutChanged();
                    return true;
                }
                if (!Grip(b).Contains(p)) continue;
                var before = Grip(b);
                Fix();
                var r = Block(b);
                held = b;
                if (Dragging != null) Dragging(true);
                heldAt = new Point(p.X - before.X + Gap, p.Y - before.Y + U(2));
                Invalidate();
                return true;
            }
            return false;
        }

        void PaintClock(Graphics g)
        {
            var r = Block(ClockBlock);
            r.Inflate(-Gap, -Gap);
            if (Ui.HasBack) Ui.Box(g, r, 14, Color.FromArgb(200, Ui.Bg), Color.FromArgb(0, Ui.Bg), 1);
            Label(g, Time, new Rectangle(r.X, r.Y + U(4), r.Width, U(80)), Ui.Txt, 44f, FontStyle.Bold);
            Label(g, Date, new Rectangle(r.X, r.Y + U(82), r.Width, U(36)), Ui.Txt, 17f, FontStyle.Regular);
        }

        // A small shortcut: the icon with the name beside it
        void SmallTile(Graphics g, Shortcut s, Rectangle r, bool hot, bool buttons = true)
        {
            bool opening = IsOpening(s);
            SmallBox(g, r, hot, opening);
            int m = r.Height - U(18);
            // A group shows its first four icons
            for (int i = 0; i < Math.Min(4, s.Children.Count); i++)
                if (s.Children[i].Icon != null) g.DrawImage(s.Children[i].Icon, new Rectangle(r.X + U(10) + i % 2 * (m / 2 + 1), r.Y + U(9) + i / 2 * (m / 2 + 1), m / 2 - 1, m / 2 - 1));
            if (s.Icon != null) g.DrawImage(s.Icon, new Rectangle(r.X + U(10), r.Y + U(9), m, m));
            SmallText(g, opening ? L.T("Opening…") : s.Name, r, opening ? Ui.Accent : Ui.Txt, Editing && buttons && group == null ? r.Right - EditBtn(r).X : U(8));
            if (!Editing || !buttons) return;
            var e = EditBtn(r); var x = RemoveBtn(r);
            Ui.Box(g, e, 8, Ui.Bg, Ui.Border, 1);
            Ui.Box(g, x, 8, Ui.Bg, Ui.Border, 1);
            float a = e.Width * 0.3f;
            using (var pen = new Pen(Ui.Txt, U(2)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                // A pencil and a cross
                using (var thick = new Pen(Ui.Txt, U(5)) { EndCap = LineCap.Triangle }) g.DrawLine(thick, e.Right - a, e.Y + a, e.X + a, e.Bottom - a);
                g.DrawLine(pen, x.X + a, x.Y + a, x.Right - a, x.Bottom - a);
                g.DrawLine(pen, x.Right - a, x.Y + a, x.X + a, x.Bottom - a);
            }
        }

        void ColumnTile(Graphics g, Shortcut s, Rectangle r, bool hot)
        {
            for (int i = 0; i < s.Children.Count; i++) SmallTile(g, s.Children[i], ColumnCell(s, r, i), hot && (Editing || overChild == AllChildren || overChild == i), false);
            if (!Editing) return;
            var bar = ColumnBar(r);
            var edit = ColumnBtn(bar, 0); var remove = ColumnBtn(bar, 1);
            Small(g, L.T("Edit"), edit);
            Small(g, L.T("Remove"), remove);
        }
        static Rectangle ColumnBtn(Rectangle bar, int n) { return new Rectangle(bar.X + n * (bar.Width / 2), bar.Y, bar.Width / 2 - U(4), U(34)); }

        // The picture fills the tile, with a line in the accent colour and the name below it
        void PictureTile(Graphics g, Shortcut s, Rectangle r, bool hot)
        {
            bool opening = IsOpening(s);
            int name = NameH, line = Math.Max(2, U(3));
            var room = new Rectangle(r.X, r.Y, r.Width, r.Height - name - line);
            float k = Math.Max((float)room.Width / s.Cover.Width, (float)room.Height / s.Cover.Height), cw = s.Cover.Width * k, ch = s.Cover.Height * k;
            using (var p = Ui.Round(new RectangleF(r.X, r.Y, r.Width - 1, r.Height - 1), U(8)))
            {
                var before = g.Save();
                g.SetClip(p, CombineMode.Intersect);
                using (var b = new SolidBrush(Color.FromArgb(235, hot ? Ui.Hover : Ui.Card))) g.FillRectangle(b, r);
                g.IntersectClip(room);
                g.DrawImage(s.Cover, room.X + (room.Width - cw) / 2, room.Y + (room.Height - ch) / 2, cw, ch);
                g.Restore(before);
                using (var b = new SolidBrush(Ui.Accent)) g.FillRectangle(b, r.X, room.Bottom, r.Width - 1, line);
                if (hot || opening) using (var pen = new Pen(Ui.Accent, U(3))) g.DrawPath(pen, p);
            }
            Label(g, opening ? L.T("Opening…") : s.Name, new Rectangle(r.X + U(8), r.Bottom - name, r.Width - U(16), name),
                opening ? Ui.Accent : Ui.Txt, new[] { 12f, 14f, 16f }[Store.TileSize], FontStyle.Bold);
            if (!Editing) return;
            Small(g, L.T("Edit"), EditBtn(ForButtons(s, r)));
            Small(g, L.T("Remove"), RemoveBtn(ForButtons(s, r)));
        }
        static int NameH { get { return U(new[] { 32, 36, 40 }[Store.TileSize]); } }
        Rectangle ForButtons(Shortcut s, Rectangle r) { if (!Slim(r) && s.Cover != null && IsPicture(s)) r.Height -= NameH; return r; }

        static void SmallBox(Graphics g, Rectangle r, bool hot, bool opening)
        {
            var fill = Color.FromArgb(Ui.HasBack ? 225 : 255, hot ? Ui.Hover : Ui.Card);
            Ui.Box(g, r, 6, fill, hot || opening ? Ui.Accent : Ui.HasBack ? fill : Ui.Border, hot || opening ? 2 : 1);
        }

        static void SmallText(Graphics g, string text, Rectangle r, Color c, int right)
        {
            using (var f = new Font("Segoe UI", Zoom * new[] { 11f, 12f, 13f }[Store.TileSize]))
                TextRenderer.DrawText(g, text, f, new Rectangle(r.X + r.Height, r.Y, r.Width - r.Height - right, r.Height), c,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        void ExtraTile(Graphics g, Extra s, Rectangle r, bool hot)
        {
            SmallBox(g, r, hot, false);
            int m = r.Height - U(18);
            var sign = new Rectangle(r.X + U(10), r.Y + U(9), m, m);
            if (s.Symbol == "/p")
            {
                // A small picture with a sun and a mountain
                using (var b = new SolidBrush(Color.FromArgb(70, 150, 215))) g.FillRectangle(b, sign.X, sign.Y + m * 0.1f, m, m * 0.8f);
                using (var b = new SolidBrush(Color.FromArgb(255, 225, 120))) g.FillEllipse(b, sign.X + m * 0.62f, sign.Y + m * 0.2f, m * 0.22f, m * 0.22f);
                using (var b = new SolidBrush(Color.FromArgb(50, 110, 70))) g.FillPolygon(b, new[] { new PointF(sign.X, sign.Y + m * 0.9f), new PointF(sign.X + m * 0.4f, sign.Y + m * 0.38f), new PointF(sign.X + m * 0.8f, sign.Y + m * 0.9f) });
            }
            else if (s.Symbol != "") Btn.Sign(g, sign, s.Symbol != "/s", s.Symbol == "/s" ? Color.FromArgb(208, 40, 40) : s.Symbol == "/r" ? Color.FromArgb(40, 120, 220) : Color.FromArgb(95, 105, 120), true);
            else
                using (var b = new SolidBrush(Ui.Accent))
                    g.FillPolygon(b, new[] { new PointF(sign.X + m * 0.25f, sign.Y + m * 0.12f), new PointF(sign.X + m * 0.85f, sign.Y + m * 0.5f), new PointF(sign.X + m * 0.25f, sign.Y + m * 0.88f) });
            SmallText(g, s.Text, r, Ui.Txt, U(8));
        }

        // News and groups with more than 8 icons take two slots
        int Span(int i) { return i < Items.Count && (Items[i].IsNews || Items[i].Children.Count > 8) ? Math.Min(2, Columns) : 1; }

        // The slot of tile i (X = column, Y = row), and how many rows and columns are used in total
        Point Slot(int i, int count, out int rows, out int used)
        {
            int x = 0, y = 0, columns = Columns;
            var found = Point.Empty;
            used = 1;
            for (int n = 0; n < count; n++)
            {
                if (IsSmall(n) || IsFree(n)) continue;
                int span = Span(n);
                if (x + span > columns) { x = 0; y++; }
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
                if (s.Cover != null) s.Cover.Dispose();
                s.Cover = Icons.Cover(s, U(new[] { 280, 340, 400 }[Store.TileSize]));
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
                        // All tiles for the same site get the logo
                        foreach (var t in Shortcut.Flat(Items).Where(i => i.Kind == "web" && i.Icon != null)) { t.Icon.Dispose(); t.Icon = null; }
                        LoadIcons();
                        Invalidate();
                    });
                }
                catch (InvalidOperationException) { }    // the window is closed or not ready; the logo is stored for next time
            });
        }

        // Item i, then "Add" while editing or the extra buttons in daily use
        Rectangle Cell(int i)
        {
            int extra = Editing ? -1 : i - Items.Count;
            if (IsFree(i))
            {
                var size = IsColumn(i) ? ColumnSize(Items[i]) : LooksSmall(i) ? new Size(SmallW, SmallH) : new Size(Span(i) * (W + Gap) - Gap, H);
                return new Rectangle(At(Items[i].At.Value, size), size);
            }
            if (IsSmall(i) || extra >= 0) return ListCell(IsSmall(i) ? Enumerable.Range(0, i).Count(IsSmall) : extra, extra >= 0);
            int rows, used;
            var at = Slot(i, Count, out rows, out used);
            var all = Block(TileBlock);
            return new Rectangle(all.X + Gap + at.X * (W + Gap), all.Y + Gap + at.Y * (H + Gap), Span(i) * (W + Gap) - Gap, H);
        }

        Rectangle ListCell(int n, bool extra)
        {
            var all = Block(ListBlock);
            int c = ListColumns, first = FirstColumn(c);
            int column = extra || n < first ? 0 : 1, row = extra ? first + n : n - column * first;
            return new Rectangle(all.X + Gap + column * (SmallW + SmallGap), all.Y + RowTop(row, c), SmallW, SmallH);
        }

        // The buttons of a column lie above it
        Rectangle ColumnBar(Rectangle r) { return new Rectangle(r.X, Math.Max(0, r.Y - U(40)), SmallW + U(8), U(56)); }

        Rectangle EditBtn(Rectangle r)
        {
            if (Slim(r)) { int m = U(28); return new Rectangle(r.Right - 2 * m - U(9), r.Y + (r.Height - m) / 2, m, m); }
            return new Rectangle(r.X + U(10), r.Bottom - U(50), r.Width / 2 - U(14), U(40));
        }
        Rectangle RemoveBtn(Rectangle r)
        {
            if (Slim(r)) { int m = U(28); return new Rectangle(r.Right - m - U(6), r.Y + (r.Height - m) / 2, m, m); }
            return new Rectangle(r.X + r.Width / 2 + U(4), r.Bottom - U(50), r.Width / 2 - U(14), U(40));
        }

        // The name of the place in the background. A click opens a page where you can read more.
        Shortcut place;
        string credit = "";
        bool overPlace;

        public void ShowPlace(Spotlight.Place p)
        {
            place = p == null ? null : new Shortcut("web", p.Title, p.Link);
            credit = p == null ? "" : p.Credit;
            Invalidate();
        }

        // Opens the article about the place. Microsoft's own link is only a search and is used when there is no article.
        bool seeking;
        void OpenPlace()
        {
            var p = place;
            if (seeking || IsOpening(p)) return;
            seeking = true;
            p.Opened = DateTime.UtcNow;
            feedback.Start();
            string language = L.Culture.TwoLetterISOLanguageName;
            ThreadPool.QueueUserWorkItem(x =>
            {
                string page = null;
                try { page = Spotlight.Story(p.Name, language); } catch { }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        seeking = false;
                        p.Opened = DateTime.MinValue;
                        if (page != null) p.Target = page;
                        Launch(p);
                    });
                }
                catch (InvalidOperationException) { }
            });
        }

        // At the top right of the picture. Empty when it should not be shown or would cover a tile.
        Rectangle PlaceBox()
        {
            if (place == null || Editing || group != null || Parent == null) return Rectangle.Empty;
            int w = Math.Min(U(430), Width - 2 * Gap);
            var r = new Rectangle(Width - w - U(24), -Top + U(18), w, U(104));
            for (int i = 0; i < Total; i++) if (Cell(i).IntersectsWith(r)) return Rectangle.Empty;
            if (Has(ClockBlock) && Block(ClockBlock).IntersectsWith(r)) return Rectangle.Empty;
            return r;
        }

        void PaintPlace(Graphics g)
        {
            var r = PlaceBox();
            if (r.IsEmpty) return;
            bool opening = IsOpening(place);
            Ui.Box(g, r, 14, Color.FromArgb(overPlace ? 255 : 225, Ui.Card), overPlace || opening ? Ui.Accent : Ui.Border, overPlace || opening ? 3 : 1);
            int x = r.X + U(16), w = r.Width - U(32);
            using (var big = new Font("Segoe UI", Zoom * 14f, FontStyle.Bold))
            using (var mid = new Font("Segoe UI", Zoom * 12f))
            using (var small = new Font("Segoe UI", Zoom * 8.5f))
            {
                var how = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
                TextRenderer.DrawText(g, place.Name, big, new Rectangle(x, r.Y + U(8), w, U(34)), Ui.Txt, how);
                TextRenderer.DrawText(g, opening ? L.T("Opening…") : L.T("Click here to read more"), mid, new Rectangle(x, r.Y + U(42), w, U(28)), Ui.Accent, how);
                TextRenderer.DrawText(g, credit, small, new Rectangle(x, r.Y + U(72), w, U(22)), Ui.Dim, how);
            }
        }

        // What is shown in the open group or the open news tile
        List<Shortcut> Shown { get { return group.IsNews ? group.News.Take(NewsRows).ToList() : group.Children; } }
        int NewsH { get { return U(72); } }
        int NewsRows { get { return Math.Max(1, (Parent.ClientSize.Height - U(60 + 76 + 24)) / NewsH); } }

        // A group is shown with four in each row. The tiles are made lower if they would not fit otherwise.
        int GroupCols { get { return Math.Max(1, Math.Min(group.Children.Count, Math.Min(4, Fits(Width)))); } }
        int GroupRows { get { return Math.Max(1, (group.Children.Count + GroupCols - 1) / GroupCols); } }
        int GroupH { get { return Math.Max(U(110), Math.Min(H, (Parent.ClientSize.Height - U(60 + 72)) / GroupRows - Gap)); } }

        // The open group lies within the visible part of the board
        Rectangle GroupBox()
        {
            if (group.IsNews)
            {
                int nw = Math.Min(Width - 2 * Gap, U(1100)), nh = U(60 + 76) + Math.Max(1, Shown.Count) * NewsH;
                return new Rectangle((Width - nw) / 2, -Top + Math.Max(0, (Parent.ClientSize.Height - nh) / 2), nw, nh);
            }
            int w = GroupCols * (W + Gap) + Gap, h = U(60 + 66) + GroupRows * (GroupH + Gap), view = Parent.ClientSize.Height;
            return new Rectangle((Width - w) / 2, -Top + Math.Max(0, (view - h) / 2), w, h);
        }

        Rectangle GroupCell(int i)
        {
            var b = GroupBox();
            if (group.IsNews) return new Rectangle(b.X + U(16), b.Y + U(60) + i * NewsH, b.Width - U(32), NewsH - U(6));
            return new Rectangle(b.X + Gap + i % GroupCols * (W + Gap), b.Y + U(60) + i / GroupCols * (GroupH + Gap), W, GroupH);
        }

        Rectangle CloseBtn()
        {
            var b = GroupBox();
            return new Rectangle(b.X + (b.Width - U(170)) / 2, b.Bottom - U(66), U(170), U(50));
        }

        public bool GroupOpen { get { return group != null; } }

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
            for (int i = 0; i < Total; i++) if (Cell(i).Contains(p) || (Editing && IsColumn(i) && ColumnBar(Cell(i)).Contains(p))) return i;
            return -1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.PaintBack(g, this);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            if (!Editing && Has(ClockBlock)) PaintClock(g);
            for (int i = 0; i < Extras.Count; i++) ExtraTile(g, Extras[i], ListCell(i, true), !Editing && group == null && over == Items.Count + i);
            for (int i = 0; i < Items.Count; i++)
                if (!(dragging && i == grabbed)) Tile(g, Items[i], Cell(i), group == null && i == over);

            if (Editing && !Exact)
            {
                var r = Cell(Items.Count);
                Ui.Box(g, r, 18, Ui.Bg, over == Items.Count ? Ui.Accent : Ui.Dim, 2);
                int cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2 - U(18), a = U(24);
                using (var pen = new Pen(Ui.Accent, U(6)))
                {
                    g.DrawLine(pen, cx - a, cy, cx + a, cy);
                    g.DrawLine(pen, cx, cy - a, cx, cy + a);
                }
                Label(g, L.T("Add"), new Rectangle(r.X, cy + a, r.Width, U(50)), Ui.Txt, 14f, FontStyle.Bold);
            }
            if (dragging && grabbed >= 0)
            {
                var r = Cell(grabbed);
                Tile(g, Items[grabbed], IsFree(grabbed) ? r : new Rectangle(mouse.X - r.Width / 2, mouse.Y - r.Height / 3, r.Width, r.Height), true);
            }
            if (!Editing && Items.Count == 0)
                Label(g, L.T("Press Ctrl+Shift+T to add shortcuts"), ClientRectangle, Ui.Dim, 16f, FontStyle.Regular);
            PaintPlace(g);
            if (into >= 0)
                using (var pen = new Pen(Ui.Accent, U(3))) { var r = Cell(into); r.Inflate(U(5), U(5)); g.DrawRectangle(pen, r); }
            if (Editing && Has(ClockBlock)) PaintClock(g);       // while editing it lies on top, so it cannot get lost behind a tile
            if (Editing) PaintHandles(g);
            if (group != null) PaintGroup(g);
        }

        void PaintGroup(Graphics g)
        {
            var r = GroupBox();
            using (var b = new SolidBrush(Color.FromArgb(150, 0, 0, 0))) g.FillRectangle(b, ClientRectangle);
            Ui.Box(g, r, 22, Ui.Bg, Ui.Border, 1);
            Label(g, group.Name, new Rectangle(r.X, r.Y, r.Width, U(60)), Ui.Txt, 20f, FontStyle.Bold);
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
            Label(g, L.T("Back"), c, Ui.Txt, 14f, FontStyle.Regular);
        }

        // A headline in a news tile
        Rectangle NewsRow(Rectangle r, int i)
        {
            int head = U(new[] { 30, 36, 44 }[Store.TileSize]), h = (r.Height - (Editing ? U(50) : 0) - head - U(8)) / 3;
            return new Rectangle(r.X + U(8), r.Y + head + i * h, r.Width - U(16), h);
        }

        // A large headline when the news tile is open
        static void NewsLine(Graphics g, Shortcut s, Rectangle r, bool hot)
        {
            bool opening = IsOpening(s);
            Ui.Box(g, r, 12, hot ? Ui.Hover : Ui.Card, hot || opening ? Ui.Accent : Ui.Border, hot || opening ? 3 : 1);
            using (var f = new Font("Segoe UI", Zoom * 16f))
            using (var b = new SolidBrush(opening ? Ui.Accent : Ui.Txt))
            using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord })
                g.DrawString(opening ? L.T("Opening…") : s.Name, f, b, new Rectangle(r.X + U(16), r.Y + U(3), r.Width - U(32), r.Height - U(6)), sf);
        }

        void NewsTile(Graphics g, Shortcut s, Rectangle r, bool hot)
        {
            Ui.Box(g, r, 18, hot ? Ui.Hover : Ui.Card, hot ? Ui.Accent : Ui.Border, hot ? 3 : 1);
            float size = new[] { 10.5f, 12.5f, 16f }[Store.TileSize];
            var first = NewsRow(r, 0);
            Label(g, s.Name, new Rectangle(r.X + U(8), r.Y + U(4), r.Width - U(16), first.Y - r.Y - U(4)), Ui.Accent, size + 1, FontStyle.Bold);
            if (s.News.Count == 0)
                Label(g, L.T(s.NewsFailed ? "The news could not be loaded" : "Loading…"), new Rectangle(first.X, first.Y, first.Width, first.Height * 3), Ui.Dim, size, FontStyle.Regular);
            using (var f = new Font("Segoe UI", Zoom * size))
            using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord })
                for (int i = 0; i < Math.Min(3, s.News.Count); i++)
                {
                    var row = NewsRow(r, i);
                    if (i > 0) using (var pen = new Pen(Ui.Border)) g.DrawLine(pen, row.X + U(8), row.Y, row.Right - U(8), row.Y);
                    using (var b = new SolidBrush(Ui.Txt))
                        g.DrawString(s.News[i].Name, f, b, new Rectangle(row.X + U(8), row.Y + U(2), row.Width - U(16), row.Height - U(4)), sf);
                }
            if (!Editing) return;
            Small(g, L.T("Edit"), EditBtn(r));
            Small(g, L.T("Remove"), RemoveBtn(r));
        }

        public void FetchNews()
        {
            foreach (var s in Items.Where(i => i.IsNews)) Feed.Fetch(s, this, Invalidate);
        }

        // A group tile shows all its icons in two rows
        static void MiniIcons(Graphics g, Shortcut s, Rectangle r)
        {
            int n = Math.Min(s.Children.Count, Shortcut.MaxChildren);
            if (n == 0) return;
            int cols = n <= 4 ? Math.Min(n, 2) : (n + 1) / 2, rows = (n + cols - 1) / cols, gap = U(n <= 4 ? 10 : 7);
            int m = Math.Min((r.Height - gap) / 2, (r.Width - U(16) - (cols - 1) * gap) / cols);
            int top = r.Y + (r.Height - rows * m - (rows - 1) * gap) / 2;
            for (int i = 0; i < n; i++)
            {
                int inRow = Math.Min(cols, n - i / cols * cols), wide = inRow * m + (inRow - 1) * gap;    // the last row is centred
                if (s.Children[i].Icon != null)
                    g.DrawImage(s.Children[i].Icon, new Rectangle(r.X + (r.Width - wide) / 2 + i % cols * (m + gap), top + i / cols * (m + gap), m, m));
            }
        }

        void Tile(Graphics g, Shortcut s, Rectangle r, bool hot)
        {
            if (s.IsNews) { NewsTile(g, s, r, hot); return; }
            if (group == null && IsColumn(Items.IndexOf(s))) { ColumnTile(g, s, r, hot); return; }
            if (Slim(r)) { SmallTile(g, s, r, hot); return; }
            if (s.Cover != null && IsPicture(s)) { PictureTile(g, s, r, hot); return; }
            bool opening = IsOpening(s);
            Ui.Box(g, r, 18, hot ? Ui.Hover : Ui.Card, hot || opening ? Ui.Accent : Ui.Border, hot || opening ? 3 : 1);
            int area = r.Height - (Editing ? U(50) : 0), text = U(new[] { 58, 66, 76 }[Store.TileSize]);
            if (s.IsGroup) MiniIcons(g, s, new Rectangle(r.X, r.Y + U(14), r.Width, area - text - U(12)));
            if (s.Cover != null)
            {
                var room = new Rectangle(r.X + U(4), r.Y + U(4), r.Width - U(8), area - text - U(4));
                float k = Math.Max((float)room.Width / s.Cover.Width, (float)room.Height / s.Cover.Height), cw = s.Cover.Width * k, ch = s.Cover.Height * k;
                var before = g.Save();
                using (var p = Ui.Round(new RectangleF(r.X + U(4), r.Y + U(4), r.Width - U(8), r.Height), U(15))) g.SetClip(p, CombineMode.Intersect);
                g.IntersectClip(room);
                g.DrawImage(s.Cover, room.X + (room.Width - cw) / 2, room.Y + (room.Height - ch) / 2, cw, ch);
                g.Restore(before);
            }
            else if (s.Icon != null)
            {
                int m = Math.Min(IconSize, area - text - U(10));
                g.DrawImage(s.Icon, new Rectangle(r.X + (r.Width - m) / 2, r.Y + U(8) + (area - text - m) / 2, m, m));
            }
            Label(g, opening ? L.T("Opening…") : s.Name, new Rectangle(r.X + U(8), r.Y + area - text, r.Width - U(16), text - U(4)),
                opening ? Ui.Accent : Ui.Txt, new[] { 13f, 16f, 20f }[Store.TileSize], FontStyle.Bold);
            if (Editing)
            {
                Small(g, L.T("Edit"), EditBtn(r));
                Small(g, L.T("Remove"), RemoveBtn(r));
            }
        }

        static void Small(Graphics g, string text, Rectangle r)
        {
            Ui.Box(g, r, 8, Ui.Bg, Ui.Border, 1);
            Label(g, text, r, Ui.Txt, 11f, FontStyle.Regular);
        }

        static void Label(Graphics g, string text, Rectangle r, Color c, float size, FontStyle style)
        {
            using (var f = new Font("Segoe UI", Zoom * size, style))
            using (var b = new SolidBrush(c))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord })
                g.DrawString(text, f, b, r, sf);
        }

        // An icon that is dragged to the list becomes small, and large among the tiles. Anywhere else it gets a place of its own.
        void Carry(Point p)
        {
            var s = Items[grabbed];
            into = -1;
            if (s.Look == Shortcut.Column && s.At != null) { Free(s, p); return; }
            if (!s.IsGroup && !s.IsNews) into = Enumerable.Range(0, Items.Count).Where(i => i != grabbed && IsColumn(i) && Items[i].Children.Count < Shortcut.MaxChildren && Cell(i).Contains(p)).DefaultIfEmpty(-1).First();
            bool list = HasList && !s.IsNews && Block(ListBlock).Contains(p), tiles = !list && Has(TileBlock) && Block(TileBlock).Contains(p);
            if (!Exact && !list) { if (s.Look == Shortcut.Small && tiles) Change(s, look == Shortcut.Small ? 0 : look); return; }
            if (list || tiles)
            {
                int to = list ? Shortcut.Small : s.Look != Shortcut.Small ? s.Look : look == Shortcut.Small ? 0 : look;
                if (s.At == null && s.Look == to) return;
                s.At = null;
                Change(s, to);
                return;
            }
            if (s.At == null) { Fix(); s.At = PointF.Empty; }
            Free(s, p);
        }

        int into = -1;      // the column that the dragged shortcut is held over

        void Free(Shortcut s, Point p)
        {
            s.Look = look;      // only passing the list or the tiles does not change it
            var size = Cell(grabbed).Size;
            var others = Enumerable.Range(0, Items.Count).Where(i => i != grabbed).Select(Cell).ToList();
            int gap = LooksSmall(grabbed) ? SmallGap : Gap;
            int x = Snap(p.X - size.Width / 2, size.Width, Width, others.SelectMany(o => new[] { o.X, o.X - gap }), others.SelectMany(o => new[] { o.Right, o.Right + gap }), out lineX);
            int y = Snap(p.Y - size.Height / 3, size.Height, Stage, others.SelectMany(o => new[] { o.Y, o.Y - gap }), others.SelectMany(o => new[] { o.Bottom, o.Bottom + gap }), out lineY);
            s.At = From(new Point(x, y), size);
        }

        void Change(Shortcut s, int to)
        {
            s.Look = to;
            lineX = lineY = -1;
            if (LayoutChanged != null) LayoutChanged();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            mouse = e.Location;
            if ((held >= 0 || dragging) && (e.Button & MouseButtons.Left) == 0) EndDrag();      // the button was released somewhere else
            if (held >= 0) { MoveBlock(e.Location); return; }
            if (grabbed >= 0 && !dragging && Math.Abs(e.X - down.X) + Math.Abs(e.Y - down.Y) > U(10))
            {
                dragging = true;
                look = Items[grabbed].Look;
                if (Dragging != null) Dragging(true);
            }
            int hit = OnChip(e.Location) ? -1 : Hit(e.Location);
            bool on = PlaceBox().Contains(e.Location);
            if (on != overPlace) { overPlace = on; Cursor = on ? Cursors.Hand : Cursors.Default; Invalidate(); }
            if (dragging)
            {
                Carry(e.Location);
                hit = Hit(e.Location);
                if (hit >= 0 && hit < Items.Count && hit != grabbed && IsSmall(hit) == IsSmall(grabbed) && !IsFree(hit) && !IsFree(grabbed))
                {
                    var s = Items[grabbed];
                    Items.RemoveAt(grabbed);
                    Items.Insert(hit, s);
                    grabbed = hit;
                }
                Invalidate();
            }
            else if (hit != over || ChildAt(hit, e.Location) != overChild)
            {
                overChild = ChildAt(hit, e.Location);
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
            Front.Forget();
            down = e.Location;
            if (Grab(e.Location)) { handled = true; return; }
            int hit = Hit(e.Location);
            if (Editing && hit >= 0 && hit < Items.Count) grabbed = hit;
            if (group != null) pressedOutside = hit < 0;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            bool moved = dragging || handled;
            EndDrag();
            if (moved) return;

            Choose(e.Location);
        }

        void EndDrag()
        {
            if (dragging && into >= 0 && grabbed >= 0)
            {
                var s = Items[grabbed];
                Items[into].Children.Add(s);
                Items.Remove(s);
                s.At = null;
            }
            into = -1;
            bool done = dragging || held >= 0;
            handled = dragging = false;
            held = grabbed = lineX = lineY = -1;
            if (done && Dragging != null) Dragging(false);
            Invalidate();
        }

        void Choose(Point at)
        {
            int hit = Hit(at);
            if (group != null)
            {
                // Back, or a click beside the group, closes it again
                if ((DateTime.UtcNow - groupOpened).TotalMilliseconds < 600) return;
                if (hit == Shown.Count && hit == Hit(down)) CloseGroup();
                else if (hit < 0) { if (pressedOutside && !GroupBox().Contains(at)) CloseGroup(); }
                else if (hit == Hit(down)) Launch(Shown[hit]);
                return;
            }
            if (PlaceBox().Contains(at) && PlaceBox().Contains(down)) { OpenPlace(); return; }
            if (hit < 0 || hit != Hit(down)) return;
            if (!Editing && hit >= Items.Count) { Extras[hit - Items.Count].Run(); return; }
            if (hit == Items.Count) { if (AddClicked != null) AddClicked(); return; }
            var s = Items[hit];
            if (Editing)
            {
                if (IsColumn(hit))
                {
                    var bar = ColumnBar(Cell(hit));
                    if (ColumnBtn(bar, 1).Contains(at)) RemoveClicked(s);
                    else if (ColumnBtn(bar, 0).Contains(at)) EditClicked(s);
                    return;
                }
                var r = ForButtons(s, Cell(hit));
                if (RemoveBtn(r).Contains(at)) RemoveClicked(s);
                else if (EditBtn(r).Contains(at)) EditClicked(s);
                return;
            }
            // One of the shortcuts in a column. With the keyboard, the group opens as usual.
            if (IsColumn(hit) && !byKey)
            {
                int child = ChildAt(hit, at);
                if (child >= 0 && child == ChildAt(hit, down)) Launch(s.Children[child]);
                return;
            }
            if (s.IsNews && s.News.Count == 0) { s.NewsFailed = false; FetchNews(); Invalidate(); return; }     // try again
            if (s.IsGroup || s.IsNews) { group = s; over = -1; groupOpened = DateTime.UtcNow; Invalidate(); return; }
            Launch(s);
        }

        // The arrow keys move the marking between the tiles, and Enter opens the marked one. Only in daily use.
        public bool Key(Keys key)
        {
            bool arrow = key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down;
            if (Editing || (!arrow && key != Keys.Enter)) return false;
            int n = group != null ? Shown.Count + 1 : Total;      // in a group, Back comes last
            if (n == 0) return false;
            if (over >= n) over = -1;
            if (key == Keys.Enter)
            {
                if (over < 0) return false;
                var r = Area(over);
                down = group == null && IsColumn(over) ? new Point(r.X + 1, r.Y + 1) : new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
                byKey = true;
                Choose(down);
                byKey = false;
                return true;
            }
            overChild = AllChildren;
            if (over < 0) over = 0;
            else if (group == null && (HasList || Exact)) over = Nearest(key, n);      // the list and the tiles lie side by side
            else if (key == Keys.Left) over = (over + n - 1) % n;
            else if (key == Keys.Right) over = (over + 1) % n;
            else
            {
                // The nearest tile above or below
                var from = Area(over);
                int best = -1, least = int.MaxValue;
                for (int i = 0; i < n; i++)
                {
                    var r = Area(i);
                    int dy = key == Keys.Up ? from.Y - r.Y : r.Y - from.Y;
                    int far = dy * 4 + Math.Abs(r.X + r.Width / 2 - from.X - from.Width / 2);
                    if (dy > 0 && far < least) { least = far; best = i; }
                }
                if (best >= 0) over = best;
            }
            var panel = Parent as ScrollableControl;
            if (group == null && panel != null && panel.AutoScroll)
            {
                var r = Area(over);
                int y = -panel.AutoScrollPosition.Y;
                if (r.Y < y) panel.AutoScrollPosition = new Point(0, r.Y - Gap);
                else if (r.Bottom > y + panel.ClientSize.Height) panel.AutoScrollPosition = new Point(0, r.Bottom + Gap - panel.ClientSize.Height);
            }
            Invalidate();
            return true;
        }

        // The nearest one in the direction of the arrow, or the same one if there is none
        int Nearest(Keys key, int n)
        {
            var from = Cell(over);
            int best = over, least = int.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var r = Cell(i);
                int dx = r.X + r.Width / 2 - from.X - from.Width / 2, dy = r.Y + r.Height / 2 - from.Y - from.Height / 2;
                bool side = key == Keys.Left || key == Keys.Right;
                int ahead = side ? dx : dy;
                if (key == Keys.Left || key == Keys.Up) ahead = -ahead;
                // Something that lies beside it does not count as above or below
                int apart = side ? Math.Max(r.Y - from.Bottom, from.Y - r.Bottom) : Math.Max(r.X - from.Right, from.X - r.Right);
                int far = ahead + Math.Abs(side ? dy : dx) + 4 * Math.Max(0, apart);
                if (i != over && ahead > 0 && !(apart >= 0 && !side) && far < least) { least = far; best = i; }
            }
            return best;
        }

        // An add-on opens the tile itself: "Opening..." is shown until it says that it is done
        public void Busy(Shortcut s, bool on)
        {
            s.Opened = on ? DateTime.UtcNow.AddMinutes(2) : DateTime.UtcNow;
            feedback.Start();
            if (on) Front.Follow(FindForm()); else Front.Appeared = DateTime.UtcNow.AddMilliseconds(1);
            Invalidate();
        }

        Rectangle Area(int i) { return group == null ? Cell(i) : i < Shown.Count ? GroupCell(i) : CloseBtn(); }

        void Launch(Shortcut s)
        {
            // A double-click must not open the same thing twice, or hit something in a group that has just opened
            if (group != null && (DateTime.UtcNow - groupOpened).TotalMilliseconds < 600) return;
            if (IsOpening(s)) return;
            try
            {
                if (Addons.Open(s)) return;
                bool other = false;
                if (s.Ask != null)
                    using (var d = new ChoiceDialog(s.Name, s.Ask[0], new[] { s.Ask[1], s.Ask[2], L.T("Cancel") }, new[] { "1", "2", "" }, true))
                    {
                        if (d.ShowDialog(FindForm()) != DialogResult.OK || d.Choice == "") return;
                        other = d.Choice == "2";
                    }
                s.Opened = DateTime.UtcNow;
                feedback.Start();
                Front.Follow(FindForm());
                if (other) Command.Run(s); else s.Open();
            }
            catch (Exception ex)
            {
                s.Opened = DateTime.MinValue;
                MessageBox.Show(FindForm(), L.T("\"{0}\" could not be opened.", s.Name) + "\n\n" + ex.Message, "EasyDesktop");
            }
        }
    }

    // =====================================================================
    //  Main window
    // =====================================================================
    class MainForm : Form
    {
        readonly Board board;
        readonly Panel top, scroll;
        readonly FlowLayoutPanel tools;
        readonly Label clock, date, hint;
        bool updateReady;       // Windows has an update ready
        readonly Btn overBtn, nextBtn, switchBtn, offBtn, doneBtn, helpBtn, sizeBtn, lookBtn, fullBtn, autoBtn, pinBtn, picBtn, copyBtn, updateBtn, closeBtn, langBtn, addonBtn, barBtn, tidyBtn, menuBtn, extraBtn, screenBtn, addBtn, shareBtn, infoBtn;
        readonly InfoLine info;
        readonly Timer timer = new Timer { Interval = 1000 }, checkTimer = new Timer { Interval = 5000 }, newsTimer = new Timer { Interval = 10 * 60 * 1000 };
        bool allowClose;
        bool menuDown;          // the menu is at the bottom, so what is at the top can be reached
        Image picture;
        string pictureFile = "";
        string backKey = "";
        int pictureStep = -1;
        string noPictures = "";     // a folder without usable pictures; do not try again and again

        List<Shortcut> Items { get { return board.Items; } }

        public MainForm()
        {
            bool isNew = Store.IsNew;
            if (isNew) Store.DesktopShortcut();
            board = new Board(Store.Load());
            Ui.Use(Store.Dark);
            Text = "EasyDesktop";
            try { Dialog.Own = Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            AutoScaleMode = AutoScaleMode.None;
            MinimumSize = new Size(Ui.U(640), Ui.U(440));
            Size = new Size(Ui.U(1100), Ui.U(720));
            StartPosition = FormStartPosition.CenterScreen;
            AllowDrop = true;

            clock = new Label { BackColor = Color.Transparent, AutoSize = true, Font = new Font("Segoe UI", 32f, FontStyle.Bold), Location = new Point(Ui.U(24), Ui.U(8)) };
            date = new Label { BackColor = Color.Transparent, AutoSize = true, Font = new Font("Segoe UI", 16f), Location = new Point(Ui.U(30), Ui.U(74)) };
            helpBtn = new Btn("?", (s, e) => { using (var d = new HelpDialog()) d.ShowDialog(this); }).NoFocus();
            overBtn = new Btn(L.T("Start over"), (s, e) => StartOver()).NoFocus();
            offBtn = new Btn(L.T("Turn off the computer"), (s, e) => TurnOff()).NoFocus();
            switchBtn = new Btn("", (s, e) => SwitchPicture()).NoFocus();
            nextBtn = new Btn(L.T("Next pictures"), (s, e) => { Collage.Next(); Tick(); }).NoFocus();
            doneBtn = new Btn(L.T("Save and lock"), (s, e) => { if (Store.Screen.IsEmpty) Store.Screen = Now; if (!Store.Save(Items)) return; SetEditing(false);
                if (isNew) { isNew = false; ShowKeys(); } }).NoFocus();
            doneBtn.Main = true;
            top = new BackPanel { Dock = DockStyle.Top, Height = Ui.U(116) };
            top.Controls.AddRange(new Control[] { clock, date, overBtn, offBtn, doneBtn, helpBtn, nextBtn, switchBtn });
            top.Resize += (s, e) => PlaceButtons();

            sizeBtn = new Btn("", (s, e) => { Store.TileSize = (Store.TileSize + 1) % 3; ShowAll(); }).NoFocus();
            lookBtn = new Btn("", (s, e) => PickLook()).NoFocus();
            shareBtn = new Btn("", (s, e) => PickShared()).NoFocus();
            infoBtn = new Btn("", (s, e) => { Store.ShowInfo = !Store.ShowInfo; ShowAll(); }).NoFocus();
            fullBtn = new Btn("", (s, e) => { Store.FullScreen = !Store.FullScreen; ShowAll(); }).NoFocus();
            autoBtn = new Btn("", (s, e) => ToggleAuto()).NoFocus();
            picBtn = new Btn(L.T("Background"), (s, e) => PickPicture()).NoFocus();
            pinBtn = new Btn("", (s, e) => PickPin()).NoFocus();
            copyBtn = new Btn(L.T("Backup"), (s, e) => Backup()).NoFocus();
            updateBtn = new Btn(L.T("Get new version"), (s, e) => RunUpdate()).NoFocus();
            closeBtn = new Btn(L.T("Close program"), (s, e) => Quit()).NoFocus();
            langBtn = new Btn("", (s, e) => PickLanguage()).NoFocus();
            addonBtn = new Btn(L.T("Add-ons"), (s, e) => PickAddon()).NoFocus();
            barBtn = new Btn("", (s, e) => { Store.TopBar = !Store.TopBar; ShowAll(); }).NoFocus();
            tidyBtn = new Btn("", (s, e) => { Array.Clear(Store.Place, 0, Store.Place.Length); Array.Clear(Store.Columns, 0, Store.Columns.Length); foreach (var i in Items) i.At = null; Store.Screen = Size.Empty; ShowAll(); }).NoFocus();
            extraBtn = new Btn("", (s, e) =>
            {
                bool had = Store.ShowClock;
                using (var d = new ButtonsDialog()) if (d.ShowDialog(this) != DialogResult.OK) return;
                ShowAll();
                if (had || !Store.ShowClock) return;
                // A clock that has just been turned on must not appear behind the menu
                var menu = Rectangle.Union(top.Bounds, tools.Bounds);
                menu.Offset(-scroll.Left - board.Left, -scroll.Top - board.Top);
                board.FindClock(menu);
                ShowAll();
            }).NoFocus();
            addBtn = new Btn("", (s, e) => ShowAdd()).NoFocus();
            screenBtn = new Btn("", (s, e) => { using (var d = new ScreensDialog(Monitors.Number(this))) if (d.ShowDialog(this) == DialogResult.OK) ShowAll(); }).NoFocus();
            menuBtn = new Btn("", (s, e) => { menuDown = !menuDown; ShowAll(); }).NoFocus();
            tools = new BackFlow { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(Ui.U(24), Ui.U(4), Ui.U(16), 0), Visible = false };
            tools.Controls.AddRange(new Control[] { addBtn, menuBtn, sizeBtn, lookBtn, picBtn, langBtn, fullBtn, screenBtn, barBtn, infoBtn, extraBtn, tidyBtn, autoBtn, pinBtn, shareBtn, copyBtn, addonBtn, updateBtn, closeBtn });
            tools.Controls.Add(hint = new Label
            {
                BackColor = Color.Transparent, AutoSize = true, Font = new Font("Segoe UI", 11f), Margin = new Padding(Ui.U(6), Ui.U(12), 0, 0),
                Text = ""
            });

            board.AddClicked += ShowAdd;
            board.EditClicked += Edit;
            board.RemoveClicked += Remove;
            board.LayoutChanged += () => { tidyBtn.Visible = Laid; PlaceMenu(); FitBoard(); };
            board.Dragging += on => { if (Floating) { tools.Visible = !on; if (!Store.TopBar) top.Visible = !on; } };
            Resize += (s, e) => PlaceMenu();

            scroll = new BoardPanel { Dock = DockStyle.Fill };
            scroll.Controls.Add(board);
            scroll.Resize += (s, e) => FitBoard();
            scroll.Scroll += (s, e) => board.Invalidate();
            board.LocationChanged += (s, e) => board.Invalidate();

            Controls.Add(info = new InfoLine { Visible = false });     // before the others, because adding them already lays out the window
            info.GearClicked += () => OpenEditing(true);
            Controls.Add(scroll);
            Controls.Add(tools);
            Controls.Add(top);

            // A screen has been connected, removed or changed
            EventHandler changed = (s, e) => { if (IsHandleCreated) BeginInvoke((MethodInvoker)delegate { if (WindowState != FormWindowState.Minimized) ShowAll(); }); };
            SystemEvents.DisplaySettingsChanged += changed;
            FormClosed += (s, e) => SystemEvents.DisplaySettingsChanged -= changed;

            timer.Tick += (s, e) => Tick();
            timer.Start();
            newsTimer.Tick += (s, e) => board.FetchNews();
            newsTimer.Start();
            checkTimer.Tick += (s, e) => { checkTimer.Interval = 6 * 60 * 60 * 1000; Updates.Check(this, ShowUpdate); };
            checkTimer.Start();     // shortly after start and then every six hours
            DragEnter += (s, e) => { if (board.Editing && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            DragDrop += (s, e) => { if (board.Editing) foreach (var f in (string[])e.Data.GetData(DataFormats.FileDrop)) if (Addons.IsAddon(f)) { AddAddon(f); break; } else AddPath(f); };
            Tick();
            if (WaitScreen.Wanted && !WaitScreen.IsDone) Load += (s, e) => new WaitScreen(this, () => picture).Show();
            Shown += (s, e) => { Monitors.Cover(this); board.FetchNews(); UsePicture(); Addons.Start(new AddonHost(this, board, () => picture));
                new Thread(Updates.LoadAll) { IsBackground = true, Priority = ThreadPriority.Lowest }.Start();
                if (isNew && !WaitScreen.Wanted) BeginInvoke((MethodInvoker)delegate { if (Store.Shared == null) Welcome(); else Guide(); }); };
            if (Store.Shared != null)
            {
                sharedTimer.Tick += (s, e) => LookAtShared();
                sharedTimer.Start();
            }
            SetEditing(isNew);      // the first time there is something to set up; otherwise always locked
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            if (WaitScreen.Now != null) { WaitScreen.Now.Key(keys); return true; }     // the keys belong to the screen on top
            if (keys == (Keys.Control | Keys.Shift | Keys.T))
            {
                if (board.Editing) return true;
                OpenEditing(false);
                return true;
            }
            if (keys == (Keys.Control | Keys.Shift | Keys.Q)) { if (board.Editing || PinOk()) Quit(); return true; }
            if (keys == Keys.Escape && board.CloseGroup()) return true;
            if (board.Key(keys)) return true;
            return base.ProcessCmdKey(ref msg, keys);
        }

        // One click must not be enough, so without a PIN the gear asks first
        void OpenEditing(bool ask)
        {
            if (board.Editing) return;
            if (Store.Offline && Store.FromOptions) { MessageBox.Show(this, L.T("The shared folder cannot be reached.") + "\n\n" + Store.Shared, "EasyDesktop"); return; }
            if (ask && Store.Pin == "" && MessageBox.Show(this, L.T("Open the editing view?"), "EasyDesktop", MessageBoxButtons.YesNo, MessageBoxIcon.None, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            if (!PinOk()) return;
            if (Store.Offline) PickShared(); else SetEditing(true);
        }

        void PlaceInfo()
        {
            info.Visible = Store.ShowInfo && !board.Editing;
            if (!info.Visible) return;
            info.Set(Environment.UserName + "  \u00B7  " + Environment.MachineName + " (" + Store.Role + ")", Store.Shared == null || Store.IsServer);
            info.Location = new Point(ClientSize.Width - info.Width - Ui.U(10) - (scroll.AutoScroll ? SystemInformation.VerticalScrollBarWidth : 0), ClientSize.Height - info.Height - Ui.U(10));
            info.BringToFront();
            info.Invalidate();
        }

        public bool PinOk()
        {
            if (Store.Pin == "") return true;
            using (var d = new PinDialog(false)) return d.ShowDialog(this) == DialogResult.OK;
        }

        // Like everything else in the editing view, saved only by "Save and lock"
        void PickLook()
        {
            using (var d = new LookDialog()) if (d.ShowDialog(this) != DialogResult.OK) return;
            // The icons are made again, because wide pictures may now fill their tiles or not
            foreach (var i in Shortcut.Flat(Items))
            {
                if (i.Icon != null) { i.Icon.Dispose(); i.Icon = null; }
                if (i.Cover != null) { i.Cover.Dispose(); i.Cover = null; }
            }
            ShowAll();
        }

        // --- Several PCs with the same setup ---

        // A new PC: use it alone, or together with others
        void Welcome()
        {
            using (var d = new ChoiceDialog(L.T("Welcome to EasyDesktop"), L.T("How will this PC be used?"),
                new[] { L.T("Only this PC"), L.T("Connect to a shared folder (client)"), L.T("Set up for several PCs (server)") }, new[] { "", "client", "server" }, true))
                if (d.ShowDialog(this) == DialogResult.OK && d.Choice != "") UseShared(d.Choice == "server");
        }

        void PickShared()
        {
            if (Store.FromOptions)
            {
                MessageBox.Show(this, Store.Shared + "\n\n" + L.T("The folder is given with --folder where the program is started."), "EasyDesktop");
                return;
            }
            bool on = Store.Shared != null;
            string text = !on ? L.T("Several PCs can use the same setup from a folder on a server.")
                : (Store.Offline ? L.T("The shared folder cannot be reached.") + "\n" : "") + Store.Shared;
            using (var d = new ChoiceDialog(L.T("Shared folder"), text,
                on ? new[] { L.T("Choose another folder"), L.T(Store.IsServer ? "Make this PC a client" : "Make this PC the server"), L.T("Stop using the shared folder"), L.T("Cancel") } : new[] { L.T("Connect to a shared folder (client)"), L.T("Set up for several PCs (server)"), L.T("Cancel") },
                on ? new[] { "folder", "role", "stop", "" } : new[] { "client", "server", "" }, true))
            {
                if (d.ShowDialog(this) != DialogResult.OK || d.Choice == "") return;
                if (d.Choice == "role") { SwitchTo(Store.Shared, !Store.IsServer); return; }
                if (d.Choice != "stop") { UseShared(d.Choice == "server" || (d.Choice == "folder" && Store.IsServer)); return; }
            }
            if (MessageBox.Show(this, L.T("This PC then uses its own shortcuts again. Nothing in the shared folder is changed."), "EasyDesktop", MessageBoxButtons.OKCancel) == DialogResult.OK) SwitchTo("", false);
        }

        void UseShared(bool server)
        {
            using (var d = new FolderDialog(server))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                if (d.AutoStart && !Store.AutoStart) ToggleAuto();
                if (d.Copied) MessageBox.Show(this, OtherPcs(d.Folder), "EasyDesktop");
                SwitchTo(d.Folder, server);
            }
        }

        // The program starts again, because everything is read from the new place
        void SwitchTo(string folder, bool server)
        {
            try { Store.UseFolder(folder, server); Addons.Restart(); Quit(); }
            catch (Exception ex) { MessageBox.Show(this, L.T("It could not be changed.\n\n") + ex.Message, "EasyDesktop"); }
        }

        static string OtherPcs(string folder) { return L.T("On the other PCs: install EasyDesktop, choose Connect to a shared folder (client) and type:") + "\n\n" + folder; }

        // The first PC in an empty shared folder is led through the setup
        void Guide()
        {
            if (Step(1, L.T("Light or dark, and a colour for markings and buttons."), L.T("Look"), PickLook)
                && Step(2, L.T("Your own pictures, for example with a logo, or places around the world."), L.T("Background"), PickPicture)
                && Step(3, L.T("A PIN keeps others from changing the setup or closing the program."), L.T("PIN"), PickPin))
                using (var d = new ChoiceDialog(L.T("Step {0} of {1}", 4, 4), L.T("Now add the shortcuts with Add.\n\nWith Edit, a tile can ask a question before it opens.\n\nFinish with Save and lock."), new[] { L.T("OK") }, new[] { "" }, true))
                    d.ShowDialog(this);
        }

        // Returns false if the guide is closed
        bool Step(int number, string text, string name, Action open)
        {
            using (var d = new ChoiceDialog(L.T("Step {0} of {1}", number, 4), text, new[] { name, L.T("Skip") }, new[] { "open", "" }, true))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return false;
                if (d.Choice == "open") open();
                return true;
            }
        }

        // When the setup on the server is changed, or the server is back, it is shown by itself, but never while somebody is in the middle of something
        readonly Timer sharedTimer = new Timer { Interval = 20000 };
        string lastStamp;
        bool looking;
        void LookAtShared()
        {
            if (looking) return;
            looking = true;
            ThreadPool.QueueUserWorkItem(o =>
            {
                string now = Store.Stamp();
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        looking = false;
                        bool still = now == lastStamp;      // not in the middle of being saved
                        lastStamp = now;
                        if (now == null || now == Store.Seen || !still || board.Editing || board.GroupOpen || !CanFocus || WaitScreen.Now != null || WindowState == FormWindowState.Minimized) return;
                        Reload();
                    });
                }
                catch (InvalidOperationException) { }       // the program is closing
            });
        }

        void PickPin()
        {
            string what = "new";
            if (Store.Pin != "")
                using (var d = new ChoiceDialog(L.T("PIN"), L.T("What would you like to do?"), new[] { L.T("Change the PIN"), L.T("Remove the PIN"), L.T("Cancel") }, new[] { "new", "remove", "" }))
                    what = d.ShowDialog(this) == DialogResult.OK ? d.Choice : "";
            if (what == "remove") Store.Pin = "";
            if (what == "new") using (var d = new PinDialog(true)) if (d.ShowDialog(this) == DialogResult.OK) Store.SetPin(d.Code);
            ShowAll();
        }

        void Quit() { allowClose = true; Close(); }

        // Alt+F4 does not close it, but Windows may shut down
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!allowClose && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            base.OnFormClosing(e);
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Ui.Title(this); }

        void Tick()
        {
            string t = DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture), d = DateTime.Now.ToString(L.T("dddd, MMMM d"), L.Culture);
            if (clock.Text != t)
            {
                clock.Text = t;
                Power.Ask();
                if (updateReady != Power.UpdateReady) { updateReady = !updateReady; ShowOff(); PlaceButtons(); }
            }
            d = char.ToUpper(d[0]) + d.Substring(1);
            if (date.Text != d) date.Text = d;
            if (board.Time != t || board.Date != d) { board.Time = t; board.Date = d; board.Invalidate(); }
            if (Collage.Page != pictureStep) { pictureStep = Collage.Page; UsePicture(); }
        }

        void ShowOff() { offBtn.Text = L.T(updateReady ? "Update and turn off the computer" : "Turn off the computer"); }

        static bool Laid { get { return Store.Moved || Store.Columns.Any(c => c > 0); } }

        // Without the top bar, its buttons are in the list and the clock is a block
        void FillExtras(bool next, bool change)
        {
            board.Extras.Clear();
            if (Store.TopBar) return;
            if (change) board.Extras.Add(new Board.Extra { Text = switchBtn.Text, Symbol = "/p", Run = SwitchPicture });
            if (next) board.Extras.Add(new Board.Extra { Text = nextBtn.Text, Symbol = "", Run = () => { Collage.Next(); Tick(); } });
            if (Store.HasButton("start")) board.Extras.Add(new Board.Extra { Text = L.T("Start over"), Symbol = "/o", Run = StartOver });
            if (Store.HasButton("restart")) board.Extras.Add(new Board.Extra { Text = L.T(updateReady ? "Update and restart" : "Restart"), Symbol = "/r", Run = () => TurnOff("/r") });
            if (Store.HasButton("off")) board.Extras.Add(new Board.Extra { Text = L.T(updateReady ? "Update and turn off" : "Turn off"), Symbol = "/s", Run = () => TurnOff("/s") });
        }

        void PlaceButtons()
        {
            int x = top.Width - Ui.U(24);
            string folder = Store.Background;
            bool change = Store.SwitchButton && Store.HasOwnPictures;
            switchBtn.Visible = change;
            switchBtn.Text = L.T(folder == Spotlight.Choice ? "My pictures" : "Places around the world");
            bool next = folder == Spotlight.Choice ? Spotlight.Now(0) != null : folder != "" && folder != noPictures && Directory.Exists(folder);
            nextBtn.Visible = next;
            FillExtras(next, change);
            board.Invalidate();
            foreach (var b in board.Editing ? new[] { doneBtn, overBtn, helpBtn, nextBtn, switchBtn } : new[] { offBtn, overBtn, nextBtn, switchBtn })
            {
                if (b == nextBtn && !next) continue;
                x -= b.Width;
                b.Location = new Point(x, Ui.U(24));
                x -= Ui.U(10);
            }
        }

        // With a layout of its own, the board has the same size while editing as in daily use.
        // The menu lies on top of it and is hidden while something is dragged.
        bool Floating { get { return board.Editing && (Store.Moved || !Store.TopBar); } }

        // The window without Windows' own scaling
        Size Now { get { return new Size((int)Math.Round(ClientSize.Width / Ui.Scale), (int)Math.Round(ClientSize.Height / Ui.Scale)); } }

        void PlaceMenu()
        {
            bool own = (Store.Moved || !Store.TopBar) && !Store.Screen.IsEmpty && WindowState != FormWindowState.Minimized;
            float zoom = !own ? 1 : Math.Max(0.4f, Math.Min(3, Math.Min((float)Now.Width / Store.Screen.Width, (float)Now.Height / Store.Screen.Height)));
            if (Math.Abs(zoom - 1) < 0.02f) zoom = 1;
            if (zoom != Board.Zoom) { Board.Zoom = zoom; board.LoadIcons(); }
            menuBtn.Visible = addBtn.Visible = Floating;
            hint.Text = L.T(Floating ? "Drag \"Move\" to place a block. Drag an icon anywhere, or to the list to make it small." : "Drag a tile to move it. Ctrl+Shift+T opens this view again.")
                + "  Version " + Program.Version + Addons.Names;
            Ui.Menu.Clear();
            tools.Dock = Floating && menuDown ? DockStyle.Bottom : DockStyle.Top;
            top.Dock = Floating && menuDown && !Store.TopBar ? DockStyle.Bottom : DockStyle.Top;
            if (!Floating)
            {
                if (scroll.Dock != DockStyle.Fill) { scroll.Dock = DockStyle.Fill; scroll.BringToFront(); }
                return;
            }
            Ui.Menu.Add(tools);
            if (!Store.TopBar) Ui.Menu.Add(top);
            if (scroll.Dock != DockStyle.None) { scroll.Dock = DockStyle.None; scroll.SendToBack(); }
            int from = Store.TopBar ? top.Height : 0;
            var room = new Rectangle(0, from, ClientSize.Width, Math.Max(1, ClientSize.Height - from));
            if (scroll.Bounds != room) scroll.Bounds = room;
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
            UseFolder();    // makes a new collage only if the window or the tiles have changed size
            // The scroll bar is only there when the tiles do not fit. Otherwise Windows can keep both bars, because each of them takes the room of the other.
            scroll.SuspendLayout();
            board.Width = scroll.Width;
            board.Stage = scroll.Height;
            bool scrolls = board.NeededHeight > scroll.Height;
            if (!scrolls)
            {
                if (scroll.AutoScroll) { scroll.AutoScrollPosition = Point.Empty; scroll.AutoScroll = false; }
                board.Bounds = new Rectangle(0, 0, scroll.Width, scroll.Height);
            }
            else
            {
                // Make room for the bar in advance, so a horizontal one does not appear too
                int wide = scroll.Width - SystemInformation.VerticalScrollBarWidth;
                board.Bounds = new Rectangle(0, scroll.AutoScroll ? scroll.AutoScrollPosition.Y : 0, wide, board.Height);
                board.Height = Math.Max(board.NeededHeight, scroll.Height);
                scroll.AutoScroll = true;
            }
            scroll.ResumeLayout(true);
            board.Invalidate();
            PlaceInfo();
        }

        // Show everything again after a change
        void ShowAll()
        {
            Ui.Use(Store.Dark);
            BackColor = scroll.BackColor = Ui.Bg;
            ForeColor = clock.ForeColor = Ui.Txt;
            date.ForeColor = Ui.Dim;
            ShowOff();
            doneBtn.Text = L.T("Save and lock");
            overBtn.Text = L.T(board.Editing ? "Undo all" : L.T("Start over"));
            picBtn.Text = L.T("Background");
            nextBtn.Text = L.T(Store.Background == Spotlight.Choice ? "Next picture" : "Next pictures");
            copyBtn.Text = L.T("Backup");
            addonBtn.Text = L.T("Add-ons");
            shareBtn.Text = L.T("Shared folder");
            ShowUpdate();
            closeBtn.Text = L.T("Close program");
            langBtn.Text = L.T("Language: {0}", L.Name);
            infoBtn.Text = L.T(Store.ShowInfo ? "User and PC name: Yes" : "User and PC name: No");
            barBtn.Text = L.T(Store.TopBar ? "Top bar: Yes" : "Top bar: No");
            tidyBtn.Text = L.T("Standard layout");
            tidyBtn.Visible = Laid;
            addBtn.Text = "+ " + L.T("Add");
            screenBtn.Text = L.T("Screens");
            screenBtn.Visible = Monitors.All.Length > 1;
            extraBtn.Text = L.T("Clock and buttons");
            extraBtn.Visible = !Store.TopBar;
            menuBtn.Text = L.T(menuDown ? "Menu to the top" : "Menu to the bottom");
            top.Visible = Store.TopBar || board.Editing;
            PlaceMenu();
            Tick();
            PlaceButtons();
            sizeBtn.Text = L.T(new[] { "Size: Small", "Size: Medium", "Size: Large" }[Store.TileSize]);
            lookBtn.Text = L.T("Look");
            fullBtn.Text = L.T(Store.FullScreen ? "Full screen: Yes" : "Full screen: No");
            autoBtn.Text = L.T(Store.AutoStart ? "Start with Windows: Yes" : "Start with Windows: No");

            pinBtn.Text = L.T(Store.Pin != "" ? "PIN: Yes" : "PIN: No");

            var border = Store.FullScreen ? FormBorderStyle.None : FormBorderStyle.Sizable;
            if (FormBorderStyle != border)
            {
                // Must leave the maximised state first, otherwise the window does not cover the taskbar
                WindowState = FormWindowState.Normal;
                FormBorderStyle = border;
            }
            var chosen = Monitors.Chosen;
            if (chosen != null && (!IsHandleCreated || Screen.FromControl(this).DeviceName != chosen.DeviceName))
            {
                // A window is maximised on the screen where it lies
                WindowState = FormWindowState.Normal;
                StartPosition = FormStartPosition.Manual;
                var area = chosen.WorkingArea;
                Location = new Point(area.X + Math.Max(0, (area.Width - Width) / 2), area.Y + Math.Max(0, (area.Height - Height) / 2));
            }
            if (WindowState != FormWindowState.Maximized) WindowState = FormWindowState.Maximized;
            if (IsHandleCreated) Monitors.Cover(this);
            if (IsHandleCreated) Ui.Title(this);
            board.LoadIcons();
            FitBoard();
            Invalidate(true);
        }

        // The first time the screen is locked, the buttons that say how to get back are gone
        void ShowKeys()
        {
            using (var d = new ChoiceDialog(L.T("The screen is now locked"), L.T("Ctrl+Shift+T opens the editing view again.\n\nCtrl+Shift+Q closes the program.") + (Store.Shared != null ? "\n\n" + OtherPcs(Store.Shared) : ""), new[] { L.T("OK") }, new[] { "" }, true))
                d.ShowDialog(this);
        }

        void SetEditing(bool on)
        {
            board.CloseGroup();
            board.Editing = tools.Visible = doneBtn.Visible = helpBtn.Visible = on;
            offBtn.Visible = !on;
            ShowAll();
        }

        // Load what was last saved and lock. Nothing that has happened since counts.
        void StartOver()
        {
            if (board.Editing && MessageBox.Show(this, L.T("Go back to what was last saved?"), "EasyDesktop",
                MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            if (!board.Editing && Browser.AnyOpen)
            {
                if (MessageBox.Show(this, L.T("Close the open pages and start over?"), "EasyDesktop", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                Browser.CloseAll();
            }
            Reload();
        }

        void Reload()
        {
            board.Reset(Store.Load());
            board.FetchNews();
            Store.RestartPictures();
            UsePicture();
            scroll.AutoScrollPosition = Point.Empty;
            SetEditing(false);
        }

        // Collage of a folder. Made in the background, and the old picture stays meanwhile.
        // Returns false if no folder is chosen or it cannot be found (e.g. a USB stick that has been removed).
        bool UseFolder()
        {
            string folder = Store.Background;
            if (folder == "" || folder == Spotlight.Choice || noPictures == folder || !Directory.Exists(folder)) return false;
            if (!IsHandleCreated || WindowState == FormWindowState.Minimized) return true;
            var size = ClientSize;
            int bottom = board.RowHeight;
            string key = "folder|" + folder + "|" + Collage.Page + "|" + size + "|" + bottom + "|" + Store.TopBar;
            if (key == pictureFile) return true;
            pictureFile = key;
            Collage.Make(folder, Collage.Page, size, Store.TopBar ? top.Height : 0, bottom, this, img =>
            {
                if (pictureFile != key) { if (img != null) img.Dispose(); return; }     // something else was chosen in the meantime
                if (img == null)
                {
                    noPictures = folder;
                    if (board.Editing) MessageBox.Show(this, L.T("There are no pictures in the folder that can be shown."), "EasyDesktop");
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
            if (Store.Background == Spotlight.Choice)
            {
                place = Spotlight.Now(Collage.Page);
                Spotlight.Refresh(this, ok =>
                {
                    if (Store.Background != Spotlight.Choice) return;
                    if (ok) UsePicture();
                    else if (Store.Switched && Spotlight.Now(0) == null) SwitchPicture();       // no connection, so back to the user's own
                    else if (board.Editing && Spotlight.Now(0) == null)
                        MessageBox.Show(this, L.T("The pictures could not be downloaded. The program tries again later by itself."), "EasyDesktop");
                });
            }
            board.ShowPlace(place);
            PlaceButtons();
            if (UseFolder()) return;
            string file = place != null ? place.File : Store.PictureNow();
            string key = file == "" ? "" : file + "|" + File.GetLastWriteTimeUtc(file).Ticks;     // the same file can get new content
            if (key == pictureFile && picture != null) return;
            if (picture != null) { picture.Dispose(); picture = null; }
            pictureFile = key;
            picture = Store.LoadPicture(file);
            backKey = "";
            if (IsHandleCreated) FitBoard();
        }

        void SwitchPicture()
        {
            Store.Switched = !Store.Switched;
            if (Store.Background == Spotlight.Choice) Spotlight.RetryNow();
            noPictures = pictureFile = backKey = "";
            UsePicture();
            ShowAll();
        }

        void PickPicture()
        {
            using (var d = new ChoiceDialog(L.T("Background"), L.T("What should the background be?"), 
                new[] { L.T("Choose one or more pictures"), L.T("Choose a folder of pictures"), L.T("Places around the world"), L.T("Remove my pictures"), L.T(Store.SwitchButton ? "Button to switch between them: Yes" : "Button to switch between them: No") }, new[] { "choose", "folder", "windows", "remove", "switch" }))
            using (var f = new OpenFileDialog { Title = L.T("Choose one or more pictures"), Multiselect = true, Filter = L.T("Pictures") + "|*.jpg;*.jpeg;*.png;*.bmp" })
                try
                {
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    if (d.Choice == "choose" && f.ShowDialog(this) != DialogResult.OK) return;
                    if (d.Choice == "switch")
                    {
                        if (!Store.SwitchButton && !Store.HasOwnPictures)
                        {
                            MessageBox.Show(this, L.T("Choose your own pictures or a folder first."), "EasyDesktop");
                            return;
                        }
                        Store.SwitchButton = !Store.SwitchButton;
                        if (!Store.SwitchButton && Store.Switched) SwitchPicture(); else ShowAll();
                        return;
                    }
                    noPictures = "";
                    if (d.Choice == "folder")
                    {
                        using (var m = new FolderBrowserDialog { Description = L.T("10 pictures at a time, subfolders included. They change every 15 minutes."), SelectedPath = Store.PictureFolder == Spotlight.Choice ? Store.OwnFolder : Store.PictureFolder })
                        {
                            if (m.ShowDialog(this) != DialogResult.OK) return;
                            Store.PictureFolder = m.SelectedPath;
                            Store.OwnFolder = "";
                            Store.Switched = false;
                        }
                        UsePicture();
                        ShowAll();
                        return;
                    }
                    if (d.Choice == "windows")
                    {
                        Spotlight.RetryNow();
                        if (Store.PictureFolder != Spotlight.Choice) Store.OwnFolder = Store.PictureFolder;
                        Store.PictureFolder = Spotlight.Choice;
                        Store.Switched = false;
                        pictureFile = "";
                        UsePicture();
                        ShowAll();
                        return;
                    }
                    Store.PictureFolder = Store.OwnFolder = "";
                    Store.Switched = false;
                    Store.SetPictures(d.Choice == "choose" ? f.FileNames : new string[0]);
                    Store.RestartPictures();
                    pictureFile = "";
                    UsePicture();
                    ShowAll();
                }
                catch (Exception ex) { MessageBox.Show(this, L.T("The picture could not be used.\n\n") + ex.Message, "EasyDesktop"); }
        }

        // Shown only in the editing view, so daily use is not disturbed
        void ShowUpdate()
        {
            string v = Updates.Newer;
            helpBtn.Main = updateBtn.Main = v != null;
            updateBtn.Visible = !StoreApp.Is;
            updateBtn.Text = v != null ? L.T("Get version {0}", v) : L.T("Get new version");
            helpBtn.Invalidate();
            updateBtn.Invalidate();
        }

        void PickLanguage()
        {
            var codes = L.Available();
            using (var d = new ChoiceDialog(L.T("Language"), L.T("Choose a language"), codes.Select(L.NameOf).ToArray(), codes))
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
            using (var d = new ChoiceDialog(L.T("Backup"), L.T("What would you like to do?"),
                new[] { L.T("Save a backup"), L.T("Restore a backup"), L.T("Go back to an earlier version"), L.T("Open the folder with the files") },
                new[] { "save", "load", "copy", "folder" }))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                what = d.Choice;
            }
            try
            {
                if (what == "copy") PickCopy();
                else if (what == "folder")
                {
                    Directory.CreateDirectory(Store.Dir);
                    Process.Start("explorer.exe", "\"" + Store.Dir + "\"");
                }
                else if (what == "save")
                    using (var f = new SaveFileDialog { Title = L.T("Save a backup"), Filter = L.T("Backup") + "|*.zip",
                        FileName = "EasyDesktop backup " + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".zip" })
                    {
                        if (f.ShowDialog(this) != DialogResult.OK || !Store.Save(Items)) return;
                        Store.Backup(f.FileName);
                        MessageBox.Show(this, L.T("The backup is saved. It holds shortcuts, icons, background and settings, but no passwords."), "EasyDesktop");
                    }
                else
                    using (var f = new OpenFileDialog { Title = L.T("Restore a backup"), Filter = L.T("Backup") + "|*.zip;*.txt" })
                    {
                        if (f.ShowDialog(this) != DialogResult.OK) return;
                        if (MessageBox.Show(this, L.T("Replace what is here now with the backup?"), "EasyDesktop", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                        if (!Store.Restore(f.FileName, CommandsOk(f.FileName))) { MessageBox.Show(this, L.T("The file is not a backup from EasyDesktop."), "EasyDesktop"); return; }
                        board.Reset(Store.Load());
                        board.FetchNews();
                        Store.RestartPictures();
                        pictureFile = "";
                        UsePicture();
                        ShowAll();
                    }
            }
            catch (Exception ex) { MessageBox.Show(this, L.T("It did not work.") + "\n\n" + ex.Message, "EasyDesktop"); }
        }

        void PickAddon()
        {
            var have = Addons.Files();
            string what;
            using (var d = new ChoiceDialog(L.T("Add-ons"), L.T("What would you like to do?"),
                new[] { L.T("Add from a file"), L.T("Save a template for your own"), L.T("Read about add-ons") }.Concat(have.Select(f => L.T("Remove \"{0}\"", Path.GetFileNameWithoutExtension(f)))).Concat(new[] { L.T("Cancel") }).ToArray(),
                new[] { "add", "template", "read" }.Concat(have).Concat(new[] { "" }).ToArray()))
            {
                if (d.ShowDialog(this) != DialogResult.OK || d.Choice == "") return;
                what = d.Choice;
            }
            if (what == "template") { SaveTemplate(); return; }
            if (what == "read")
            {
                try { Process.Start(new ProcessStartInfo("https://github.com/kennethhandersen/easydesktop#add-ons") { UseShellExecute = true }); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "EasyDesktop"); }
                return;
            }
            if (what == "add")
            {
                using (var f = new OpenFileDialog { Title = L.T("Add from a file"), Filter = L.T("Add-ons") + "|*.zip;*.dll" })
                    if (f.ShowDialog(this) == DialogResult.OK) AddAddon(f.FileName);
                return;
            }
            if (MessageBox.Show(this, L.T("Remove \"{0}\"?\n\nThe program closes and opens again. Your shortcuts stay as they are.", Path.GetFileNameWithoutExtension(what)),
                "EasyDesktop", MessageBoxButtons.YesNo) != DialogResult.Yes || !Store.Save(Items)) return;
            try { Addons.Remove(what); Addons.Restart(); Quit(); }
            catch (Exception ex) { MessageBox.Show(this, L.T("It did not work.") + "\n\n" + ex.Message, "EasyDesktop"); }
        }

        // The example from GitHub with the name of the file, and the project file that builds it
        void SaveTemplate()
        {
            using (var f = new SaveFileDialog { Title = L.T("Save a template for your own"), FileName = "MyAddon.cs", DefaultExt = "cs", Filter = "C#|*.cs" })
                try
                {
                    if (f.ShowDialog(this) != DialogResult.OK) return;
                    string name = Regex.Replace(Path.GetFileNameWithoutExtension(f.FileName), @"\W", "");
                    if (name == "" || char.IsDigit(name[0]) || name == "Addon") name = "My" + name;
                    string project = Path.Combine(Path.GetDirectoryName(f.FileName), name + ".csproj");
                    if (File.Exists(project)) throw new IOException(Path.GetFileName(project) + ": " + L.T("The file already exists."));
                    foreach (var file in new[] { "HelloAddon.cs", "HelloAddon.csproj" })
                    {
                        string text;
                        using (var s = typeof(MainForm).Assembly.GetManifestResourceStream(file))
                        using (var r = new StreamReader(s, Encoding.UTF8)) text = r.ReadToEnd();
                        text = text.Replace("HelloAddon.cs\"", Path.GetFileName(f.FileName) + "\"").Replace("HelloAddon", name);
                        File.WriteAllText(file.EndsWith("j") ? project : f.FileName, text.Replace("\r\n", "\n").Replace("\n", "\r\n"), new UTF8Encoding(true));
                    }
                    MessageBox.Show(this, L.T("The template is saved. The first lines in it say how to build it."), "EasyDesktop");
                }
                catch (Exception ex) { MessageBox.Show(this, L.T("It did not work.") + "\n\n" + ex.Message, "EasyDesktop"); }
        }

        // Tiles that ask first can run a command, so a file from others must not bring one along unnoticed
        bool CommandsOk(string file)
        {
            var all = Store.CommandsIn(file);
            return all.Length == 0 || MessageBox.Show(this, L.T("Some of the tiles in the file can run a command on this PC:\n\n{0}\n\nKeep the commands? Say yes only if you know them.", string.Join("\n", all)),
                "EasyDesktop", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        void AddAddon(string file)
        {
            try
            {
                if (!Addons.IsAddon(file)) { MessageBox.Show(this, L.T("The file is not an add-on for EasyDesktop."), "EasyDesktop"); return; }
                if (MessageBox.Show(this, L.T("Add \"{0}\"?\n\nAn add-on is a program and can do everything you can do on the PC. Say yes only if you trust the one who made it.\n\nThe program closes and opens again.",
                    Path.GetFileNameWithoutExtension(file)), "EasyDesktop", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                bool setup = Addons.HasSetup(file) && MessageBox.Show(this,
                    L.T("The add-on comes with its own shortcuts and background. Use them instead of yours?\n\nTake a backup first if you want to keep your own background."),
                    "EasyDesktop", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
                bool commands = setup && CommandsOk(file);
                if (!Store.Save(Items)) return;
                Addons.Install(file);
                if (setup) Store.Restore(file, commands);
                Addons.Restart();
                Quit();
            }
            catch (Exception ex) { MessageBox.Show(this, L.T("It did not work.") + "\n\n" + ex.Message, "EasyDesktop"); }
        }

        void PickCopy()
        {
            using (var d = new CopyDialog())
                if (d.ShowDialog(this) == DialogResult.OK) { board.Reset(Store.Looks(d.Result)); board.FetchNews(); ShowAll(); }
        }

        // only: "/s" or "/r" when the button is for one of them. It still asks, so nothing happens by accident.
        void TurnOff(string only = "")
        {
            bool update = Power.UpdateReady;
            var texts = new[] { L.T(update ? "Update and turn off the computer" : "Turn off the computer"), L.T(update ? "Update and restart the computer" : "Restart the computer"), L.T("Cancel") };
            var keys = new[] { "/s", "/r", "" };
            var use = Enumerable.Range(0, 3).Where(i => only == "" || keys[i] == only || keys[i] == "").ToArray();
            using (var d = new ChoiceDialog(only == "/r" ? texts[1] : L.T("Turn off the computer"), L.T(update ? "Windows has an update ready" : "What would you like to do?"),
                use.Select(i => texts[i]).ToArray(), use.Select(i => keys[i]).ToArray()))
            {
                if (d.ShowDialog(this) != DialogResult.OK || d.Choice == "") return;
                bool restart = d.Choice == "/r";
                try
                {
                    try { Power.Off(restart, update); }
                    catch (Exception ex)
                    {
                        if (!update) throw;
                        if (MessageBox.Show(this, L.T("The update could not be started. Continue without it?") + "\n\n" + ex.Message, "EasyDesktop", MessageBoxButtons.YesNo) == DialogResult.Yes) Power.Off(restart, false);
                    }
                }
                catch (Exception ex) { MessageBox.Show(this, L.T("Windows did not turn off or restart.") + "\n\n" + ex.Message, "EasyDesktop"); }
            }
        }

        void ToggleAuto()
        {
            try { Store.AutoStart = !Store.AutoStart; }
            catch (Exception ex) { MessageBox.Show(this, L.T("It could not be changed.\n\n") + ex.Message, "EasyDesktop"); }
            ShowAll();
        }

        void RunUpdate()
        {
            if (MessageBox.Show(this, L.T("Get the newest version now?\n\nThe program closes and opens again. Your shortcuts stay as they are."),
                "EasyDesktop", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            if (!Store.Save(Items)) return;
            updateBtn.Enabled = false;
            updateBtn.Text = L.T("Loading…");
            Updates.Install(this, message =>
            {
                updateBtn.Enabled = true;
                if (message == null) { Quit(); return; }
                ShowAll();
                MessageBox.Show(this, message, "EasyDesktop");
            });
        }

        void Add(Shortcut s) { Items.Add(s); ShowAll(); }

        void AddPath(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    string name = Path.GetFileName(path.TrimEnd('\\'));
                    Add(new Shortcut("folder", name.Length > 0 ? name : path, path));
                }
                else Add(new Shortcut("file", Path.GetFileNameWithoutExtension(path), Store.Keep(path)));
            }
            catch (Exception ex) { MessageBox.Show(this, L.T("It could not be added.\n\n") + ex.Message, "EasyDesktop"); }
        }

        void ShowAdd()
        {
            string what;
            using (var d = new ChoiceDialog(L.T("Add shortcut"), L.T("What would you like to add?"),
                new[] { L.T("Program"), L.T("Website"), L.T("Folder"), L.T("File"), L.T("Favourites together in one tile"), L.T("News or sport") }, new[] { "app", "web", "folder", "file", "group", "news" }))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                what = d.Choice;
            }
            if (what == "group") EditGroup(null);
            else if (what == "news") AddNews();
            else if (what == "app")
                using (var d = new AppDialog()) { if (d.ShowDialog(this) == DialogResult.OK) Add(d.Result); }
            else if (what == "web")
            {
                var s = new Shortcut("web", "", "");
                using (var d = new EditDialog(s)) if (d.ShowDialog(this) == DialogResult.OK) Add(s);
            }
            else if (what == "file")
                using (var d = new OpenFileDialog { Title = L.T("Choose a file"), DereferenceLinks = false })
                { if (d.ShowDialog(this) == DialogResult.OK) AddPath(d.FileName); }
            else
                using (var d = new FolderBrowserDialog { Description = L.T("Choose a folder") })
                { if (d.ShowDialog(this) == DialogResult.OK) AddPath(d.SelectedPath); }
        }

        void AddNews()
        {
            var all = Feed.Suggestions();
            Shortcut s;
            using (var d = new ChoiceDialog(L.T("News or sport"), L.T("Where should the headlines come from?"),
                all.Select(a => a[0]).Concat(new[] { L.T("Another site (RSS)") }).ToArray(), all.Select(a => a[1]).Concat(new[] { "" }).ToArray()))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                s = new Shortcut("news", d.Choice == "" ? "" : all.First(a => a[1] == d.Choice)[0], d.Choice);
            }
            if (s.Target == "")
                using (var d = new EditDialog(s)) if (d.ShowDialog(this) != DialogResult.OK) return;
            Add(s);
            board.FetchNews();
        }

        void EditGroup(Shortcut g)
        {
            // You can choose between what is in the group and the tiles on the board
            var all = (g == null ? new List<Shortcut>() : g.Children).Concat(Items.Where(i => !i.IsGroup && !i.IsNews)).ToList();
            using (var d = new GroupDialog(g, all))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                if (g == null)
                {
                    g = new Shortcut("group", "", "-");
                    int at = Items.FindIndex(i => d.Chosen.Contains(i));
                    Items.Insert(at < 0 ? Items.Count : at, g);
                }
                g.Name = d.GroupName;
                // What has been deselected goes back on the board right after the group
                Items.InsertRange(Items.IndexOf(g) + 1, g.Children.Where(c => !d.Chosen.Contains(c)).ToList());
                foreach (var c in g.Children.Where(c => !d.Chosen.Contains(c))) c.At = null;
                Items.RemoveAll(i => d.Chosen.Contains(i));
                g.Children.Clear();
                g.Children.AddRange(d.Chosen);
                if (d.Look == Shortcut.Column) board.Release(g); else if (g.Look == Shortcut.Column) g.At = null;
                g.Look = d.Look;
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
                string what;
                using (var d = new ChoiceDialog(L.T("Remove \"{0}\"", s.Name), L.T("What would you like to do?"),
                    new[] { L.T("Split it up and keep the shortcuts"), L.T("Remove it with everything in it"), L.T("Cancel") }, new[] { "split", "all", "" }))
                    what = d.ShowDialog(this) == DialogResult.OK ? d.Choice : "";
                if (what == "") return;
                if (what == "split")
                {
                    // From a column or the list they stay small
                    foreach (var c in s.Children) { c.At = null; if (s.Look != 0) c.Look = Shortcut.Small; }
                    Items.InsertRange(Items.IndexOf(s), s.Children);
                }
                Items.Remove(s);
                ShowAll();
                return;
            }
            if (MessageBox.Show(this, L.T("Remove \"{0}\" from EasyDesktop?\n\nOnly the shortcut is removed, not the program or the files.", s.Name),
                "EasyDesktop", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            Items.Remove(s);
            ShowAll();
        }
    }

    // =====================================================================
    //  Add-ons
    // =====================================================================

    // The base of an add-on: a public class in a .dll in the folder "addons" next to the program.
    // Add-ons are written by others, so members here may be added but never changed or removed.
    // See examples/HelloAddon.cs.
    public abstract class Addon
    {
        public AddonHost Host { get; internal set; }

        // Called once, when the main window is shown
        public virtual void Start() { }

        // Called when a tile is clicked. Return true if the add-on has dealt with it, and false to open it as usual.
        public virtual bool Open(AddonTile tile) { return false; }
    }

    // A tile that has been clicked
    public sealed class AddonTile
    {
        internal readonly Shortcut Item;
        internal AddonTile(Shortcut s) { Item = s; }
        public string Name { get { return Item.Name; } }
        // web (website), app (Windows app), fil (file or program), mappe (folder) or mail. The old names, so existing add-ons still work.
        public string Kind { get { return Item.Kind == "file" ? "fil" : Item.Kind == "folder" ? "mappe" : Item.Kind; } }
        // The same in English: web, app, file, folder or mail
        public string Type { get { return Item.Kind; } }
        // The address, the id of the app, or the path of the file
        public string Target { get { return Item.Kind == "file" ? Store.Near(Item.Target) : Item.Target; } }
    }

    // What an add-on can use from the program. Call it only from the window's thread.
    public sealed class AddonHost
    {
        readonly MainForm form;
        readonly Board board;
        readonly Func<Image> picture;
        internal AddonHost(MainForm f, Board b, Func<Image> p) { form = f; board = b; picture = p; }

        public Form Window { get { return form; } }
        // The background picture, or null. Do not dispose of it.
        public Image Background { get { return picture(); } }
        // da, de, en ...
        public string Language { get { return L.Code; } }

        // A line "name=value" in settings.txt, or an empty text
        public string Setting(string name)
        {
            string line = Store.Other.FirstOrDefault(o => o.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase));
            return line == null ? "" : line.Substring(name.Length + 1).Trim();
        }

        // Large buttons to choose between. Returns the number of the choice, or -1 for Cancel.
        public int Choose(string title, string question, params string[] choices)
        {
            using (var d = new ChoiceDialog(title, question, choices.Concat(new[] { L.T("Cancel") }).ToArray(),
                Enumerable.Range(0, choices.Length).Select(i => i.ToString()).Concat(new[] { "" }).ToArray(), true))
                return d.ShowDialog(form) == DialogResult.OK && d.Choice != "" ? int.Parse(d.Choice) : -1;
        }

        // Asks for the PIN if there is one
        public bool PinOk() { return form.PinOk(); }

        // Shows "Opening..." on the tile until it is called with false
        public void Busy(AddonTile tile, bool on) { board.Busy(tile.Item, on); }

        // The look of the program
        public Color CardColor { get { return Ui.Card; } }
        public Color BackColor { get { return Ui.Bg; } }
        public Color BorderColor { get { return Ui.Border; } }
        public Color TextColor { get { return Ui.Txt; } }
        public Color AccentColor { get { return Ui.Accent; } }
        // Pixels that follow the scaling of the screen
        public int Pixels(int px) { return Ui.U(px); }
        // A box with round corners
        public void Box(Graphics g, Rectangle r, Color fill) { Ui.Box(g, r, 18, fill, Ui.Border, 1); }
    }

    static class Addons
    {
        static readonly List<Addon> all = new List<Addon>();
        public static string Names { get { return string.Concat(all.Select(a => a.GetType().Assembly).Distinct().Select(a => a.GetName()).Select(n => "  ·  " + n.Name + " " + n.Version.ToString(3))); } }

        static readonly string Dir = Path.Combine(StoreApp.Is ? Store.Local : Application.StartupPath, "addons");

        public static string[] Files()
        {
            try { return Directory.GetFiles(Dir, "*.dll").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray(); }
            catch { return new string[0]; }
        }

        // An add-on is a .dll, or a package: a .zip with one or more in the folder "addons". A package can also hold
        // the same files as a backup (shortcuts.txt, Icons ...), so shortcuts and background come with it.
        static Dictionary<string, byte[]> Read(string file)
        {
            var found = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            if (file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) found[Path.GetFileName(file)] = File.ReadAllBytes(file);
            else if (file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                using (var from = File.OpenRead(file))
                using (var zip = new ZipArchive(from, ZipArchiveMode.Read))
                    foreach (var e in zip.Entries)
                    {
                        var m = Regex.Match(e.FullName.Replace('\\', '/'), @"^addons/([^/:]+\.dll)$", RegexOptions.IgnoreCase);
                        if (m.Success) using (var o = e.Open()) using (var to = new MemoryStream()) { o.CopyTo(to); found[m.Groups[1].Value] = to.ToArray(); }
                    }
            return found;
        }

        // Looks at what the file refers to without running anything in it
        static bool UsesEasyDesktop(byte[] file)
        {
            using (var pe = new System.Reflection.PortableExecutable.PEReader(new MemoryStream(file)))
            {
                var m = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);
                return m.AssemblyReferences.Any(h => m.GetString(m.GetAssemblyReference(h).Name) == "EasyDesktop");
            }
        }

        public static bool IsAddon(string file)
        {
            try { return Read(file).Values.Any(UsesEasyDesktop); }
            catch { return false; }
        }

        public static bool HasSetup(string file)
        {
            if (!file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return false;
            using (var from = File.OpenRead(file)) using (var zip = new ZipArchive(from, ZipArchiveMode.Read)) return zip.GetEntry("shortcuts.txt") != null || zip.GetEntry("genveje.txt") != null;
        }

        public static void Install(string file)
        {
            Directory.CreateDirectory(Dir);
            foreach (var f in Read(file))
            {
                string to = Path.Combine(Dir, f.Key);
                if (File.Exists(to)) Remove(to);
                File.WriteAllBytes(to, f.Value);
            }
        }

        // An add-on in use can be renamed but not deleted. The rest is cleaned up at the next start.
        public static void Remove(string file)
        {
            File.Move(file, file + "." + Guid.NewGuid().ToString("N") + ".old");
        }

        public static void CleanUp()
        {
            try { foreach (var f in Directory.GetFiles(Dir, "*.old")) File.Delete(f); } catch { }
        }

        // The new one waits until this one has closed
        public static void Restart()
        {
            Process.Start(new ProcessStartInfo(Application.ExecutablePath, Updates.Restarted + Store.StartOptions) { UseShellExecute = false, WorkingDirectory = Application.StartupPath });
        }

        // Only from the program's own folder, never from the shared one
        public static void Start(AddonHost host)
        {
            foreach (var file in Files())
                try
                {
                    foreach (var t in Assembly.LoadFrom(file).GetExportedTypes().Where(t => !t.IsAbstract && typeof(Addon).IsAssignableFrom(t)))
                    {
                        var a = (Addon)Activator.CreateInstance(t);
                        a.Host = host;
                        a.Start();
                        all.Add(a);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(host.Window, L.T("The add-on \"{0}\" could not be used. If it was downloaded, right-click the file, choose Properties and tick Unblock.", Path.GetFileName(file))
                        + "\n\n" + ex.Message, "EasyDesktop");
                }
        }

        public static bool Open(Shortcut s)
        {
            if (all.Count == 0) return false;
            var tile = new AddonTile(s);
            return all.Any(a => a.Open(tile));
        }
    }

    // =====================================================================
    //  Small windows
    // =====================================================================
    class Dialog : Form
    {
        public static Icon Own;     // the program's icon, set by the main window

        protected Dialog(string title, int w, int h)
        {
            Text = title;
            BackColor = Ui.Bg;
            ForeColor = Ui.Txt;
            Font = new Font("Segoe UI", 12f);
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = ShowInTaskbar = false;
            if (Own != null) Icon = Own;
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

        // OK on the right, Cancel beside it
        protected void Buttons(string ok, EventHandler click)
        {
            var o = new Btn(ok, click) { Main = true };
            var c = new Btn(L.T("Cancel"), null) { DialogResult = DialogResult.Cancel };
            int y = ClientSize.Height - o.Height - Ui.U(16);
            o.Location = new Point(ClientSize.Width - o.Width - Ui.U(20), y);
            c.Location = new Point(o.Left - c.Width - Ui.U(8), y);
            Controls.Add(o);
            Controls.Add(c);
            AcceptButton = o;
            CancelButton = c;
        }
    }

    // The folder on a server that several PCs share: connect to a finished setup, or make a new one
    class FolderDialog : Dialog
    {
        readonly TextBox box;
        readonly CheckBox auto;
        readonly Label message;
        readonly bool server;
        public string Folder;
        public bool Copied;         // what this PC had saved is now the setup in the folder
        public bool AutoStart { get { return auto.Checked; } }

        public FolderDialog(bool server) : base(L.T(server ? "Set up for several PCs (server)" : "Connect to a shared folder (client)"), 640, 330)
        {
            this.server = server;
            Txt(L.T("Folder on the server, for example {0}", @"\\server\share\easydesktop"), 16);
            box = Box(Store.Shared ?? "", 48);
            var pick = new Btn(L.T("Choose a folder"), (s, e) =>
            {
                using (var d = new FolderBrowserDialog { Description = L.T("Choose a folder") }) if (d.ShowDialog(this) == DialogResult.OK) box.Text = Whole(d.SelectedPath);
            });
            pick.Location = new Point(Ui.U(20), Ui.U(88));
            auto = new CheckBox { Text = L.T("Start with Windows"), AutoSize = true, Checked = true, Location = new Point(Ui.U(22), Ui.U(144)) };
            message = Txt(L.T("Everybody who can write in the folder can change what the PCs show and run. Let the others only read it."), 180);
            message.ForeColor = Ui.Dim;
            message.MaximumSize = new Size(ClientSize.Width - Ui.U(40), 0);
            Controls.AddRange(new Control[] { pick, auto });
            Buttons(L.T("OK"), (s, e) => Check());
        }

        // A drive letter for a folder on the network may not be ready when Windows starts, so the address behind it is used
        [DllImport("mpr.dll", CharSet = CharSet.Unicode)] static extern int WNetGetConnection(string drive, StringBuilder name, ref int length);
        static string Whole(string path)
        {
            path = path.Trim().Trim('"').TrimEnd('\\');
            if (!Regex.IsMatch(path, @"^[A-Za-z]:")) return path;
            int length = 1024;
            var name = new StringBuilder(length);
            return WNetGetConnection(path.Substring(0, 2), name, ref length) == 0 ? name + path.Substring(2) : path;
        }

        void Check()
        {
            string folder = Whole(box.Text), problem = null;
            bool setup = false;
            if (!Path.IsPathFullyQualified(folder)) problem = L.T("Type the whole address of the folder.");
            else
            {
                UseWaitCursor = true;
                Cursor.Current = Cursors.WaitCursor;
                try
                {
                    var look = System.Threading.Tasks.Task.Run(() =>
                    {
                        if (server) Directory.CreateDirectory(folder);
                        setup = Store.HasSetup(folder);
                        if (!server || setup) return Directory.Exists(folder);
                        string test = Path.Combine(folder, "easydesktop.test");      // it must be possible to save there
                        File.WriteAllText(test, "");
                        File.Delete(test);
                        return true;
                    });
                    if (!look.Wait(20000) || !look.Result) problem = L.T("The shared folder cannot be reached.");
                    else if (!server && !setup) problem = L.T("There is no setup in the folder yet. Choose Set up for several PCs (server) on the first PC.");
                }
                catch (AggregateException ex) { problem = ex.InnerException.Message; }
                UseWaitCursor = false;
            }
            if (problem == null && server && setup && MessageBox.Show(this, L.T("There is already a setup in the folder. Use it on this PC?"), "EasyDesktop", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            if (problem == null && server && !setup && Store.Shared == null && !Store.IsNew)
                try { Store.CopyTo(folder); Copied = true; }
                catch (Exception ex) { problem = ex.Message; }
            if (problem != null) { message.ForeColor = Ui.Txt; message.Text = problem; return; }
            Folder = folder;
            DialogResult = DialogResult.OK;
        }
    }

    // The PIN for the editing view: choose a new one (typed twice), or type it to get in
    class PinDialog : Dialog
    {
        readonly TextBox first, second;
        readonly Label message;
        public string Code { get { return first.Text; } }

        public PinDialog(bool create) : base(L.T("PIN"), 380, create ? 280 : 190)
        {
            Txt(L.T(create ? "Choose a PIN of 4-8 digits" : "Type the PIN"), 14);
            first = Digits(44);
            if (create) { Txt(L.T("Type it again"), 104); second = Digits(134); }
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
            string wrong = second == null ? (Store.IsPin(first.Text) ? null : "The PIN is wrong")
                : !Regex.IsMatch(first.Text, "^[0-9]{4,8}$") ? "It must be 4-8 digits"
                : first.Text != second.Text ? "The two are not the same" : null;
            if (wrong == null) { DialogResult = DialogResult.OK; return; }
            message.Text = L.T(wrong);
            first.Text = "";
            if (second != null) second.Text = "";
            first.Focus();
        }
    }

    class HelpDialog : Dialog
    {
        public HelpDialog() : base(L.T("Help"), 600, 400)
        {
            var head = Txt("EasyDesktop " + Program.Version, 16);
            head.Font = new Font("Segoe UI", 18f, FontStyle.Bold);
            string v = Updates.Newer;
            string news = v != null ? L.T("Version {0} is ready. Choose Get version {0}.", v) :
                Updates.Checked ? L.T("You have the newest version.") : "";
            var update = Txt(news, 56);
            update.ForeColor = v != null ? Ui.Accent : Ui.Dim;
            var text = Txt(L.T("Click a tile to open it.\n\nStart over closes the pages the program has opened and brings back what was last saved.\n\nCtrl+Shift+T opens the editing view. There you can add, edit, move and remove tiles and choose background and language. Finish with Save and lock.\n\nCtrl+Shift+Q closes the program."), news == "" ? 62 : 96);
            text.MaximumSize = new Size(ClientSize.Width - Ui.U(40), 2000);
            int textHeight = TextRenderer.MeasureText(text.Text, text.Font, new Size(text.MaximumSize.Width - Ui.U(8), 0), TextFormatFlags.WordBreak).Height + Ui.U(26);     // one extra line in case the text wraps differently on the screen
            text.AutoSize = false;
            text.Size = new Size(text.MaximumSize.Width, textHeight);
            var ok = new Btn(L.T("Close"), null) { DialogResult = DialogResult.OK, Main = true };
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

    // A question with big buttons below each other
    class ChoiceDialog : Dialog
    {
        public string Choice;

        public ChoiceDialog(string title, string question, string[] names, string[] values, bool keys = false) : base(title, 440, 68 + names.Length * 62)
        {
            var text = Txt(question, 18);
            int line = text.PreferredHeight / question.Split('\n').Length;
            text.MaximumSize = new Size(ClientSize.Width - Ui.U(40), 0);
            int more = Math.Max(0, text.PreferredHeight - line);        // a long question takes more lines
            ClientSize = new Size(ClientSize.Width, ClientSize.Height + more);
            for (int i = 0; i < names.Length; i++)
            {
                string value = values[i];
                var b = new Btn(names[i], (s, e) => { Choice = value; DialogResult = DialogResult.OK; });
                if (!keys) b.NoFocus();     // otherwise the arrow keys and Enter work too
                b.Symbol = value;
                b.SetBounds(Ui.U(20), Ui.U(56 + i * 62) + more, ClientSize.Width - Ui.U(40), Ui.U(54));
                Controls.Add(b);
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            if (keys == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, keys);
        }
    }

    // Earlier versions of the shortcuts
    class CopyDialog : Dialog
    {
        public List<Shortcut> Result;

        public CopyDialog() : base(L.T("Restore a copy"), 480, 460)
        {
            Txt(L.T("Choose an earlier version"), 14);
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
                box.Items.Add(t.ToString(L.T("d MMMM yyyy, HH:mm"), L.Culture) + L.T(" ({0} shortcuts)", Shortcut.Flat(list).Count()));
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
            Buttons(L.T("Restore"), pick);
        }
    }

    // Light or dark, the colour for markings and buttons, and wide pictures
    class LookDialog : Dialog
    {
        string accent = Store.Accent;

        public LookDialog() : base(L.T("Look"), 520, 270)
        {
            var light = new RadioButton { Text = L.T("Light"), AutoSize = true, Checked = !Store.Dark, Location = new Point(Ui.U(24), Ui.U(20)) };
            var dark = new RadioButton { Text = L.T("Dark"), AutoSize = true, Checked = Store.Dark, Location = new Point(Ui.U(180), Ui.U(20)) };
            Txt(L.T("Colour for markings and buttons"), 66);
            var now = new Panel { Bounds = new Rectangle(Ui.U(24), Ui.U(98), Ui.U(42), Ui.U(42)), BackColor = Ui.Accent };
            var normal = new Btn(L.T("Standard colour"), (s, e) => { accent = ""; now.BackColor = Ui.Card; });
            var pick = new Btn(L.T("Choose a colour"), (s, e) =>
            {
                using (var d = new ColorDialog { FullOpen = true, Color = accent == "" ? Ui.Accent : now.BackColor })
                    if (d.ShowDialog(this) == DialogResult.OK) { now.BackColor = d.Color; accent = "#" + (d.Color.ToArgb() & 0xFFFFFF).ToString("X6"); }
            });
            pick.Location = new Point(Ui.U(78), Ui.U(98));
            normal.Location = new Point(pick.Right + Ui.U(10), Ui.U(98));
            var covers = new CheckBox { Text = L.T("Wide icons, for example of games, fill the tile"), AutoSize = true, Checked = Store.Covers, Location = new Point(Ui.U(24), Ui.U(160)) };
            Controls.AddRange(new Control[] { light, dark, now, pick, normal, covers });
            Buttons(L.T("OK"), (s, e) =>
            {
                Store.Dark = dark.Checked;
                Store.Accent = accent;
                Store.Covers = covers.Checked;
                DialogResult = DialogResult.OK;
            });
        }
    }

    // --wait: covers everything until a start-up script is done, for example while games are being updated.
    // The script writes to %TEMP%\club-status.txt: "40|text" moves the bar to 40 % and shows the text, and "done" removes the screen.
    // Scripts out there use the name of the file and its form, so they must not change.
    class WaitScreen : Form
    {
        public const string Option = "--wait";
        public static bool Wanted { get { return Environment.GetCommandLineArgs().Contains(Option); } }
        static string StatusFile { get { return Path.Combine(Path.GetTempPath(), "club-status.txt"); } }

        readonly MainForm main;
        readonly Func<Image> picture;
        readonly Timer timer = new Timer { Interval = 400 };
        Image shown;
        string text = L.T("Getting the PC ready...");
        int percent;
        bool done, asking;

        public WaitScreen(MainForm main, Func<Image> picture)
        {
            this.main = main;
            this.picture = picture;
            Text = "EasyDesktop";
            Font = new Font("Segoe UI", 18f);
            BackColor = Ui.Bg;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Bounds = SystemInformation.VirtualScreen;       // all the screens
            TopMost = DoubleBuffered = true;
            timer.Tick += (s, e) => Look();
            timer.Start();
            Now = this;
        }

        public static bool IsDone { get { return Status().Equals("done", StringComparison.OrdinalIgnoreCase); } }

        // The last line in the file. A file from before Windows started is not about this start.
        static string Status()
        {
            try
            {
                if (File.GetLastWriteTimeUtc(StatusFile) < DateTime.UtcNow.AddMilliseconds(-Environment.TickCount64)) return "";
                byte[] all;
                using (var f = new FileStream(StatusFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var m = new MemoryStream()) { f.CopyTo(m); all = m.ToArray(); }
                return Decode(all).Split('\r', '\n').Select(l => l.Trim()).LastOrDefault(l => l != "") ?? "";
            }
            catch { return ""; }       // not there yet, or being written right now
        }

        // UTF-8, or the character set of Windows. "Set-Content" and ">" in PowerShell write each their own.
        static string Decode(byte[] b)
        {
            if (b.Length > 1 && b[0] == 0xFF && b[1] == 0xFE) return Encoding.Unicode.GetString(b, 2, b.Length - 2);
            try { return new UTF8Encoding(false, true).GetString(b).TrimStart('\uFEFF'); }
            catch (ArgumentException) { return Encoding.GetEncoding(GetACP()).GetString(b); }
        }
        [DllImport("kernel32.dll")] static extern int GetACP();

        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, int flags);

        public static WaitScreen Now;       // null = it is not shown

        void Look()
        {
            if (asking) return;
            string line = Status();
            if (line.Equals("done", StringComparison.OrdinalIgnoreCase)) { Finish(); return; }
            var m = Regex.Match(line, @"^(\d{1,3})\s*\|(.*)$");
            int now = m.Success ? Math.Min(100, int.Parse(m.Groups[1].Value)) : percent;
            string say = m.Success && m.Groups[2].Value.Trim() != "" ? m.Groups[2].Value.Trim() : text;
            if (now != percent || say != text || shown != picture()) { percent = now; text = say; Invalidate(); }
            if (Bounds != SystemInformation.VirtualScreen) { Bounds = SystemInformation.VirtualScreen; Invalidate(); }
            SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13);     // above windows that have opened since, without taking the focus
        }

        void Finish()
        {
            done = true;
            Now = null;
            timer.Stop();
            Close();
            main.Activate();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            return Key(keys) || base.ProcessCmdKey(ref msg, keys);
        }

        public bool Key(Keys keys)
        {
            if (keys != (Keys.Control | Keys.Shift | Keys.Q) || asking) return false;
            asking = true;
            bool ok = Store.Pin == "";
            if (!ok) using (var d = new PinDialog(false)) ok = d.ShowDialog(this) == DialogResult.OK;
            asking = false;
            if (ok) Finish();
            return true;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && !done) e.Cancel = true;     // Alt+F4
            base.OnFormClosing(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var room = Screen.FromControl(main).Bounds;
            room.Offset(-Left, -Top);
            shown = picture();
            if (shown != null)
            {
                g.SetClip(room);
                float k = Math.Max(room.Width / (float)shown.Width, room.Height / (float)shown.Height);
                g.DrawImage(shown, room.X + (room.Width - shown.Width * k) / 2, room.Y + (room.Height - shown.Height * k) / 2, shown.Width * k, shown.Height * k);
                g.ResetClip();
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = Math.Min(Ui.U(760), room.Width - Ui.U(80)), h = Ui.U(150);
            var box = new Rectangle(room.X + (room.Width - w) / 2, room.Bottom - h - room.Height / 8, w, h);
            Ui.Box(g, box, 18, Ui.Card, Ui.Border, 1);
            var bar = new Rectangle(box.X + Ui.U(32), box.Bottom - Ui.U(50), w - Ui.U(64), Ui.U(18));
            TextRenderer.DrawText(g, text, Font, new Rectangle(bar.X, box.Y + Ui.U(16), bar.Width, bar.Y - box.Y - Ui.U(22)), Ui.Txt,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            Ui.Box(g, bar, 9, Ui.Bg, Ui.Border, 1);
            int part = bar.Width * percent / 100;
            if (part >= bar.Height) Ui.Box(g, new Rectangle(bar.X, bar.Y, part, bar.Height), 9, Ui.Accent, Ui.Accent, 1);
        }
    }

    static class Monitors
    {
        // The main screen first, then the others from left to right
        public static Screen[] All { get { return Screen.AllScreens.OrderBy(s => s.Primary ? 0 : 1).ThenBy(s => s.Bounds.X).ThenBy(s => s.Bounds.Y).ToArray(); } }

        // null = nothing is chosen. A screen that is not there is replaced by the main screen.
        public static Screen Chosen
        {
            get
            {
                if (Store.Monitor == 0) return null;
                var all = All;
                return all[Store.Monitor <= all.Length ? Store.Monitor - 1 : 0];
            }
        }

        public static int Number(Form f)
        {
            string name = Screen.FromControl(f).DeviceName;
            return Math.Max(1, All.ToList().FindIndex(s => s.DeviceName == name) + 1);
        }

        // An empty black window that never comes to the front, so other programs can still be used on that screen
        class Black : Form
        {
            public Black(Rectangle bounds)
            {
                Text = "";
                BackColor = Color.Black;
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                Bounds = bounds;
            }
            protected override bool ShowWithoutActivation { get { return true; } }
            protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80; return p; } }    // no activation, not in Alt+Tab
            protected override void OnFormClosing(FormClosingEventArgs e) { if (e.CloseReason == CloseReason.UserClosing && !Done) e.Cancel = true; base.OnFormClosing(e); }
            public bool Done;
        }
        static readonly List<Black> black = new List<Black>();

        public static void Cover(Form f)
        {
            string name = Screen.FromControl(f).DeviceName;
            var rooms = Store.BlackScreens && Store.FullScreen ? All.Where(s => s.DeviceName != name).Select(s => s.Bounds).ToList() : new List<Rectangle>();
            if (rooms.SequenceEqual(black.Select(b => b.Bounds))) return;
            foreach (var b in black) { b.Done = true; b.Close(); }
            black.Clear();
            foreach (var r in rooms)
            {
                var b = new Black(r);
                black.Add(b);
                b.Show();
                b.Bounds = r;
                b.SendToBack();
            }
        }
    }

    class ScreensDialog : Dialog
    {
        public ScreensDialog(int now) : base(L.T("Screens"), 520, 190 + 36 * Monitors.All.Length)
        {
            Txt(L.T("Show EasyDesktop on"), 16);
            var all = Monitors.All;
            var picks = all.Select((s, i) => new RadioButton
            {
                Text = L.T(i == 0 ? "The main screen" : "Screen {0}", i + 1) + "  (" + s.Bounds.Width + " x " + s.Bounds.Height + ")",
                AutoSize = true, Checked = i + 1 == now, Location = new Point(Ui.U(24), Ui.U(52 + i * 36))
            }).ToArray();
            Controls.AddRange(picks);
            var black = new CheckBox { Text = L.T("Make the other screens black"), AutoSize = true, Checked = Store.BlackScreens, Location = new Point(Ui.U(24), Ui.U(68 + all.Length * 36)) };
            Controls.Add(black);
            Buttons(L.T("OK"), (s, e) =>
            {
                Store.Monitor = Math.Max(0, Array.FindIndex(picks, p => p.Checked)) + 1;
                Store.BlackScreens = black.Checked;
                DialogResult = DialogResult.OK;
            });
        }
    }

    // The clock, and which buttons the list has, when there is no top bar
    class ButtonsDialog : Dialog
    {
        public ButtonsDialog() : base(L.T("Clock and buttons"), 480, 286)
        {
            Txt(L.T("Show on the screen"), 16);
            var names = new[] { "", "start", "restart", "off" };
            var texts = new[] { L.T("Clock and date"), L.T("Start over"), L.T("Restart the computer"), L.T("Turn off the computer") };
            var boxes = names.Select((n, i) => new CheckBox { Text = texts[i], AutoSize = true, Checked = i == 0 ? Store.ShowClock : Store.HasButton(n), Location = new Point(Ui.U(24), Ui.U(56 + i * 36)) }).ToArray();
            Controls.AddRange(boxes);
            Buttons(L.T("OK"), (s, e) =>
            {
                Store.ShowClock = boxes[0].Checked;
                Store.Buttons = string.Join(",", names.Where((n, i) => i > 0 && boxes[i].Checked).ToArray());
                DialogResult = DialogResult.OK;
            });
        }
    }

    class EditDialog : Dialog
    {
        readonly Shortcut item;
        readonly TextBox name, url;
        string icon;

        readonly RadioButton[] looks = new RadioButton[3];

        string[] ask;

        static int High(Shortcut s, bool look) { return (s.Kind == "web" || s.IsNews ? 250 : 170) + (look && !s.IsNews ? 134 : 0) + (s.IsNews ? 0 : 52); }

        // look: it is a tile on the front page, so its look can be chosen
        public EditDialog(Shortcut s, bool look = true) : base(s.Name == "" ? s.IsNews ? L.T("News or sport") : L.T("Add website") : L.T("Edit shortcut"), 640, High(s, look))
        {
            item = s;
            Txt(L.T("Name"), 14);
            name = Box(s.Name, 42);
            if (s.Kind == "web" || s.IsNews)
            {
                Txt(s.IsNews ? L.T("Address of the RSS feed") : L.T("Address, for example bbc.com"), 92);
                url = Box(s.Target, 120);
            }
            Buttons(L.T("Save"), (o, e) => Save());
            icon = s.NewIcon;
            if (s.IsNews) return;
            var pick = new Btn(L.T("Choose icon"), null);
            var normal = new Btn(L.T("Default icon"), null);
            if (look)
            {
                int y = s.Kind == "web" ? 172 : 92;
                Txt(L.T("Show as"), y);
                var texts = new[] { L.T("Tile with an icon"), L.T("Tile filled by a picture, for example of a game"), L.T("Small shortcut in a list") };
                for (int i = 0; i < 3; i++)
                {
                    looks[i] = new RadioButton { Text = texts[i], Checked = s.Look == i, AutoSize = true, Location = new Point(Ui.U(150), Ui.U(y - 2 + i * 34)) };
                    Controls.Add(looks[i]);
                }
                looks[1].CheckedChanged += (o, e) => { if (icon == null || icon == "") pick.Text = L.T(looks[1].Checked ? "Choose picture" : "Choose icon"); };
                if (looks[1].Checked) pick.Text = L.T("Choose picture");
            }
            pick.Click += (o, e) =>
            {
                using (var f = new OpenFileDialog { Title = L.T("Choose an icon"), Filter = L.T("Icons and pictures") + "|*.png;*.ico;*.jpg;*.jpeg" })
                {
                    if (f.ShowDialog(this) != DialogResult.OK) return;
                    try { using (OwnIcon.Load(f.FileName)) { } }
                    catch { MessageBox.Show(this, L.T("The file cannot be used as an icon."), "EasyDesktop"); return; }
                    icon = f.FileName;
                    pick.Text = L.T("Icon chosen");
                }
            };
            normal.Click += (o, e) => { icon = ""; pick.Text = L.T("Choose icon"); normal.Text = L.T("Default chosen"); };
            pick.Location = new Point(Ui.U(20), ClientSize.Height - pick.Height - Ui.U(16));
            normal.Location = new Point(pick.Right + Ui.U(8), pick.Top);
            Controls.Add(pick);
            ask = s.Ask;
            Func<string> state = () => ask == null ? L.T("Ask before it opens: No") : L.T("Ask before it opens: Yes");
            var question = new Btn(state(), null);
            question.Click += (o, e) =>
            {
                using (var d = new AskDialog(ask)) if (d.ShowDialog(this) == DialogResult.OK) ask = d.Result;
                question.Text = state();
            };
            question.Location = new Point(Ui.U(20), pick.Top - question.Height - Ui.U(10));
            Controls.Add(question);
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
                    MessageBox.Show(this, L.T("The address does not look right. Type for example bbc.com"), "EasyDesktop");
                    url.Focus();
                    return;
                }
                if (n == "") n = u.Host.StartsWith("www.") ? u.Host.Substring(4) : u.Host;
            }
            if (n == "") { name.Focus(); return; }
            // The icon belongs to the name, so it follows when the tile is renamed
            if (icon == null && item.Name != "" && n != item.Name) icon = OwnIcon.Find(item.Name);
            item.NewIcon = icon;
            item.Ask = ask;
            for (int i = 0; i < 3; i++) if (looks[i] != null && looks[i].Checked) item.Look = i;
            item.Name = n;
            item.Target = target;
            DialogResult = DialogResult.OK;
        }
    }

    // The question a tile asks before it opens
    class AskDialog : Dialog
    {
        public string[] Result;     // null = no question

        public AskDialog(string[] ask) : base(L.T("Ask before it opens"), 640, 480)
        {
            var names = new[] { L.T("Question"), L.T("Button 1: opens the tile as usual"), L.T("Button 2: runs the command below"), L.T("Command: a script or program. It gets the target of the tile as its parameter.") };
            var boxes = new TextBox[4];
            for (int i = 0; i < 4; i++)
            {
                Txt(names[i], 14 + i * 82);
                boxes[i] = Box(ask == null ? "" : ask[i], 42 + i * 82);
            }
            Txt(L.T("Empty fields = no question"), 334);
            Buttons(L.T("OK"), (o, e) =>
            {
                // The sign | separates the texts in settings.txt
                var text = boxes.Select((b, i) => i < 3 ? b.Text.Replace('|', '/').Trim() : b.Text.Trim()).ToArray();
                if (text.All(t => t == "")) { DialogResult = DialogResult.OK; return; }
                var empty = boxes.FirstOrDefault(b => b.Text.Trim() == "");
                if (empty != null) { empty.Focus(); return; }
                if (!File.Exists(Command.FullPath(text[3])) && MessageBox.Show(this, L.T("The file was not found:\n\n{0}\n\nUse it anyway?", Command.FullPath(text[3])), "EasyDesktop", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                Result = text;
                DialogResult = DialogResult.OK;
            });
            var find = new Btn(L.T("Choose file"), (o, e) =>
            {
                using (var f = new OpenFileDialog { Title = L.T("Choose file"), Filter = L.T("Scripts and programs") + "|*.ps1;*.exe;*.cmd;*.bat" })
                {
                    if (f.ShowDialog(this) != DialogResult.OK) return;
                    string folder = Store.Dir + "\\";
                    boxes[3].Text = f.FileName.StartsWith(folder, StringComparison.OrdinalIgnoreCase) ? f.FileName.Substring(folder.Length) : f.FileName;
                }
            });
            find.Location = new Point(Ui.U(20), ClientSize.Height - find.Height - Ui.U(16));
            var none = new Btn(L.T("No question"), (o, e) => { Result = null; DialogResult = DialogResult.OK; });
            none.Location = new Point(find.Right + Ui.U(8), find.Top);
            Controls.Add(find);
            if (ask != null) Controls.Add(none);
        }
    }

    // Name of a group and which shortcuts are in it
    class GroupDialog : Dialog
    {
        public string GroupName;
        public int Look;
        public readonly List<Shortcut> Chosen = new List<Shortcut>();

        public GroupDialog(Shortcut g, List<Shortcut> all) : base(g == null ? L.T("Collect favourites in one tile") : L.T("Edit collected tile"), 560, 700)
        {
            Txt(L.T("Name"), 14);
            var name = Box(g == null ? L.T("Favourites") : g.Name, 42);
            Txt(L.T("Tick up to {0}", Shortcut.MaxChildren), 92);
            var list = new CheckedListBox
            {
                BackColor = Ui.Card, ForeColor = Ui.Txt, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI", 13f),
                IntegralHeight = false, CheckOnClick = true
            };
            list.SetBounds(Ui.U(20), Ui.U(122), ClientSize.Width - Ui.U(40), ClientSize.Height - Ui.U(122 + 76 + 118));
            foreach (var s in all) list.Items.Add(s.Name, g != null && g.Children.Contains(s));
            list.ItemCheck += (s, e) =>
            {
                if (e.NewValue == CheckState.Checked && list.CheckedIndices.Count >= Shortcut.MaxChildren) e.NewValue = CheckState.Unchecked;
            };
            Controls.Add(list);
            int y = 700 - 76 - 106;
            Txt(L.T("Show as"), y);
            var kinds = new[] { 0, Shortcut.Small, Shortcut.Column };
            var texts = new[] { L.T("A tile that opens"), L.T("A small shortcut that opens"), L.T("A column that is always open") };
            var looks = kinds.Select((k, i) => new RadioButton { Text = texts[i], AutoSize = true, Checked = (g == null ? 0 : g.Look) == k, Location = new Point(Ui.U(150), Ui.U(y - 2 + i * 34)) }).ToArray();
            Controls.AddRange(looks);
            // New sites can be put directly into the tile without being on the board first
            var add = new Btn(L.T("New website"), (s, e) =>
            {
                if (list.CheckedIndices.Count >= Shortcut.MaxChildren) { MessageBox.Show(this, L.T("There is no room for more."), "EasyDesktop"); return; }
                var n = new Shortcut("web", "", "");
                using (var d = new EditDialog(n, false))
                    if (d.ShowDialog(this) == DialogResult.OK) { all.Add(n); list.Items.Add(n.Name, true); }
            });
            add.Location = new Point(Ui.U(20), ClientSize.Height - add.Height - Ui.U(16));
            Controls.Add(add);
            Buttons(L.T("Save"), (s, e) =>
            {
                if (name.Text.Trim() == "") { name.Focus(); return; }
                if (list.CheckedIndices.Count < 2) { MessageBox.Show(this, L.T("Choose at least two."), "EasyDesktop"); return; }
                GroupName = name.Text.Trim();
                Look = kinds[Math.Max(0, Array.FindIndex(looks, l => l.Checked))];
                foreach (int i in list.CheckedIndices) Chosen.Add(all[i]);
                DialogResult = DialogResult.OK;
            });
        }
    }

    // All programs from the Start menu
    class AppDialog : Dialog
    {
        public Shortcut Result;
        readonly List<KeyValuePair<string, string>> apps = new List<KeyValuePair<string, string>>();
        readonly List<KeyValuePair<string, string>> shown = new List<KeyValuePair<string, string>>();
        readonly ListBox list;
        readonly TextBox search;

        public AppDialog() : base(L.T("Choose a program"), 480, 560)
        {
            Txt(L.T("Search"), 14);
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
            Buttons(L.T("Add"), (s, e) => Pick());
            Cursor.Current = Cursors.WaitCursor;
            try { Read(); }
            catch (Exception ex) { list.Items.Add(L.T("The list could not be loaded: ") + ex.Message); return; }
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
