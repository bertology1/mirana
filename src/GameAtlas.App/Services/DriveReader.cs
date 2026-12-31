using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace GameAtlas.App.Services;

/// <summary>#453: whether a drive is an SD card, from how Windows says it's connected. Reads its description only, never its files; needs no admin rights.</summary>
internal static partial class DriveReader
{
    private const uint QueryProperty = 0x002D1400; // IOCTL_STORAGE_QUERY_PROPERTY
    private const int BusTypeAt = 28, BusTypeSd = 12, BusTypeMmc = 13; // in STORAGE_DEVICE_DESCRIPTOR

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeviceIoControl(SafeFileHandle device, uint code, byte[] input, int inputSize, [Out] byte[] output, int outputSize, out int returned, nint overlapped);

    /// <param name="root">"D:\"</param>
    public static bool IsCard(string root)
    {
        try
        {
            using var device = CreateFile($@"\\.\{root.TrimEnd('\\')}", 0, 3, 0, 3, 0, 0);
            if (device.IsInvalid) return false;
            var answer = new byte[256];
            // The query: StorageDeviceProperty, PropertyStandardQuery.
            return DeviceIoControl(device, QueryProperty, new byte[12], 12, answer, answer.Length, out var n, 0) && n >= BusTypeAt + 4
                && BitConverter.ToInt32(answer, BusTypeAt) is BusTypeSd or BusTypeMmc;
        }
        catch (Exception) { return false; }
    }
}
