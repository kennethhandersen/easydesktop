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

    static void Main(string[] args)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        a = Assembly.LoadFrom(args[0]);
        Try("article en", () => Call("Spotlight", "Story", "Moraine Lake, Banff National Park, Canada", "en"));
        Try("article da", () => Call("Spotlight", "Story", "Hallstatt, Østrig", "da"));
        Try("places", () => Call("Spotlight", "Fetch", "da-DK"));
        Try("place list", () => string.Join(" | ", ((System.Collections.IEnumerable)Call("Spotlight", "Load")).Cast<object>().Select(p => p.GetType().GetField("Title")?.GetValue(p) + " > " + p.GetType().GetField("Link")?.GetValue(p))));
        Try("newest version look", () => Call("Updates", "Look"));
        Try("start with windows", () => a.GetType("EasyDesktop.Store").GetProperty("AutoStart", All).GetValue(null));
    }
}
