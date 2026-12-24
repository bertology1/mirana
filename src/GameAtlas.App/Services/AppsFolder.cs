using System.Runtime.InteropServices;
using GameAtlas.Core.Navigation;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace GameAtlas.App.Services;

/// <summary>
/// #375: Windows' own list of apps (shell:AppsFolder), Store and desktop: names, icons and the ids that open them.
/// Anyone may read it, so it needs no package capability. Shell COM through its vtables, as Native AOT has no COM interop.
/// Call from a background thread.
/// </summary>
internal static class AppsFolder
{
    private static readonly Guid FolderId = new("1e87508d-89c2-42f0-8a7e-645a0f50ca58");
    private static readonly Guid EnumItems = new("94f60519-2850-4924-aa5a-d15e84868039");
    private static readonly Guid ShellItem = new("43826d1e-e718-42ee-bc55-a1e261c37bfe");
    private static readonly Guid ShellItem2 = new("7e9fb0d3-919f-4307-ab2e-9b1860310c93");
    private static readonly Guid EnumShellItems = new("70629033-e363-4a28-a567-0db78006e6d7");
    private static readonly Guid ImageFactory = new("bcc18b79-ba16-442f-80c4-8a59c30c463b");
    private static readonly PropertyKey AppUserModelId = new() { Format = new("9f4c2855-9f79-4b39-a8d0-e1d42de1d5f3"), Id = 5 };

    public static unsafe IReadOnlyList<AppsFolderItem> List()
    {
        var items = new List<AppsFolderItem>();
        void* folder = null, list = null;
        try
        {
            fixed (Guid* id = &FolderId, iid = &ShellItem) Check(SHGetKnownFolderItem(id, 0, 0, iid, &folder));
            fixed (Guid* handler = &EnumItems, iid = &EnumShellItems)
                Check(((delegate* unmanaged[Stdcall]<void*, void*, Guid*, Guid*, void**, int>)Slot(folder, 3))(folder, null, handler, iid, &list));
            while (true)
            {
                void* item = null;
                uint got = 0;
                if (((delegate* unmanaged[Stdcall]<void*, uint, void**, uint*, int>)Slot(list, 3))(list, 1, &item, &got) != 0 || got == 0) break;
                try { if (Read(item) is { } app) items.Add(app); }
                finally { Release(item); }
            }
        }
        finally { Release(list); Release(folder); }
        return items;
    }

    private static unsafe AppsFolderItem? Read(void* item)
    {
        void* item2 = null;
        fixed (Guid* iid = &ShellItem2)
            if (((delegate* unmanaged[Stdcall]<void*, Guid*, void**, int>)Slot(item, 0))(item, iid, &item2) < 0) return null;
        char* name = null, id = null;
        try
        {
            // SIGDN_NORMALDISPLAY: the name as the Start menu shows it, in the player's language.
            if (((delegate* unmanaged[Stdcall]<void*, int, char**, int>)Slot(item2, 5))(item2, 0, &name) < 0) return null;
            fixed (PropertyKey* key = &AppUserModelId)
                if (((delegate* unmanaged[Stdcall]<void*, PropertyKey*, char**, int>)Slot(item2, 17))(item2, key, &id) < 0) return null;
            var app = new AppsFolderItem(new string(name), new string(id));
            return string.IsNullOrWhiteSpace(app.Name) || string.IsNullOrWhiteSpace(app.Id) ? null : app;
        }
        finally { Marshal.FreeCoTaskMem((nint)name); Marshal.FreeCoTaskMem((nint)id); Release(item2); }
    }

    private static readonly SemaphoreSlim Turn = new(4);
    private static int _failures;

    /// <summary>Notes why an app has no icon, for the first few only.</summary>
    private static Image? None(string id, string step, int code)
    {
        if (Interlocked.Increment(ref _failures) <= 5) CrashLog.Note("Add app: icon", $"{id}: {step} 0x{code:X8}");
        return null;
    }

    /// <summary>The app's icon as Windows draws it, as a PNG; null when it has none.</summary>
    public static async Task<IRandomAccessStream?> IconAsync(string id, int size = 256)
    {
        try
        {
            await Turn.WaitAsync(); // a long list asks for all its icons at once
            Image? image;
            try { image = await Task.Run(() => Pixels(id, size)); }
            finally { Turn.Release(); }
            if (image is null) return null;
            var stream = new InMemoryRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
            encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)image.Width, (uint)image.Height, 96, 96, image.Bytes);
            await encoder.FlushAsync();
            stream.Seek(0);
            return stream;
        }
        catch (Exception ex) { CrashLog.Note("Add app: icon", $"{id}: {ex.GetType().Name} 0x{ex.HResult:X8}"); return null; }
    }

    private sealed record Image(int Width, int Height, byte[] Bytes);

    private static unsafe Image? Pixels(string id, int size)
    {
        void* factory = null;
        nint bitmap = 0;
        try
        {
            fixed (char* path = $@"shell:AppsFolder\{id}")
            fixed (Guid* iid = &ImageFactory)
                if (SHCreateItemFromParsingName(path, null, iid, &factory) is < 0 and var hr) return None(id, "not found", hr);
            const int iconOnly = 0x4;
            var get = (delegate* unmanaged[Stdcall]<void*, Size, int, nint*, int>)Slot(factory, 3);
            var got = get(factory, new Size { Width = size, Height = size }, iconOnly, &bitmap);
            if (got < 0 || bitmap == 0) return None(id, "no image", got);
            Bitmap info;
            if (GetObjectW(bitmap, sizeof(Bitmap), &info) == 0 || info.Width <= 0 || info.Height == 0) return None(id, "no bitmap", 0);
            var (width, height) = (info.Width, Math.Abs(info.Height));
            var header = new BitmapInfo { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 }; // top row first
            var bytes = new byte[width * height * 4];
            var dc = GetDC(0);
            try { fixed (byte* p = bytes) if (GetDIBits(dc, bitmap, 0, (uint)height, p, &header, 0) == 0) return None(id, "no pixels", 0); }
            finally { _ = ReleaseDC(0, dc); }
            // An icon without an alpha channel comes back all clear: it's opaque.
            var clear = true;
            for (var i = 3; i < bytes.Length && clear; i += 4) clear = bytes[i] == 0;
            if (clear) for (var i = 3; i < bytes.Length; i += 4) bytes[i] = 255;
            return new Image(width, height, bytes);
        }
        finally { if (bitmap != 0) DeleteObject(bitmap); Release(factory); }
    }

    private static unsafe void* Slot(void* com, int index) => (*(void***)com)[index];
    private static unsafe void Release(void* com) { if (com != null) ((delegate* unmanaged[Stdcall]<void*, uint>)Slot(com, 2))(com); }
    private static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }

    [StructLayout(LayoutKind.Sequential)] private struct PropertyKey { public Guid Format; public uint Id; }
    [StructLayout(LayoutKind.Sequential)] private struct Size { public int Width, Height; }
    [StructLayout(LayoutKind.Sequential)] private struct Bitmap { public int Type, Width, Height, WidthBytes; public ushort Planes, BitsPixel; public nint Bits; }
    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        public uint Size; public int Width, Height; public ushort Planes, BitCount;
        public uint Compression, SizeImage; public int XPels, YPels; public uint Used, Important;
        public uint Color; // one palette entry, unused at 32 bits
    }

    [DllImport("shell32.dll")] private static extern unsafe int SHGetKnownFolderItem(Guid* id, uint flags, nint token, Guid* iid, void** item);
    [DllImport("shell32.dll")] private static extern unsafe int SHCreateItemFromParsingName(char* path, void* bind, Guid* iid, void** item);
    [DllImport("gdi32.dll")] private static extern unsafe int GetObjectW(nint handle, int size, Bitmap* info);
    [DllImport("gdi32.dll")] private static extern unsafe int GetDIBits(nint dc, nint bitmap, uint start, uint lines, byte* bits, BitmapInfo* info, uint usage);
    [DllImport("gdi32.dll")] private static extern int DeleteObject(nint handle);
    [DllImport("user32.dll")] private static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint hwnd, nint dc);
}
