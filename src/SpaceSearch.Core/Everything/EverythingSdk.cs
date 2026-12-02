using System.Reflection;
using System.Text;
using System.Runtime.InteropServices;

namespace SpaceSearch.Core.Everything;

/// <summary>
/// Late bound wrapper around the official Everything SDK (<c>Everything64.dll</c>).
/// The DLL is resolved at runtime (next to the executable or extracted from the
/// embedded resource) so that the launcher still starts when the SDK is absent;
/// file search is then simply disabled.
/// </summary>
public sealed class EverythingSdk : IDisposable
{
    private const string DllFileName = "Everything64.dll";
    private const string ResourceName = "SpaceSearch.Core.Resources.Everything64.dll";

    /// <summary>Everything is not running.</summary>
    public const uint ErrorIpc = 2;

    private IntPtr _library;
    private bool _disposed;

    private readonly SetSearchWDelegate? _setSearchW;
    private readonly SetMaxDelegate? _setMax;
    private readonly SetOffsetDelegate? _setOffset;
    private readonly SetMatchPathDelegate? _setMatchPath;
    private readonly SetMatchCaseDelegate? _setMatchCase;
    private readonly SetSortDelegate? _setSort;
    private readonly SetRequestFlagsDelegate? _setRequestFlags;
    private readonly QueryDelegate? _queryW;
    private readonly GetNumResultsDelegate? _getNumResults;
    private readonly IsFolderResultDelegate? _isFolderResult;
    private readonly GetResultFullPathNameDelegate? _getResultFullPathNameW;
    private readonly GetResultPathDelegate? _getResultPathW;
    private readonly GetResultFileNameDelegate? _getResultFileNameW;
    private readonly GetLastErrorDelegate? _getLastError;
    private readonly ExitDelegate? _exit;

    private EverythingSdk(IntPtr library)
    {
        _library = library;
        _setSearchW = Get<SetSearchWDelegate>("Everything_SetSearchW");
        _setMax = Get<SetMaxDelegate>("Everything_SetMax");
        _setOffset = Get<SetOffsetDelegate>("Everything_SetOffset");
        _setMatchPath = Get<SetMatchPathDelegate>("Everything_SetMatchPath");
        _setMatchCase = Get<SetMatchCaseDelegate>("Everything_SetMatchCase");
        _setSort = Get<SetSortDelegate>("Everything_SetSort");
        _setRequestFlags = Get<SetRequestFlagsDelegate>("Everything_SetRequestFlags");
        _queryW = Get<QueryDelegate>("Everything_QueryW");
        _getNumResults = Get<GetNumResultsDelegate>("Everything_GetNumResults");
        _isFolderResult = Get<IsFolderResultDelegate>("Everything_IsFolderResult");
        _getResultFullPathNameW = Get<GetResultFullPathNameDelegate>("Everything_GetResultFullPathNameW");
        _getResultPathW = Get<GetResultPathDelegate>("Everything_GetResultPathW");
        _getResultFileNameW = Get<GetResultFileNameDelegate>("Everything_GetResultFileNameW");
        _getLastError = Get<GetLastErrorDelegate>("Everything_GetLastError");
        _exit = Get<ExitDelegate>("Everything_Exit");
    }

    /// <summary>True when the required entry points could be resolved.</summary>
    public bool IsUsable => _library != IntPtr.Zero && _queryW is not null && _getNumResults is not null;

    /// <summary>
    /// Tries to load the Everything SDK. Returns <c>null</c> when the DLL is missing.
    /// </summary>
    public static EverythingSdk? TryLoad()
    {
        foreach (var candidate in CandidatePaths())
        {
            if (!File.Exists(candidate))
            {
                continue;
            }

            var sdk = TryLoadFrom(candidate);
            if (sdk is not null)
            {
                return sdk;
            }
        }

        return null;
    }

    /// <summary>Full path of the directory that holds the extracted SDK DLL.</summary>
    public static string RuntimeDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SpaceSearch",
        "runtime");

    private static IEnumerable<string> CandidatePaths()
    {
        yield return Path.Combine(AppContext.BaseDirectory, DllFileName);
        yield return Path.Combine(RuntimeDirectory, DllFileName);
    }

    private static EverythingSdk? TryLoadFrom(string path)
    {
        try
        {
            if (!NativeLibrary.TryLoad(path, out var library))
            {
                return null;
            }

            var sdk = new EverythingSdk(library);
            return sdk.IsUsable ? sdk : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Extracts the embedded SDK DLL to the runtime directory and loads it.
    /// </summary>
    public static EverythingSdk? TryLoadEmbedded()
    {
        try
        {
            Directory.CreateDirectory(RuntimeDirectory);
            var target = Path.Combine(RuntimeDirectory, DllFileName);

            if (!File.Exists(target))
            {
                using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName);
                if (stream is null)
                {
                    return null;
                }

                using var file = File.Create(target);
                stream.CopyTo(file);
            }

            return TryLoadFrom(target);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Runs a search and returns the raw results.</summary>
    public IReadOnlyList<EverythingEntry> Search(string query, int maxResults, int offset = 0)
    {
        if (!IsUsable)
        {
            return [];
        }

        _setMatchPath!(0);
        _setMatchCase!(0);
        _setSort!(EverythingProtocol.SortNameAscending);
        _setRequestFlags!(EverythingProtocol.RequestFullPathAndFileName);
        _setOffset!(unchecked((uint)Math.Max(0, offset)));
        _setMax!(unchecked((uint)Math.Clamp(maxResults, 1, 10_000)));
        _setSearchW!(query);

        if (_queryW!(1) == 0)
        {
            return [];
        }

        var count = Math.Min(_getNumResults!(), 10_000);
        var results = new List<EverythingEntry>((int)count);
        var buffer = new StringBuilder(1024);

        for (uint i = 0; i < count; i++)
        {
            var fullPath = ReadFullPath(i, buffer);

            if (string.IsNullOrWhiteSpace(fullPath))
            {
                // Older SDK builds only know the separate path and file name.
                var directory = _getResultPathW is not null ? _getResultPathW(i) : IntPtr.Zero;
                var fileName = _getResultFileNameW is not null ? _getResultFileNameW(i) : IntPtr.Zero;
                var dir = directory != IntPtr.Zero ? Marshal.PtrToStringUni(directory) : null;
                var name = fileName != IntPtr.Zero ? Marshal.PtrToStringUni(fileName) : null;

                if (string.IsNullOrWhiteSpace(dir) || string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                fullPath = Path.Combine(dir, name);
            }

            var isFolder = _isFolderResult is not null && _isFolderResult(i) != 0;
            results.Add(new EverythingEntry(fullPath!, Path.GetFileName(fullPath!), isFolder));
        }

        return results;
    }

    /// <summary>Reads the full path of a result.</summary>
    private string? ReadFullPath(uint index, StringBuilder buffer)
    {
        if (_getResultFullPathNameW is null)
        {
            return null;
        }

        buffer.Length = 0;

        try
        {
            var length = _getResultFullPathNameW(index, buffer, (uint)buffer.Capacity);
            return length > 0 ? buffer.ToString() : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>The last error reported by the SDK.</summary>
    public uint LastError => _getLastError is null ? 0 : _getLastError();

    private T? Get<T>(string export) where T : Delegate
    {
        if (_library == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            if (!NativeLibrary.TryGetExport(_library, export, out var address))
            {
                return null;
            }

            return Marshal.GetDelegateForFunctionPointer<T>(address);
        }
        catch (Exception)
        {
            return null;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        try
        {
            _exit?.Invoke();
        }
        catch (Exception)
        {
            // The SDK may already be gone.
        }

        if (_library != IntPtr.Zero)
        {
            NativeLibrary.Free(_library);
            _library = IntPtr.Zero;
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void SetSearchWDelegate([MarshalAs(UnmanagedType.LPWStr)] string value);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void SetMaxDelegate(uint value);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void SetOffsetDelegate(uint value);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void SetMatchPathDelegate(int value);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void SetMatchCaseDelegate(int value);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void SetSortDelegate(uint value);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void SetRequestFlagsDelegate(uint value);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int QueryDelegate(int wait);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint GetNumResultsDelegate();

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int IsFolderResultDelegate(uint index);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint GetResultFullPathNameDelegate(uint index, [MarshalAs(UnmanagedType.LPWStr)] StringBuilder buffer, uint sizeInCharacters);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate IntPtr GetResultPathDelegate(uint index);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate IntPtr GetResultFileNameDelegate(uint index);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint GetLastErrorDelegate();

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int ExitDelegate();
}


