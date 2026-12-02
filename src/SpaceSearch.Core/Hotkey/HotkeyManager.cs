using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using SpaceSearch.Core.Native;

namespace SpaceSearch.Core.Hotkey;

/// <summary>
/// Registers a system wide hot key. The hot key is received on a dedicated thread
/// that owns a message only window, which is the only reliable way to get WM_HOTKEY
/// without pumping messages on the UI thread.
/// </summary>
/// <remarks>
/// The registration itself has to run on the thread that owns the window. Windows
/// refuses a hot key for a window of a foreign thread, so every change is sent to
/// the worker thread and executed there.
/// </remarks>
public sealed class HotkeyManager : IDisposable
{
    private const int HotkeyId = 0xBEEF;
    private const uint WakeUpMessage = 0x8001;

    private static readonly User32.WindowProc s_windowProc = OnWindowMessage;
    private static int s_instanceCounter;

    private readonly Thread _thread;
    private readonly ManualResetEventSlim _started = new(false);
    private readonly ConcurrentQueue<Action> _commands = new();

    private Action? _callback;
    private IntPtr _window;
    private HotkeySpec? _registered;
    private volatile bool _stopping;

    public HotkeyManager()
    {
        _thread = new Thread(WorkerLoop)
        {
            IsBackground = true,
            Name = "SpaceSearch.HotKey",
        };

        _thread.Start();
        _started.Wait(TimeSpan.FromSeconds(3));
    }

    /// <summary>The currently registered shortcut.</summary>
    public HotkeySpec? Registered => _registered;

    /// <summary>The last Win32 error, useful when the registration fails.</summary>
    public int LastError { get; private set; }

    /// <summary>The message-only window handle owning the hot key.</summary>
    internal IntPtr WindowHandle => _window;

    /// <summary>Raised when the registered shortcut is pressed.</summary>
    public event Action? Pressed;

    /// <summary>
    /// Registers the given shortcut. Returns false when the shortcut is already
    /// taken by another application.
    /// </summary>
    public bool Register(HotkeySpec spec, Action callback)
    {
        if (_stopping || _window == IntPtr.Zero)
        {
            return false;
        }

        _callback = callback;

        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        _commands.Enqueue(() =>
        {
            try
            {
                UnregisterOnWindow();
                completion.TrySetResult(RegisterOnWindow(spec));
            }
            catch (Exception)
            {
                completion.TrySetResult(false);
            }
        });

        // Wake the worker thread up so that it runs the command.
        User32.PostMessage(_window, WakeUpMessage, IntPtr.Zero, IntPtr.Zero);

        return completion.Task.Wait(TimeSpan.FromSeconds(3)) && completion.Task.Result;
    }

    private bool RegisterOnWindow(HotkeySpec spec)
    {
        if (_window == IntPtr.Zero)
        {
            LastError = 0;
            return false;
        }

        if (!User32.RegisterHotKey(_window, HotkeyId, spec.Modifiers, spec.VirtualKey))
        {
            LastError = Marshal.GetLastWin32Error();
            return false;
        }

        LastError = 0;
        _registered = spec;
        return true;
    }

    private void UnregisterOnWindow()
    {
        if (_window == IntPtr.Zero || _registered is null)
        {
            return;
        }

        User32.UnregisterHotKey(_window, HotkeyId);
        _registered = null;
    }

    private void WorkerLoop()
    {
        var classNamePtr = IntPtr.Zero;
        try
        {
            // The class name has to be unique, otherwise a second manager in the same
            // process runs into ERROR_CLASS_ALREADY_EXISTS.
            var className = "SpaceSearchHotKeyWindow_" +
                            Environment.ProcessId.ToString("x") + "_" +
                            Interlocked.Increment(ref s_instanceCounter).ToString("x");
            var hInstance = Kernel32.GetModuleHandle(null);

            classNamePtr = Marshal.StringToHGlobalUni(className);
            var windowClass = new User32.WNDCLASSEX
            {
                cbSize = (uint)Marshal.SizeOf<User32.WNDCLASSEX>(),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(s_windowProc),
                hInstance = hInstance,
                lpszClassName = classNamePtr,
            };

            if (!User32.RegisterClassEx(ref windowClass))
            {
                LastError = Marshal.GetLastWin32Error();
                _started.Set();
                return;
            }

            _window = User32.CreateWindowEx(
                0,
                classNamePtr,
                IntPtr.Zero,
                0,
                0,
                0,
                0,
                0,
                new IntPtr(User32.HWND_MESSAGE),
                IntPtr.Zero,
                hInstance,
                IntPtr.Zero);

            if (_window == IntPtr.Zero)
            {
                LastError = Marshal.GetLastWin32Error();
            }

            _started.Set();

            while (!_stopping)
            {
                if (User32.GetMessage(out var message, IntPtr.Zero, 0, 0) <= 0)
                {
                    break;
                }

                if (message.message == WakeUpMessage)
                {
                    RunCommands();
                    continue;
                }

                if (message.message == User32.WM_HOTKEY)
                {
                    // Grant foreground activation permission to the UI thread in this process
                    // before posting back to Avalonia.
                    User32.AllowSetForegroundWindow(Environment.ProcessId);
                    FireHotkey();
                    continue;
                }

                User32.TranslateMessage(ref message);
                User32.DispatchMessage(ref message);
            }
        }
        catch (Exception)
        {
            _started.Set();
        }
        finally
        {
            if (_window != IntPtr.Zero)
            {
                User32.DestroyWindow(_window);
                _window = IntPtr.Zero;
            }

            if (classNamePtr != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(classNamePtr);
            }
        }
    }

    private void FireHotkey()
    {
        try
        {
            Pressed?.Invoke();
        }
        catch (Exception)
        {
            // Listener failures must not break the hot key message loop.
        }

        try
        {
            _callback?.Invoke();
        }
        catch (Exception)
        {
            // Callback failures must not break the hot key message loop.
        }
    }

    private void RunCommands()
    {
        while (_commands.TryDequeue(out var command))
        {
            try
            {
                command();
            }
            catch (Exception)
            {
                // A failing command must not stop the message loop.
            }
        }
    }

    private static IntPtr OnWindowMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        return User32.DefWindowProc(hwnd, message, wParam, lParam);
    }

    public void Dispose()
    {
        if (_stopping)
        {
            return;
        }

        _stopping = true;

        if (_window != IntPtr.Zero)
        {
            // The unregister and the quit have to run on the worker thread.
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            _commands.Enqueue(() =>
            {
                UnregisterOnWindow();
                User32.PostQuitMessage(0);
                completion.TrySetResult(true);
            });

            User32.PostMessage(_window, WakeUpMessage, IntPtr.Zero, IntPtr.Zero);

            // Give the worker a moment to release the shortcut.
            completion.Task.Wait(TimeSpan.FromSeconds(2));
        }
    }
}
