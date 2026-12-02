using System.Runtime.InteropServices;

namespace SpaceSearch.Core.Native;

/// <summary>
/// Minimal, trimming/AOT friendly reader for Windows shell links (.lnk files).
/// The COM vtable is called directly so that no built-in COM marshalling is required.
/// </summary>
public static class ShellLink
{
    private static readonly Guid ClsidShellLink = new("00021401-0000-0000-C000-000000000046");
    private static readonly Guid IidShellLinkW = new("000214F9-0000-0000-C000-000000000046");

    private const uint CLSCTX_INPROC_SERVER = 0x1;
    private const uint SLGP_RAWPATH = 0x4;
    private const int BufferChars = 1024;

    /// <summary>Resolves the target path and description of a .lnk file.</summary>
    public static bool TryResolve(string shortcutPath, out string? target, out string? description)
    {
        target = null;
        description = null;

        var instance = IntPtr.Zero;
        try
        {
            var clsid = ClsidShellLink;
            var iid = IidShellLinkW;
            var hr = User32.CoCreateInstance(ref clsid, IntPtr.Zero, CLSCTX_INPROC_SERVER, ref iid, out instance);
            if (hr < 0 || instance == IntPtr.Zero)
            {
                return false;
            }

            unsafe
            {
                var vtable = *(IntPtr**)instance;

                // IUnknown: 0 QueryInterface, 1 AddRef, 2 Release
                // IShellLinkW: 3 GetPath, 4 GetIDList, 5 SetIDList, 6 GetDescription, ...
                var getPath = (delegate* unmanaged<IntPtr, IntPtr, int, IntPtr, uint, int>)vtable[3];
                var getDescription = (delegate* unmanaged<IntPtr, IntPtr, int, uint>)vtable[6];

                var pathBuffer = Marshal.AllocHGlobal(BufferChars * sizeof(char));
                try
                {
                    if (getPath(instance, pathBuffer, BufferChars, IntPtr.Zero, SLGP_RAWPATH) >= 0)
                    {
                        var value = Marshal.PtrToStringUni(pathBuffer);
                        if (!string.IsNullOrWhiteSpace(value))
                        {
                            target = value;
                        }
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(pathBuffer);
                }

                var descriptionBuffer = Marshal.AllocHGlobal(BufferChars * sizeof(char));
                try
                {
                    if (getDescription(instance, descriptionBuffer, BufferChars) >= 0)
                    {
                        var value = Marshal.PtrToStringUni(descriptionBuffer);
                        if (!string.IsNullOrWhiteSpace(value))
                        {
                            description = value;
                        }
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(descriptionBuffer);
                }
            }

            return target is not null;
        }
        catch (Exception)
        {
            return false;
        }
        finally
        {
            if (instance != IntPtr.Zero)
            {
                unsafe
                {
                    var vtable = *(IntPtr**)instance;
                    var release = (delegate* unmanaged<IntPtr, uint>)vtable[2];
                    release(instance);
                }
            }
        }
    }
}

