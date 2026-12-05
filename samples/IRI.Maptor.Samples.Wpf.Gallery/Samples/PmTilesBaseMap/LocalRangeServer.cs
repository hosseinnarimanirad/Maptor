using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace IRI.Maptor.Samples.Wpf.Gallery.Samples.PmTilesBaseMap;

/// <summary>
/// A web server for one file on <c>http://localhost</c>, for the sample only: it answers range requests the way IIS
/// does for a static file (206 with Content-Range, a strong ETag, 412 when If-Match names an older file), so the
/// map reads the archive exactly as it would from a LAN server. Not for use beyond the sample.
/// </summary>
internal sealed class LocalRangeServer : IDisposable
{
    private readonly HttpListener _listener;
    private readonly object _lock = new();

    private byte[] _file;
    private string _etag;

    private LocalRangeServer(HttpListener listener, string fileName, byte[] file)
    {
        _listener = listener;
        _file = file;
        _etag = NewETag();

        Address = new Uri(listener.Prefixes.Single() + fileName);
    }

    public Uri Address { get; }

    public static LocalRangeServer Start(string path)
    {
        var port = FreePort();

        var listener = new HttpListener();
        listener.Prefixes.Add($"http://localhost:{port}/");
        listener.Start();

        var server = new LocalRangeServer(listener, Path.GetFileName(path), File.ReadAllBytes(path));

        _ = Task.Run(server.ServeAsync);

        return server;
    }

    /// <summary>Puts a new file in place of the old one; requests that name the old one get 412 from now on.</summary>
    public void Replace(byte[] file)
    {
        lock (_lock)
        {
            _file = file;
            _etag = NewETag();
        }
    }

    private async Task ServeAsync()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;

            try
            {
                context = await _listener.GetContextAsync();
            }
            catch (Exception) when (!_listener.IsListening)
            {
                return;
            }
            catch (HttpListenerException)
            {
                return;
            }

            _ = Task.Run(() => Answer(context));
        }
    }

    private void Answer(HttpListenerContext context)
    {
        var response = context.Response;

        try
        {
            byte[] file;
            string etag;

            lock (_lock)
            {
                file = _file;
                etag = _etag;
            }

            response.Headers["ETag"] = etag;
            response.Headers["Accept-Ranges"] = "bytes";

            var ifMatch = context.Request.Headers["If-Match"];

            if (ifMatch is not null && ifMatch != etag)
            {
                response.StatusCode = (int)HttpStatusCode.PreconditionFailed;
                return;
            }

            var range = context.Request.Headers["Range"];

            if (range is null || !range.StartsWith("bytes=", StringComparison.Ordinal))
            {
                response.StatusCode = 200;
                response.ContentLength64 = file.Length;
                response.OutputStream.Write(file, 0, file.Length);
                return;
            }

            var parts = range.Substring(6).Split('-');
            var from = long.Parse(parts[0]);
            var to = parts.Length > 1 && parts[1].Length > 0 ? Math.Min(long.Parse(parts[1]), file.Length - 1) : file.Length - 1;

            if (from >= file.Length || to < from)
            {
                response.StatusCode = 416;
                return;
            }

            response.StatusCode = 206;
            response.Headers["Content-Range"] = $"bytes {from}-{to}/{file.Length}";
            response.ContentLength64 = to - from + 1;
            response.OutputStream.Write(file, (int)from, (int)(to - from + 1));
        }
        catch (Exception)
        {
            // a closed connection or a bad request: nothing to do for a sample server
        }
        finally
        {
            try { response.Close(); } catch { }
        }
    }

    private static string NewETag() => "\"" + Guid.NewGuid().ToString("N") + "\"";

    private static int FreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();

        var port = ((IPEndPoint)probe.LocalEndpoint).Port;

        probe.Stop();

        return port;
    }

    public void Dispose()
    {
        try
        {
            _listener.Stop();
            _listener.Close();
        }
        catch (ObjectDisposedException)
        {
        }
    }
}
