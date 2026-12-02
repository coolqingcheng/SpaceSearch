using System.Collections.Concurrent;

namespace SpaceSearch.Core.Everything;

/// <summary>
/// Runs queries against a running Everything instance using the official SDK.
/// All SDK calls happen on a dedicated thread because the DLL owns a window handle
/// that is bound to the thread that created it.
/// </summary>
public sealed class EverythingClient : IDisposable
{
    private const int IdleWaitMs = 20;

    /// <summary>The search string of the connection probe.</summary>
    private const string ProbeQuery = "spacesearch_connection_probe";

    private readonly Thread _worker;
    private readonly AutoResetEvent _wakeup = new(false);
    private readonly ConcurrentQueue<PageRequest> _pages = new();
    private readonly object _sync = new();

    private QueryRequest? _pendingSearch;
    private ProbeRequest? _pendingProbe;
    private volatile bool _disposed;

    private EverythingSdk? _sdk;
    private bool _sdkResolved;

    public EverythingClient()
    {
        _worker = new Thread(WorkerLoop)
        {
            IsBackground = true,
            Name = "SpaceSearch.Everything",
        };
        _worker.Start();
    }

    /// <summary>True when the SDK was loaded successfully.</summary>
    public bool IsAvailable => _sdk is not null;

    /// <summary>True when Everything itself answered the last query.</summary>
    public bool IsEverythingRunning { get; private set; }

    /// <summary>
    /// Runs a search and returns the raw entries. Only the newest search matters,
    /// older ones are dropped.
    /// </summary>
    public Task<IReadOnlyList<EverythingEntry>> SearchAsync(string query, int maxResults, CancellationToken cancellationToken = default)
    {
        if (_disposed || string.IsNullOrWhiteSpace(query))
        {
            return Task.FromResult<IReadOnlyList<EverythingEntry>>([]);
        }

        var request = new QueryRequest(query.Trim(), Math.Clamp(maxResults, 1, 10_000));

        lock (_sync)
        {
            _pendingSearch?.Completion.TrySetResult([]);
            _pendingSearch = request;
        }

        _wakeup.Set();

        return request.Completion.Task.WaitAsync(cancellationToken);
    }

    /// <summary>
    /// Checks whether a running Everything instance answers. The probe also loads the
    /// SDK, so <see cref="IsAvailable"/> becomes meaningful after the call.
    /// </summary>
    public Task<bool> ProbeAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return Task.FromResult(false);
        }

        var request = new ProbeRequest();

        lock (_sync)
        {
            _pendingProbe = request;
        }

        _wakeup.Set();

        return request.Completion.Task.WaitAsync(cancellationToken);
    }

    /// <summary>
    /// Runs a search for one page of the result set. Paged requests are never dropped
    /// so that a full enumeration stays consistent.
    /// </summary>
    public Task<IReadOnlyList<EverythingEntry>> PageAsync(string query, int offset, int maxResults, CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return Task.FromResult<IReadOnlyList<EverythingEntry>>([]);
        }

        var request = new PageRequest(query, offset, Math.Clamp(maxResults, 1, 10_000));

        _pages.Enqueue(request);
        _wakeup.Set();

        return request.Completion.Task.WaitAsync(cancellationToken);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _wakeup.Set();

        lock (_sync)
        {
            _pendingSearch?.Completion.TrySetResult([]);
            _pendingSearch = null;
        }

        while (_pages.TryDequeue(out var pending))
        {
            pending.Completion.TrySetResult([]);
        }

        _wakeup.Dispose();
    }

    private void WorkerLoop()
    {
        try
        {
            while (!_disposed)
            {
                _wakeup.WaitOne(IdleWaitMs);

                QueryRequest? search = null;
                PageRequest? page = null;
                ProbeRequest? probe = null;

                lock (_sync)
                {
                    if (_pendingSearch is not null)
                    {
                        search = _pendingSearch;
                        _pendingSearch = null;
                    }

                    if (_pendingProbe is not null)
                    {
                        probe = _pendingProbe;
                        _pendingProbe = null;
                    }
                }

                if (probe is not null)
                {
                    RunProbe(probe);
                }

                if (search is null && !_pages.TryDequeue(out page))
                {
                    continue;
                }

                try
                {
                    var sdk = EnsureSdk();
                    if (sdk is null)
                    {
                        IsEverythingRunning = false;
                        search?.Completion.TrySetResult([]);
                        page?.Completion.TrySetResult([]);
                        continue;
                    }

                    if (search is not null)
                    {
                        var entries = sdk.Search(search.Query, search.MaxResults, 0);
                        IsEverythingRunning = sdk.LastError != EverythingSdk.ErrorIpc;
                        search.Completion.TrySetResult(entries);
                    }
                    else
                    {
                        var entries = sdk.Search(page!.Query, page.MaxResults, page.Offset);
                        IsEverythingRunning = sdk.LastError != EverythingSdk.ErrorIpc;
                        page.Completion.TrySetResult(entries);
                    }
                }
                catch (Exception)
                {
                    search?.Completion.TrySetResult([]);
                    page?.Completion.TrySetResult([]);
                }
            }
        }
        catch (Exception)
        {
            // The worker stops silently; queries simply return no results.
        }
        finally
        {
            _sdk?.Dispose();
            _sdk = null;
        }
    }

    private void RunProbe(ProbeRequest probe)
    {
        try
        {
            var sdk = EnsureSdk();
            var running = false;

            if (sdk is not null)
            {
                // A search that cannot match anything is enough to find out whether
                // the Everything process answers at all.
                sdk.Search(ProbeQuery, 1);
                running = sdk.LastError != EverythingSdk.ErrorIpc;
            }

            IsEverythingRunning = running;
            probe.Completion.TrySetResult(running);
        }
        catch (Exception)
        {
            IsEverythingRunning = false;
            probe.Completion.TrySetResult(false);
        }
    }

    private EverythingSdk? EnsureSdk()
    {
        if (_sdkResolved)
        {
            return _sdk;
        }

        _sdkResolved = true;
        _sdk = EverythingSdk.TryLoad() ?? EverythingSdk.TryLoadEmbedded();
        return _sdk;
    }

    private sealed class QueryRequest(string query, int maxResults)
    {
        public string Query { get; } = query;

        public int MaxResults { get; } = maxResults;

        public TaskCompletionSource<IReadOnlyList<EverythingEntry>> Completion { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class ProbeRequest
    {
        public TaskCompletionSource<bool> Completion { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class PageRequest(string query, int offset, int maxResults)
    {
        public string Query { get; } = query;

        public int Offset { get; } = offset;

        public int MaxResults { get; } = maxResults;

        public TaskCompletionSource<IReadOnlyList<EverythingEntry>> Completion { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}

