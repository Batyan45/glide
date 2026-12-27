using System;
using System.IO;
using System.Runtime.InteropServices;

namespace RustyGestures
{
    // Optional. Resolve only alongside the add-on, never from the working directory.
    internal static class GlassBridge
    {
        const string Dll="rfglide_glass.dll";
        [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32)]
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int attach(IntPtr h,int dark);
        [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32)]
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] internal static extern int state(IntPtr h);
        [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32)]
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] internal static extern void detach(IntPtr h);
        [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32)]
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern void set_look(int frost,int tint,int refraction,int saturation);

        internal static void Configure(Look l)
        {
            set_look(l.Glass("frost"),l.Glass("tint"),l.Glass("refraction"),l.Glass("saturation"));
        }
        internal static bool Start(IntPtr window,Look l)
        {
            if(!File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Dll))) return false;
            try
            {
                Configure(l);
                return attach(window,l.Dark?1:0)!=0;
            }
            catch(DllNotFoundException) { return false; }
            catch(BadImageFormatException) { return false; }
            catch(EntryPointNotFoundException) { return false; }
        }
    }
}
