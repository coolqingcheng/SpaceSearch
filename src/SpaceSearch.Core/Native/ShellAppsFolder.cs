using System.Runtime.InteropServices;

namespace SpaceSearch.Core.Native;

/// <summary>An entry discovered inside Windows <c>shell:AppsFolder</c>.</summary>
internal sealed record ShellAppInfo(string Name, string ParsingName);

/// <summary>
/// Trimming and NativeAOT friendly bridge to Windows <c>shell:AppsFolder</c>.
/// Enumerates Microsoft Store / MSIX / UWP applications, extracts their high-DPI icons
/// via <c>IShellItemImageFactory</c>, and launches them via <c>IApplicationActivationManager</c>
/// using direct COM vtable calls without built-in COM marshalling.
/// </summary>
internal static class ShellAppsFolder
{
    public const string Prefix = @"shell:AppsFolder\";

    private static readonly Guid FolderIdAppsFolder = new("1E87508D-89C2-42F0-8A7E-645A0F50CA58");
    private static readonly Guid BhidEnumItems = new("94F60519-2850-4924-AA5A-D15E84868039");
    private static readonly Guid IidShellItem = new("43826D1E-E718-42EE-BC55-A1E261C37BFE");
    private static readonly Guid IidEnumShellItems = new("70629033-E363-4A28-A567-0DB78006E6D7");
    private static readonly Guid IidShellItemImageFactory = new("BCC18B79-BA16-442F-80C4-8A59C30C463B");
    private static readonly Guid ClsidApplicationActivationManager = new("45BA127D-10A8-46EA-8AB7-56EA9078943C");
    private static readonly Guid IidApplicationActivationManager = new("2E941141-7F97-4756-8BA1-9D169A154E46");

    private const uint CoinitApartmentThreaded = 0x2;
    private const uint ClsctxLocalServer = 0x4;
    private const uint ClsctxInprocServer = 0x1;
    private const uint SigdnNormalDisplay = 0x00000000;
    private const uint SigdnParentRelativeParsing = 0x80018001;
    private const uint SiigbfResizeToFit = 0x00000000;
    private const uint SiigbfBiggerSizeOk = 0x00000001;
    private const uint SiigbfIconOnly = 0x00000004;
    private const int RpcEChangedMode = unchecked((int)0x80010106);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSize
    {
        public int Cx;
        public int Cy;
    }

    /// <summary>Enumerates all applications visible in <c>shell:AppsFolder</c>.</summary>
    public static IReadOnlyList<ShellAppInfo> Enumerate()
    {
        var results = new List<ShellAppInfo>();
        var comInit = CoInitializeEx(IntPtr.Zero, CoinitApartmentThreaded);
        var shouldUninit = comInit >= 0;

        if (comInit < 0 && comInit != RpcEChangedMode)
        {
            return results;
        }

        var folderItem = IntPtr.Zero;
        var enumItems = IntPtr.Zero;
        try
        {
            var folderId = FolderIdAppsFolder;
            var iidItem = IidShellItem;
            if (SHGetKnownFolderItem(ref folderId, 0, IntPtr.Zero, ref iidItem, out folderItem) < 0 || folderItem == IntPtr.Zero)
            {
                return results;
            }

            unsafe
            {
                // IShellItem slot 3: BindToHandler(pbc, bhid, riid, ppv)
                var folderVtable = *(IntPtr**)folderItem;
                var bindToHandler = (delegate* unmanaged<IntPtr, IntPtr, Guid*, Guid*, IntPtr*, int>)folderVtable[3];
                var bhid = BhidEnumItems;
                var iidEnum = IidEnumShellItems;
                if (bindToHandler(folderItem, IntPtr.Zero, &bhid, &iidEnum, &enumItems) < 0 || enumItems == IntPtr.Zero)
                {
                    return results;
                }

                // IEnumShellItems slot 3: Next(celt, rgelt, pceltFetched)
                var enumVtable = *(IntPtr**)enumItems;
                var next = (delegate* unmanaged<IntPtr, uint, IntPtr*, uint*, int>)enumVtable[3];

                while (true)
                {
                    var childItem = IntPtr.Zero;
                    uint fetched = 0;
                    var hr = next(enumItems, 1, &childItem, &fetched);
                    if (hr != 0 || fetched == 0 || childItem == IntPtr.Zero)
                    {
                        break;
                    }

                    try
                    {
                        var name = GetDisplayName(childItem, SigdnNormalDisplay);
                        var parsingName = GetDisplayName(childItem, SigdnParentRelativeParsing);

                        if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(parsingName))
                        {
                            results.Add(new ShellAppInfo(name, parsingName));
                        }
                    }
                    finally
                    {
                        ReleaseCom(childItem);
                    }
                }
            }
        }
        catch (Exception)
        {
            // Keep whatever apps were collected before any shell hiccup.
        }
        finally
        {
            ReleaseCom(enumItems);
            ReleaseCom(folderItem);
            if (shouldUninit)
            {
                CoUninitialize();
            }
        }

        return results;
    }

    /// <summary>
    /// Extracts a 32-bit HBITMAP icon for a <c>shell:AppsFolder\...</c> parsing path.
    /// Caller owns the returned HBITMAP and must free it with <see cref="Gdi.DeleteObject"/>.
    /// </summary>
    public static IntPtr ExtractHbitmap(string parsingPath, int size)
    {
        if (string.IsNullOrWhiteSpace(parsingPath))
        {
            return IntPtr.Zero;
        }

        var comInit = CoInitializeEx(IntPtr.Zero, CoinitApartmentThreaded);
        var shouldUninit = comInit >= 0;

        if (comInit < 0 && comInit != RpcEChangedMode)
        {
            return IntPtr.Zero;
        }

        var factory = IntPtr.Zero;
        try
        {
            var iidFactory = IidShellItemImageFactory;
            if (SHCreateItemFromParsingName(parsingPath, IntPtr.Zero, ref iidFactory, out factory) < 0 || factory == IntPtr.Zero)
            {
                return IntPtr.Zero;
            }

            unsafe
            {
                // IShellItemImageFactory slot 3: GetImage(SIZE size, SIIGBF flags, HBITMAP* phbm)
                var vtable = *(IntPtr**)factory;
                var getImage = (delegate* unmanaged<IntPtr, NativeSize, uint, IntPtr*, int>)vtable[3];
                var nativeSize = new NativeSize { Cx = size, Cy = size };
                var hbitmap = IntPtr.Zero;

                var hr = getImage(factory, nativeSize, SiigbfResizeToFit | SiigbfBiggerSizeOk, &hbitmap);
                if (hr < 0 || hbitmap == IntPtr.Zero)
                {
                    hr = getImage(factory, nativeSize, SiigbfIconOnly, &hbitmap);
                }

                return hr >= 0 ? hbitmap : IntPtr.Zero;
            }
        }
        catch (Exception)
        {
            return IntPtr.Zero;
        }
        finally
        {
            ReleaseCom(factory);
            if (shouldUninit)
            {
                CoUninitialize();
            }
        }
    }

    /// <summary>Activates a packaged Windows app by its AppUserModelId (AUMID).</summary>
    public static bool TryActivateApp(string aumid)
    {
        if (string.IsNullOrWhiteSpace(aumid))
        {
            return false;
        }

        var comInit = CoInitializeEx(IntPtr.Zero, CoinitApartmentThreaded);
        var shouldUninit = comInit >= 0;

        if (comInit < 0 && comInit != RpcEChangedMode)
        {
            return false;
        }

        var manager = IntPtr.Zero;
        var aumidPtr = IntPtr.Zero;
        try
        {
            var clsid = ClsidApplicationActivationManager;
            var iid = IidApplicationActivationManager;
            var hr = User32.CoCreateInstance(ref clsid, IntPtr.Zero, ClsctxLocalServer | ClsctxInprocServer, ref iid, out manager);
            if (hr < 0 || manager == IntPtr.Zero)
            {
                return false;
            }

            aumidPtr = Marshal.StringToCoTaskMemUni(aumid);
            unsafe
            {
                // IApplicationActivationManager slot 3: ActivateApplication(appUserModelId, arguments, options, processId)
                var vtable = *(IntPtr**)manager;
                var activate = (delegate* unmanaged<IntPtr, IntPtr, IntPtr, uint, uint*, int>)vtable[3];
                uint processId = 0;
                hr = activate(manager, aumidPtr, IntPtr.Zero, 0, &processId);
                return hr >= 0;
            }
        }
        catch (Exception)
        {
            return false;
        }
        finally
        {
            if (aumidPtr != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(aumidPtr);
            }

            ReleaseCom(manager);
            if (shouldUninit)
            {
                CoUninitialize();
            }
        }
    }

    private static unsafe string? GetDisplayName(IntPtr shellItem, uint sigdn)
    {
        // IShellItem slot 5: GetDisplayName(SIGDN sigdnName, LPWSTR* ppszName)
        var vtable = *(IntPtr**)shellItem;
        var getDisplayName = (delegate* unmanaged<IntPtr, uint, IntPtr*, int>)vtable[5];
        var strPtr = IntPtr.Zero;
        if (getDisplayName(shellItem, sigdn, &strPtr) < 0 || strPtr == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            return Marshal.PtrToStringUni(strPtr);
        }
        finally
        {
            Marshal.FreeCoTaskMem(strPtr);
        }
    }

    private static unsafe void ReleaseCom(IntPtr ptr)
    {
        if (ptr == IntPtr.Zero)
        {
            return;
        }

        var vtable = *(IntPtr**)ptr;
        var release = (delegate* unmanaged<IntPtr, uint>)vtable[2];
        release(ptr);
    }

    [DllImport("ole32.dll")]
    private static extern int CoInitializeEx(IntPtr pvReserved, uint dwCoInit);

    [DllImport("ole32.dll")]
    private static extern void CoUninitialize();

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderItem(
        ref Guid rfid,
        uint flags,
        IntPtr hToken,
        ref Guid riid,
        out IntPtr ppv);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(
        string pszPath,
        IntPtr pbc,
        ref Guid riid,
        out IntPtr ppv);
}
