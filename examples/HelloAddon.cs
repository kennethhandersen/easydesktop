// A small add-on for EasyDesktop: asks before it opens the tiles named in the setting "ask".
//
// To build it, install the .NET 10 SDK from Microsoft. Put EasyDesktop.dll from
// https://github.com/kennethhandersen/easydesktop/releases in the folder with this file and HelloAddon.csproj, and run there:
//   dotnet build HelloAddon.csproj -c Release -o build
// In EasyDesktop, press Ctrl+Shift+T, choose Add-ons and add build\HelloAddon.dll. Then add for example this line
// to settings.txt (Backup -> Open the folder with the files):
//   ask=Bank,Shop

using System;
using System.Linq;
using EasyDesktop;

[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

public class HelloAddon : Addon
{
    public override bool Open(AddonTile tile)
    {
        var names = Host.Setting("ask").Split(',').Select(n => n.Trim());
        if (!names.Contains(tile.Name, StringComparer.OrdinalIgnoreCase)) return false;     // open it as usual
        return Host.Choose(tile.Name, "Open it now?", "Yes") != 0;                          // true = nothing more happens
    }
}
