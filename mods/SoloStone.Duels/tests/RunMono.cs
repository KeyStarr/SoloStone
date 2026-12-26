using System;
using System.IO;
using System.Runtime.InteropServices;
public static class RunMono {
 [DllImport("kernel32",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool SetDllDirectory(string path);
 [DllImport("mono-2.0-bdwgc.dll",CallingConvention=CallingConvention.Cdecl)] static extern void mono_set_dirs(string lib, string etc);
 [DllImport("mono-2.0-bdwgc.dll",CallingConvention=CallingConvention.Cdecl)] static extern void mono_set_assemblies_path(string path);
 [DllImport("mono-2.0-bdwgc.dll",CallingConvention=CallingConvention.Cdecl)] static extern void mono_config_parse(string path);
 [DllImport("mono-2.0-bdwgc.dll",CallingConvention=CallingConvention.Cdecl)] static extern IntPtr mono_jit_init_version(string name,string version);
 [DllImport("mono-2.0-bdwgc.dll",CallingConvention=CallingConvention.Cdecl)] static extern IntPtr mono_domain_assembly_open(IntPtr domain, string path);
 [DllImport("mono-2.0-bdwgc.dll",CallingConvention=CallingConvention.Cdecl)] static extern int mono_jit_exec(IntPtr domain, IntPtr assembly, int argc, string[] argv);
 public static int Main(string[] args) {
    string root=Environment.CurrentDirectory;
    string managed=Path.Combine(root,"Hearthstone_Data","Managed");
    string plugins=Path.Combine(root,"BepInEx","plugins");
    string core=Path.Combine(root,"BepInEx","core");
    string corlib=Path.Combine(root,"BepInEx","unstripped_corlib");
    string mono=Path.Combine(root,"MonoBleedingEdge");
    if(!SetDllDirectory(Path.Combine(mono,"EmbedRuntime"))) return 1;
    mono_set_dirs(corlib,Path.Combine(mono,"etc"));
    mono_set_assemblies_path(string.Join(";",corlib,managed,plugins,core));
    mono_config_parse(null);
    var domain=mono_jit_init_version("SoloStoneHarness","v4.0.30319");
    if(domain==IntPtr.Zero) return 2;
    var assembly=mono_domain_assembly_open(domain,args[0]);
    if(assembly==IntPtr.Zero) return 3;
    return mono_jit_exec(domain,assembly,args.Length,args);
 }
}
