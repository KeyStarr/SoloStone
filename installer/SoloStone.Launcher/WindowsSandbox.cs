using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace SoloStone
{
    // An opt-in, separate install. No migration of existing rules or saves and no
    // ordinary Process.Start fallback. The game never needs write access to the launcher.
    internal static class WindowsSandbox
    {
        const string Preferences = @"Software\AppDataLow\Software\" + ClientIdentity.NewName + @"\" + ClientIdentity.Product;
        const int AlreadyExists = unchecked((int)0x800700B7);
        const int NotFound = unchecked((int)0x80070002);

        internal static void ValidateRoot(Options options) {
            var root = options.Root;
            Safety.NoLinks(root);
            string record = File.Exists(Path.Combine(root,"install.json")) ? "install.json" : "install.pending.json";
            if (File.Exists(Path.Combine(root,record))) {
                var copy = InstallRecord.ReadRecord(root,record);
                SandboxIdentity.CheckCopy(copy, options.Sandbox, copy.InstallId);
            } else if (options.Command != "setup") {
                throw new InvalidOperationException("Run setup with the same preview switch first.");
            } else if (Directory.Exists(root) && Directory.GetFileSystemEntries(root).Any(entry =>
                !new[]{"reports","saves","backups"}.Contains(Path.GetFileName(entry), StringComparer.OrdinalIgnoreCase))) {
                throw new InvalidOperationException("The preview location is already occupied. No files were removed.");
            }
        }

        internal static void CheckHost(string root) {
            if (WindowsHost.Elevated) throw new InvalidOperationException("Run the sandbox preview from a non-elevated Windows account.");
            if (!Safety.Same(new DriveInfo(Path.GetPathRoot(root)).DriveFormat, "NTFS"))
                throw new InvalidOperationException("The sandbox preview needs a local NTFS drive for its access permissions.");
            if (FirewallRegistry.ServiceRunning("BFE") != true || FirewallRegistry.ServiceRunning("MpsSvc") != true)
                throw new InvalidOperationException("Windows filtering services could not be verified. No sandbox was started.");
        }

        static IntPtr Profile(InstallRecord record) {
            string name = SandboxIdentity.Name(record.InstallId);
            int result = CreateAppContainerProfile(name, "SoloStone preview", "Offline SoloStone game", IntPtr.Zero, 0, out var sid);
            if (result == AlreadyExists) result = SandboxIdentity.DeriveAppContainerSidFromAppContainerName(name, out sid);
            if (result != 0 || sid == IntPtr.Zero) throw new InvalidOperationException("Windows could not prepare the SoloStone sandbox (" + result.ToString("X8") + ").");
            return sid;
        }

        // Grant a single install SID read access to code. Modify plus ChangePermissions
        // is restricted to runtime data where File.Replace must preserve ACLs.
        const FileSystemRights Read = FileSystemRights.ReadAndExecute;
        const FileSystemRights Data = FileSystemRights.Modify | FileSystemRights.ChangePermissions;
        const InheritanceFlags Children = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        static void DirectoryAccess(string path, SecurityIdentifier sid, FileSystemRights rights, bool recursive = true) {
            Safety.NoLinks(path);
            Directory.CreateDirectory(path);
            Safety.NoLinks(path);
            var acl = Directory.GetAccessControl(path);
            acl.SetAccessRule(new FileSystemAccessRule(sid, rights, recursive ? Children : InheritanceFlags.None,
                PropagationFlags.None, AccessControlType.Allow));
            Directory.SetAccessControl(path, acl);
        }
        static void FileAccessFor(string path, SecurityIdentifier sid, FileSystemRights rights) {
            Safety.NoLinks(path);
            ConfigRepair.RequireSingleLink(path);
            var acl = File.GetAccessControl(path);
            acl.SetAccessRule(new FileSystemAccessRule(sid, rights, AccessControlType.Allow));
            File.SetAccessControl(path, acl);
        }
        static void PreferencesAccess(SecurityIdentifier sid, bool remove) {
            if (!remove) using (Registry.CurrentUser.CreateSubKey(Preferences)) { }
            using (var key = Registry.CurrentUser.OpenSubKey(Preferences, RegistryKeyPermissionCheck.ReadWriteSubTree,
                RegistryRights.ReadKey | RegistryRights.ChangePermissions)) {
                if (key == null) {
                    if (remove) return;
                    throw new InvalidOperationException("Windows could not prepare the preview's game settings.");
                }
                var acl = key.GetAccessControl();
                if (remove) acl.PurgeAccessRules(sid);
                else acl.SetAccessRule(new RegistryAccessRule(sid, RegistryRights.ReadKey | RegistryRights.WriteKey,
                    InheritanceFlags.ContainerInherit, PropagationFlags.None, AccessControlType.Allow));
                key.SetAccessControl(acl);
            }
        }
        static void Access(InstallRecord record, SecurityIdentifier sid) {
            string root = record.Root, client = record.Client;
            DirectoryAccess(root, sid, Read, false);
            FileAccessFor(Path.Combine(root, "install.json"), sid, FileSystemRights.Read);
            DirectoryAccess(client, sid, Read);
            foreach (string dir in new[] { "saves", "reports" })
                DirectoryAccess(Path.Combine(root, dir), sid, Data);
            foreach (string dir in new[] { "Logs", @"BepInEx\cache", @"BepInEx\config" })
                DirectoryAccess(Path.Combine(client, dir), sid, Data);
            var log = Path.Combine(client, "BepInEx", "LogOutput.log");
            Safety.NoLinks(log);
            using (File.Open(log, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read)) { }
            FileAccessFor(log, sid, FileSystemRights.Modify);
            PreferencesAccess(sid, false);
        }
        internal static void PrepareMods(InstallRecord record) {
            if (record.Sandbox == SandboxIdentity.Mods)
                Directory.CreateDirectory(Safety.Child(record.Client,"BepInEx/plugins/Custom"));
        }
        internal static void Remove(InstallRecord record) {
            Safety.Tree(record.Root).Count();
            var extras = Safety.Child(record.Client,"BepInEx/plugins/Custom");
            if (Directory.Exists(extras) && Directory.GetFileSystemEntries(extras).Length != 0)
                throw new InvalidOperationException("Move your custom plugins out of "+extras+" before uninstalling this copy.");
            string name = SandboxIdentity.Name(record.InstallId);
            if (SandboxIdentity.DeriveAppContainerSidFromAppContainerName(name, out var pointer) != 0)
                throw new InvalidOperationException("Cannot verify sandbox identity for cleanup.");
            try {
                var sid = new SecurityIdentifier(pointer);
                PreferencesAccess(sid, true);
                foreach (string dir in new[] { record.Root, Path.Combine(record.Root, "saves"), Path.Combine(record.Root, "reports") }) {
                    Safety.NoLinks(dir);
                    if (!Directory.Exists(dir)) continue;
                    var acl = Directory.GetAccessControl(dir);
                    acl.PurgeAccessRules(sid);
                    Directory.SetAccessControl(dir, acl);
                }
                int result = DeleteAppContainerProfile(name);
                if (result != 0 && result != NotFound && result != unchecked((int)0x80070490))
                    throw new InvalidOperationException("Windows could not remove the sandbox profile (" + result.ToString("X8") + ").");
            } finally { SandboxIdentity.FreeSid(pointer); }
        }

        internal static Process Start(InstallRecord record, ProcessStartInfo start) {
            CheckHost(record.Root);
            PrepareMods(record);
            // No redirected tree may receive a permission change.
            foreach (var file in Safety.Tree(record.Root)) ConfigRepair.RequireSingleLink(file);
            var sid = Profile(record);
            try {
                Access(record, new SecurityIdentifier(sid));
                return StartRestricted(start, sid);
            } finally { SandboxIdentity.FreeSid(sid); }
        }

        // STARTUPINFOEX with PROC_THREAD_ATTRIBUTE_SECURITY_CAPABILITIES. Keep every
        // buffer alive until DeleteProcThreadAttributeList. No handles inherited.
        static Process StartRestricted(ProcessStartInfo start, IntPtr sid) {
            const uint ExtendedStartup = 0x80000, Suspended = 4;
            const int SecurityCapabilities = 0x20009;
            IntPtr size = IntPtr.Zero;
            InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref size);
            if (size == IntPtr.Zero) throw new Win32Exception();
            var list = Marshal.AllocHGlobal(size);
            bool initialized = false;
            IntPtr data = IntPtr.Zero;
            try {
                initialized = InitializeProcThreadAttributeList(list, 1, 0, ref size);
                if (!initialized) throw new Win32Exception();
                int bytes = Marshal.SizeOf(typeof(Capabilities));
                data = Marshal.AllocHGlobal(bytes);
                Marshal.StructureToPtr(new Capabilities { Sid = sid }, data, false);
                if (!UpdateProcThreadAttribute(list, 0, (IntPtr)SecurityCapabilities, data, (IntPtr)bytes, IntPtr.Zero, IntPtr.Zero))
                    throw new Win32Exception();
                var startup = new Startup { Size = Marshal.SizeOf(typeof(Startup)), Desktop = @"WinSta0\Default", Attributes = list };
                var cmd = new StringBuilder(FirewallPlan.Quote(start.FileName) + " " + start.Arguments);
                if (!CreateProcessW(start.FileName, cmd, IntPtr.Zero, IntPtr.Zero, false, ExtendedStartup | Suspended,
                    IntPtr.Zero, start.WorkingDirectory, ref startup, out var child)) throw new Win32Exception();
                Process process = null;
                try {
                    SandboxIdentity.Verify(child.Process, sid);
                    process = Process.GetProcessById(child.Id);
                    // Open the process while suspended so early exits still have a stable handle.
                    _ = process.Handle;
                    if (ResumeThread(child.Thread) != 1) throw new Win32Exception();
                    return process;
                } catch {
                    TerminateProcess(child.Process, 48);
                    process?.Dispose();
                    throw;
                } finally {
                    SandboxIdentity.CloseHandle(child.Thread);
                    SandboxIdentity.CloseHandle(child.Process);
                }
            } finally {
                if (initialized) DeleteProcThreadAttributeList(list);
                Marshal.FreeHGlobal(data);
                Marshal.FreeHGlobal(list);
            }
        }

        [StructLayout(LayoutKind.Sequential)] struct Capabilities {
            internal IntPtr Sid, Groups;
            internal uint Count, Reserved;
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Startup {
            internal int Size;
            internal string Reserved, Desktop, Title;
            internal uint X, Y, Width, Height, Columns, Rows, Fill, Flags;
            internal ushort Show, ReservedSize;
            internal IntPtr ReservedData, Input, Output, Error, Attributes;
        }
        [StructLayout(LayoutKind.Sequential)] struct Child {
            internal IntPtr Process, Thread;
            internal int Id, ThreadId;
        }
        [DllImport("userenv.dll", CharSet = CharSet.Unicode)]
        static extern int CreateAppContainerProfile(string name, string display, string description, IntPtr groups, int count, out IntPtr sid);
        [DllImport("userenv.dll", CharSet = CharSet.Unicode)]
        static extern int DeleteAppContainerProfile(string name);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref IntPtr size);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool UpdateProcThreadAttribute(IntPtr list, int flags, IntPtr attribute, IntPtr value, IntPtr size, IntPtr previous, IntPtr returned);
        [DllImport("kernel32.dll")] static extern void DeleteProcThreadAttributeList(IntPtr list);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        static extern bool CreateProcessW(string app, StringBuilder cmd, IntPtr processAttributes, IntPtr threadAttributes, bool inherit,
            uint flags, IntPtr environment, string directory, ref Startup startup, out Child child);
        [DllImport("kernel32.dll", SetLastError = true)] static extern uint ResumeThread(IntPtr thread);
        [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr process, uint code);
    }
}
