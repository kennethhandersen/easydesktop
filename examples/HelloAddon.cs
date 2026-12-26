// A small add-on for EasyDesktop: asks before it opens the tiles named in the setting "ask".
//
// Build it with the compiler that is already in Windows, in a folder with EasyDesktop.exe:
//   %WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe /target:library /reference:EasyDesktop.exe HelloAddon.cs
// In EasyDesktop, press Ctrl+Shift+T, choose Add-ons and add HelloAddon.dll. Then add for example this line
// to indstillinger.txt (Backup -> Open the folder with the files):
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
