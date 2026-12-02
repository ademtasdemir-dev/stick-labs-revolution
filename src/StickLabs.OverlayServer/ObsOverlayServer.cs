using System.Collections.Concurrent;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using StickLabs.Core.Logging;
using StickLabs.Core.Models;

namespace StickLabs.OverlayServer;

/// <summary>
/// Embedded localhost-only (127.0.0.1) HTTP + WebSocket server for OBS Browser Source overlays.
/// Disabled by default for zero background footprint until explicitly enabled by the user.
/// </summary>
public sealed class ObsOverlayServer : IDisposable
{
    private readonly AppLogger _logger;
    private readonly Func<ControllerStateFrame> _frameProvider;
    private readonly ConcurrentDictionary<Guid, WebSocket> _clients = new();
    private HttpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _acceptTask;
    private Task? _broadcastTask;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public ObsOverlayServer(AppLogger logger, Func<ControllerStateFrame> frameProvider, int port = 47890)
    {
        _logger = logger;
        _frameProvider = frameProvider;
        Port = port;
    }

    public int Port { get; }
    public bool IsRunning => _listener?.IsListening == true;
    public string OverlayUrl => $"http://127.0.0.1:{Port}/overlay";

    public bool Start()
    {
        if (IsRunning) return true;
        try
        {
            _listener = new HttpListener();
            _listener.Prefixes.Add($"http://127.0.0.1:{Port}/");
            _listener.Start();
            _cts = new CancellationTokenSource();
            _acceptTask = Task.Run(() => AcceptLoopAsync(_cts.Token));
            _broadcastTask = Task.Run(() => BroadcastLoopAsync(_cts.Token));
            _logger.Info("OverlayServer", $"Lokaler OBS Overlay Server gestartet auf {OverlayUrl}");
            return true;
        }
        catch (Exception ex)
        {
            _logger.Error("OverlayServer", "OBS Overlay Server konnte nicht gestartet werden.", ex);
            Stop();
            return false;
        }
    }

    public void Stop()
    {
        try
        {
            _cts?.Cancel();
            _listener?.Stop();
            _listener?.Close();
            foreach (var kv in _clients)
            {
                try { kv.Value.Abort(); kv.Value.Dispose(); } catch { }
            }
            _clients.Clear();
            _logger.Info("OverlayServer", "Lokaler OBS Overlay Server gestoppt.");
        }
        catch { }
        finally
        {
            _listener = null;
            _cts?.Dispose();
            _cts = null;
        }
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener is not null && _listener.IsListening)
        {
            try
            {
                var ctx = await _listener.GetContextAsync().WaitAsync(ct);
                _ = Task.Run(() => HandleContextAsync(ctx, ct), ct);
            }
            catch (OperationCanceledException) { break; }
            catch (HttpListenerException) { break; }
            catch (Exception ex)
            {
                _logger.Warn("OverlayServer", $"Verbindungsfehler: {ex.Message}");
            }
        }
    }

    private async Task HandleContextAsync(HttpListenerContext ctx, CancellationToken ct)
    {
        string path = ctx.Request.Url?.AbsolutePath ?? "/";

        if (path == "/ws" && ctx.Request.IsWebSocketRequest)
        {
            var wsCtx = await ctx.AcceptWebSocketAsync(null);
            var id = Guid.NewGuid();
            _clients[id] = wsCtx.WebSocket;
            try
            {
                var recvBuf = new byte[256];
                while (wsCtx.WebSocket.State == WebSocketState.Open && !ct.IsCancellationRequested)
                {
                    var res = await wsCtx.WebSocket.ReceiveAsync(recvBuf, ct);
                    if (res.MessageType == WebSocketMessageType.Close) break;
                }
            }
            catch { }
            finally
            {
                _clients.TryRemove(id, out _);
                try { wsCtx.WebSocket.Dispose(); } catch { }
            }
            return;
        }

        if (path == "/health")
        {
            byte[] ok = Encoding.UTF8.GetBytes("{\"status\":\"ok\",\"bind\":\"127.0.0.1\"}");
            ctx.Response.ContentType = "application/json";
            ctx.Response.ContentLength64 = ok.Length;
            await ctx.Response.OutputStream.WriteAsync(ok, ct);
            ctx.Response.Close();
            return;
        }

        byte[] html = Encoding.UTF8.GetBytes(OverlayHtmlTemplate);
        ctx.Response.ContentType = "text/html; charset=utf-8";
        ctx.Response.ContentLength64 = html.Length;
        await ctx.Response.OutputStream.WriteAsync(html, ct);
        ctx.Response.Close();
    }

    private async Task BroadcastLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            if (!_clients.IsEmpty)
            {
                var frame = _frameProvider();
                byte[] payload = JsonSerializer.SerializeToUtf8Bytes(frame, JsonOptions);
                var segment = new ArraySegment<byte>(payload);

                foreach (var kv in _clients)
                {
                    if (kv.Value.State == WebSocketState.Open)
                    {
                        try
                        {
                            await kv.Value.SendAsync(segment, WebSocketMessageType.Text, true, ct);
                        }
                        catch
                        {
                            _clients.TryRemove(kv.Key, out _);
                        }
                    }
                    else
                    {
                        _clients.TryRemove(kv.Key, out _);
                    }
                }
            }
            await Task.Delay(16, ct); // ~60 FPS smooth OBS stream
        }
    }

    public void Dispose() => Stop();

    private const string OverlayHtmlTemplate = """
<!DOCTYPE html>
<html lang="de">
<head>
<meta charset="UTF-8" />
<title>STICK LABS REVOLUTION · OBS Overlay</title>
<style>
  html, body { margin: 0; padding: 0; background: transparent; overflow: hidden; font-family: 'JetBrains Mono', Consolas, monospace; }
  .wrap { width: 420px; height: 240px; display: grid; place-items: center; }
  svg { width: 400px; height: 220px; filter: drop-shadow(0 8px 20px rgba(0,0,0,0.45)); }
</style>
</head>
<body>
<div class="wrap">
  <svg viewBox="0 0 400 220">
    <path d="M92,42 C125,30 275,30 308,42 C345,56 365,126 348,172 C335,204 295,198 273,162 C255,136 145,136 127,162 C105,198 65,204 52,172 C35,126 55,56 92,42 Z"
      fill="rgba(12,14,18,0.88)" stroke="#38BDF8" stroke-width="2" />
    <rect id="lt" x="82" y="18" width="54" height="10" rx="5" fill="rgba(56,189,248,0.18)" stroke="#38BDF8" stroke-width="1.2"/>
    <rect id="rt" x="264" y="18" width="54" height="10" rx="5" fill="rgba(244,63,94,0.18)" stroke="#F43F5E" stroke-width="1.2"/>
    <circle cx="122" cy="96" r="24" fill="rgba(56,189,248,0.12)" stroke="#38BDF8" stroke-width="1.8"/>
    <circle id="ls" cx="122" cy="96" r="8" fill="#38BDF8"/>
    <circle cx="238" cy="122" r="24" fill="rgba(244,63,94,0.12)" stroke="#F43F5E" stroke-width="1.8"/>
    <circle id="rs" cx="238" cy="122" r="8" fill="#F43F5E"/>
    <circle id="btnA" cx="286" cy="108" r="8" fill="rgba(16,185,129,0.22)" stroke="#10B981" stroke-width="1.6"/>
    <circle id="btnB" cx="304" cy="92" r="8" fill="rgba(244,63,94,0.22)" stroke="#F43F5E" stroke-width="1.6"/>
    <circle id="btnX" cx="268" cy="92" r="8" fill="rgba(56,189,248,0.22)" stroke="#38BDF8" stroke-width="1.6"/>
    <circle id="btnY" cx="286" cy="76" r="8" fill="rgba(245,158,11,0.22)" stroke="#F59E0B" stroke-width="1.6"/>
    <rect x="158" y="162" width="84" height="24" rx="6" fill="rgba(18,21,27,0.95)" stroke="rgba(255,255,255,0.16)"/>
    <text id="hz" x="200" y="178" text-anchor="middle" fill="#38BDF8" font-size="11.5" font-weight="600">0 Hz</text>
  </svg>
</div>
<script>
  const ls = document.getElementById('ls');
  const rs = document.getElementById('rs');
  const hz = document.getElementById('hz');
  const lt = document.getElementById('lt');
  const rt = document.getElementById('rt');
  const btnMap = { A: 'btnA', B: 'btnB', X: 'btnX', Y: 'btnY' };
  const btnColor = { A: '#10B981', B: '#F43F5E', X: '#38BDF8', Y: '#F59E0B' };
  function connect() {
    const ws = new WebSocket(`ws://${location.host}/ws`);
    ws.onmessage = (e) => {
      const f = JSON.parse(e.data);
      ls.setAttribute('cx', 122 + f.leftStick.x * 16);
      ls.setAttribute('cy', 96 - f.leftStick.y * 16);
      rs.setAttribute('cx', 238 + f.rightStick.x * 16);
      rs.setAttribute('cy', 122 - f.rightStick.y * 16);
      hz.textContent = `${Math.round(f.livePollingHz)} Hz`;
      lt.setAttribute('fill', `rgba(56,189,248,${0.15 + (f.leftTrigger / 100) * 0.85})`);
      rt.setAttribute('fill', `rgba(244,63,94,${0.15 + (f.rightTrigger / 100) * 0.85})`);
      const active = new Set(f.activeButtons || []);
      for (const [k, id] of Object.entries(btnMap)) {
        document.getElementById(id).setAttribute('fill', active.has(k) ? btnColor[k] : 'rgba(255,255,255,0.08)');
      }
    };
    ws.onclose = () => setTimeout(connect, 1000);
  }
  connect();
</script>
</body>
</html>
""";
}
