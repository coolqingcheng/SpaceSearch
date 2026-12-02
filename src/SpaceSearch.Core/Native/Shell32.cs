using System.Runtime.InteropServices;

namespace SpaceSearch.Core.Native;

/// <summary>Shell entry points that are used to render high quality shell icons.</summary>
internal static class Shell32
{
    /// <summary>Return the handle of the large icon of a file.</summary>
    public const uint ShgfiIcon = 0x00000100;

    /// <summary>Return the handle of the small icon of a file.</summary>
    public const uint ShgfiSmallIcon = 0x00000400;

    /// <summary>Use the system image list to retrieve the icon.</summary>
    public const uint ShgfiSysIconIndex = 0x00004000;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct SHELFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr SHGetFileInfo(
        string pszPath,
        uint dwFileAttributes,
        ref SHELFILEINFO psfi,
        uint cbFileInfo,
        uint uFlags);
}
