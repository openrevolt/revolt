using System.Runtime.InteropServices;
using SharpPcap;

namespace Revolt.Sniff;

public static class PCap {
    private const uint loadLibrarySearchDllLoadDir = 0x00000100;
    private const uint loadLibrarySearchSystem32 = 0x00000800;
    private const uint searchFlags = loadLibrarySearchDllLoadDir | loadLibrarySearchSystem32;
    private const uint getModuleHandleExFlagFromAddress = 0x00000004;

    [DllImport("kernel32.dll", EntryPoint = "LoadLibraryExW", ExactSpelling = true, CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr LoadLibraryEx(string fileName, IntPtr reserved, uint flags);

    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleExW", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetModuleHandleEx(uint flags, IntPtr address, out IntPtr module);

    public static bool Init() {
        if (!OperatingSystem.IsWindows()) return true;

        string directory = Directory.GetCurrentDirectory();
        string packetPath = Path.Combine(directory, "Packet.dll");
        string pcapPath = Path.Combine(directory, "wpcap.dll");

        try {
            using FileStream packetFile = ExtractAndVerify(packetPath);
            using FileStream pcapFile = ExtractAndVerify(pcapPath);

            IntPtr packet = LoadLibraryEx(packetPath, IntPtr.Zero, searchFlags);
            if (packet == IntPtr.Zero) return false;

            IntPtr pcap = LoadLibraryEx(pcapPath, IntPtr.Zero, searchFlags);
            if (pcap == IntPtr.Zero) {
                NativeLibrary.Free(packet);
                return false;
            }

            // SharpPcap 6.3.1 registers its own resolver only on non-Windows platforms.
            NativeLibrary.SetDllImportResolver(typeof(ICaptureDevice).Assembly, (name, _, _) => {
                if (!name.Equals("wpcap", StringComparison.OrdinalIgnoreCase)
                    && !name.Equals("wpcap.dll", StringComparison.OrdinalIgnoreCase)) return IntPtr.Zero;

                // Give the runtime its own reference to the verified module already in memory.
                if (!GetModuleHandleEx(getModuleHandleExFlagFromAddress, pcap, out IntPtr handle)) {
                    throw new DllNotFoundException(pcapPath);
                }
                return handle;
            });
            return true;
        }
        catch (IOException) {
            return false;
        }
        catch (UnauthorizedAccessException) {
            return false;
        }
    }

    private static FileStream ExtractAndVerify(string path) {
        string resourceName = $"Revolt.Pcap.{Path.GetFileName(path)}";
        using Stream resource = typeof(PCap).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new IOException($"Missing embedded resource {resourceName}.");
        byte[] embedded = new byte[checked((int)resource.Length)];
        resource.ReadExactly(embedded);

        // Replace the directory entry so an existing symlink or hard link is not followed.
        string temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        FileStream temporary = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try {
            using (temporary) {
                temporary.Write(embedded);
            }
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally {
            File.Delete(temporaryPath);
        }

        // Hold a read handle that denies writes and deletion until the loader has mapped the file.
        FileStream file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try {
            if (file.Length != embedded.Length) throw new IOException($"Unexpected size for {path}.");
            byte[] extracted = new byte[embedded.Length];
            file.ReadExactly(extracted);
            if (!extracted.AsSpan().SequenceEqual(embedded)) throw new IOException($"Unexpected contents for {path}.");
            return file;
        }
        catch {
            file.Dispose();
            throw;
        }
    }
}
