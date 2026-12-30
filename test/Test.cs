// Calls the program's own code and prints the answers. Used by .github/workflows/net10.yml.
using System;
using System.Linq;
using System.Reflection;
using System.Text;

static class Test
{
    const BindingFlags All = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static Assembly a;
    static object Call(string type, string name, params object[] args) { return a.GetType("EasyDesktop." + type).GetMethod(name, All).Invoke(null, args); }
    static void Try(string what, Func<object> f)
    {
        try { Console.WriteLine("RESULT " + what + " = " + f()); }
        catch (Exception ex) { Console.WriteLine("RESULT " + what + " FAILED " + (ex.InnerException ?? ex)); }
    }

    // In the package for Microsoft Store (store/test.ps1)
    static void Inside(string log)
    {
        var store = a.GetType("EasyDesktop.Store");
        var auto = store.GetProperty("AutoStart", All);
        Action<string, Func<object>> say = (what, f) =>
        {
            string line;
            try { line = what + "=" + f(); } catch (Exception ex) { line = what + " error: " + (ex.InnerException ?? ex); }
            System.IO.File.AppendAllText(log, line + "\r\n");
        };
        say("is", () => a.GetType("EasyDesktop.StoreApp").GetProperty("Is", All).GetValue(null));
        say("local", () => store.GetField("Local", All).GetValue(null));
        say("set", () => { auto.SetValue(null, true); return "on"; });
        say("on", () => auto.GetValue(null));
        say("unset", () => { auto.SetValue(null, false); return "off"; });
        say("off", () => auto.GetValue(null));
        System.IO.File.AppendAllText(log, "done\r\n");
    }

    static void Main(string[] args)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        a = Assembly.LoadFrom(args[0]);
        if (args.Length > 2 && args[1] == "inside") { Inside(args[2]); return; }
        if (args.Length > 2 && args[1] == "pin")
        {
            a.GetType("EasyDesktop.Store").GetField("Pin", All).SetValue(null, args[2]);
            Try("PIN from 1.22.0 right", () => Call("Store", "IsPin", "1234"));
            Try("PIN from 1.22.0 wrong", () => Call("Store", "IsPin", "1235"));
            foreach (var f in args.Skip(3)) Try("is add-on " + System.IO.Path.GetFileName(f), () => Call("Addons", "IsAddon", f));
            return;
        }
        Try("article en", () => Call("Spotlight", "Story", "Moraine Lake, Banff National Park, Canada", "en"));
        Try("article da", () => Call("Spotlight", "Story", "Hallstatt, Østrig", "da"));
        Try("places", () => Call("Spotlight", "Fetch", "da-DK"));
        Try("place list", () => string.Join(" | ", ((System.Collections.IEnumerable)Call("Spotlight", "Load")).Cast<object>().Select(p => p.GetType().GetField("Title")?.GetValue(p) + " > " + p.GetType().GetField("Link")?.GetValue(p))));
        Try("newest version look", () => Call("Updates", "Look"));
        Try("start with windows", () => a.GetType("EasyDesktop.Store").GetProperty("AutoStart", All).GetValue(null));
    }
}
