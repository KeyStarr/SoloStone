using System;
using System.Runtime.InteropServices;

// UnityPlayer.dll calls UIAutomationCore's UiaDisconnectAllProviders while it shuts down. Proton 9 and 10 and some early
// Proton 11 builds (GE-Proton11-7) do not have that function, so Wine aborts the process there: every quit ends as exit
// code 1, which the launcher reports as a failure, and a save switch loses its exit code 46. Where the function is missing,
// Unity's import is pointed at UiaClientsAreListening from the same library: it also takes no arguments, has no effect, and
// Unity ignores the result. Keep this Unity-free so the import lookup is covered by ordinary unit tests.
internal static class WineQuitImport
{
    internal const string Library = "UIAutomationCore.dll", Missing = "UiaDisconnectAllProviders", Harmless = "UiaClientsAreListening";

    [DllImport("kernel32", CharSet = CharSet.Ansi)] private static extern IntPtr GetModuleHandleA(string name);
    [DllImport("kernel32", CharSet = CharSet.Ansi)] private static extern IntPtr GetProcAddress(IntPtr module, string name);
    [DllImport("kernel32", SetLastError = true)] private static extern bool VirtualProtect(IntPtr address, UIntPtr size, uint protection, out uint previous);

    // Call only under Wine. Never throws: without the repair the game still plays, and quits as it did before.
    internal static void Repair(Action<string> log)
    {
        try
        {
            IntPtr library = GetModuleHandleA(Library), player = GetModuleHandleA("UnityPlayer.dll");
            if (library == IntPtr.Zero || player == IntPtr.Zero || GetProcAddress(library, Missing) != IntPtr.Zero) return;
            IntPtr harmless = GetProcAddress(library, Harmless), slot = FindSlot(player, Library, Missing);
            if (harmless == IntPtr.Zero || slot == IntPtr.Zero) { log("WINE_QUIT_IMPORT not repaired: import or replacement not found"); return; }
            const uint readWrite = 4;
            if (!VirtualProtect(slot, (UIntPtr)(uint)IntPtr.Size, readWrite, out uint previous))
            {
                log("WINE_QUIT_IMPORT not repaired: error " + Marshal.GetLastWin32Error());
                return;
            }
            Marshal.WriteIntPtr(slot, harmless);
            VirtualProtect(slot, (UIntPtr)(uint)IntPtr.Size, previous, out _);
            log("WINE_QUIT_IMPORT repaired: this Wine has no " + Missing);
        }
        catch (Exception error) { log("WINE_QUIT_IMPORT not repaired: " + error.Message); }
    }

    // The import address table entry of one named function in a loaded 64-bit module, or zero.
    internal static IntPtr FindSlot(IntPtr module, string library, string function)
    {
        const int importDirectory = 24 + 112 + 8, descriptorSize = 20;
        IntPtr At(int rva) => new IntPtr(module.ToInt64() + rva);
        int header = Marshal.ReadInt32(module, 0x3c);
        if (Marshal.ReadInt32(module, header) != 0x4550 || Marshal.ReadInt16(module, header + 24) != 0x20b) return IntPtr.Zero;
        int descriptor = Marshal.ReadInt32(module, header + importDirectory);
        if (descriptor == 0) return IntPtr.Zero;
        for (int name; (name = Marshal.ReadInt32(module, descriptor + 12)) != 0; descriptor += descriptorSize)
        {
            if (!string.Equals(Marshal.PtrToStringAnsi(At(name)), library, StringComparison.OrdinalIgnoreCase)) continue;
            int names = Marshal.ReadInt32(module, descriptor), slots = Marshal.ReadInt32(module, descriptor + 16);
            if (names == 0) continue;
            long entry;
            for (int i = 0; (entry = Marshal.ReadInt64(module, names + i * 8)) != 0; i++)
                // A negative entry is an import by number. A name entry points at a two-byte hint, then the name.
                if (entry > 0 && Marshal.PtrToStringAnsi(At((int)entry + 2)) == function) return At(slots + i * 8);
        }
        return IntPtr.Zero;
    }
}
