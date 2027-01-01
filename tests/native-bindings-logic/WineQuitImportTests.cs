using System.Runtime.InteropServices;
using System.Text;

// A small 64-bit module image: two libraries, one import by number, and the function Unity calls while it quits.
internal static class WineQuitImportTests
{
    internal static void Run()
    {
        IntPtr image = Marshal.AllocHGlobal(0x1000);
        try
        {
            Marshal.Copy(new byte[0x1000], 0, image, 0x1000);
            void Text(int at, string value) => Marshal.Copy(Encoding.ASCII.GetBytes(value), 0, image + at, value.Length);
            void Descriptor(int at, int names, int library, int slots)
            {
                Marshal.WriteInt32(image, at, names); Marshal.WriteInt32(image, at + 12, library); Marshal.WriteInt32(image, at + 16, slots);
            }
            Marshal.WriteInt32(image, 0x3c, 0x80);
            Marshal.WriteInt32(image, 0x80, 0x4550); Marshal.WriteInt16(image, 0x80 + 24, 0x20b);
            Marshal.WriteInt32(image, 0x80 + 24 + 112 + 8, 0x200);
            Descriptor(0x200, 0x300, 0x400, 0x500); Descriptor(0x214, 0x320, 0x420, 0x520);
            Text(0x400, "KERNEL32.dll"); Text(0x420, "UIAutomationCore.DLL");
            Text(0x442, WineQuitImport.Missing); Text(0x482, WineQuitImport.Harmless);
            Marshal.WriteInt64(image, 0x300, 0x440); // the same name in another library must not match
            Marshal.WriteInt64(image, 0x320, unchecked((long)0x8000000000000007)); // by number
            Marshal.WriteInt64(image, 0x328, 0x480); Marshal.WriteInt64(image, 0x330, 0x440);

            Check(WineQuitImport.FindSlot(image, WineQuitImport.Library, WineQuitImport.Missing) == image + 0x530, "the quit import is found in its own library, past an import by number");
            Check(WineQuitImport.FindSlot(image, WineQuitImport.Library, WineQuitImport.Harmless) == image + 0x528, "its neighbour has its own entry");
            Check(WineQuitImport.FindSlot(image, WineQuitImport.Library, "UiaDisconnect") == IntPtr.Zero, "a partial name is not a match");
            Check(WineQuitImport.FindSlot(image, "missing.dll", WineQuitImport.Missing) == IntPtr.Zero, "an absent library has no entry");
            Marshal.WriteInt16(image, 0x80 + 24, 0x10b);
            Check(WineQuitImport.FindSlot(image, WineQuitImport.Library, WineQuitImport.Missing) == IntPtr.Zero, "a 32-bit module is left alone");
        }
        finally { Marshal.FreeHGlobal(image); }
        Console.WriteLine("PASS the import Unity calls while quitting is found for Wine versions that lack it");
    }
    private static void Check(bool value, string message) { if (!value) throw new Exception("Wine quit import: " + message); }
}
