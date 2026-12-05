/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.WebSockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace OsEngine.Entity.WebSocketOsEngine
{
    public class WebSocket
    {
        public WebSocket(string url)
        {
            _client = new ClientWebSocket();

            //_client.Options.KeepAliveInterval = TimeSpan.FromDays(3);
            _url = url;
            ReadyState = WebSocketState.Closed;
        }

        private string _url;

        private ClientWebSocket _client { get; }

        private CancellationTokenSource _cts;

        private readonly object _ctsLocker = new object();

        private Task _receiveTask;

        public WebSocketState ReadyState;

        // public SslConfiguration

        public bool EmitOnPing = false;

        // One-shot gate for async ping send-fault reporting: at most one OnError per connection
        private int _pingFaultReported;

        public TimeSpan KeepAliveInterval
        {
            set { _client.Options.KeepAliveInterval = value; }
        }

        public TimeSpan KeepAliveTimeout
        {
            set { _client.Options.KeepAliveTimeout = value; }
        }

        public void SetProxy(IWebProxy proxy)
        {
            if (proxy != null)
            {
                _client.Options.Proxy = proxy;
            }
        }

        public void SetCertificate(X509Certificate2 certificate)
        {
            _client.Options.ClientCertificates = new X509CertificateCollection { certificate };
            _client.Options.RemoteCertificateValidationCallback = (sender, cert, chain, errors) => true;
        }

        public void SetHeader(string headerName, string headerValue)
        {
            _client.Options.SetRequestHeader(headerName, headerValue);
        }

        public async Task Connect(TimeSpan? timeout = null, HttpClient httpClient = null)
        {
            try
            {
                if (string.IsNullOrEmpty(_url))
                {
                    throw new InvalidOperationException("URL must be set before connecting.");
                }

                CancellationToken token;
                CancellationTokenSource timeoutCts = null;

                lock (_ctsLocker)
                {
                    if (_cts != null)
                    {
                        _cts.Cancel();
                        _cts.Dispose();
                    }

                    if (timeout.HasValue)
                    {
                        timeoutCts = new CancellationTokenSource(timeout.Value);
                        var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(timeoutCts.Token, new CancellationToken());
                        _cts = linkedCts;
                    }
                    else
                    {
                        _cts = new CancellationTokenSource();
                    }
                    token = _cts.Token;
                }

                await _client.ConnectAsync(new Uri(_url), httpClient, token);

                timeoutCts?.Dispose();

                ReadyState = WebSocketState.Open;

                _pingFaultReported = 0;

                if (OnOpen != null)
                {
                    OnOpen(this, EventArgs.Empty);
                }

                if (token.IsCancellationRequested)
                {
                    ReadyState = WebSocketState.Closed;
                    await CloseCancelledClient(_client);

                    return;
                }

                _receiveTask = Task.Run(() => ReceiveLoopAsync(token));

            }
            catch (Exception ex)
            {
                // OnOpen may throw after the socket is established; close it before reporting the error.
                await CloseCancelledClient(_client);

                ErrorEventArgs eventArgs = new ErrorEventArgs();
                eventArgs.Exception = ex;

                if (OnError != null)
                {
                    OnError(this, eventArgs);
                }
            }
        }

        // Own token and unconditional Abort: the connect token is cancelled and the peer may never answer.
        private async Task CloseCancelledClient(ClientWebSocket client)
        {
            try
            {
                if (client.State == System.Net.WebSockets.WebSocketState.Open
                    || client.State == System.Net.WebSockets.WebSocketState.CloseSent
                    || client.State == System.Net.WebSockets.WebSocketState.CloseReceived)
                {
                    using (var closeCts = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
                    {
                        await client.CloseAsync(WebSocketCloseStatus.NormalClosure, "Connect cancelled", closeCts.Token);
                    }
                }
            }
            catch (Exception) { /* Ignore close errors, the close handshake might never complete */ }

            try
            {
                client.Abort();
            }
            catch (Exception) { /* Ignore abort errors, the client might be disposed concurrently */ }
        }

        public void ConnectAsync(TimeSpan? timeout = null, HttpClient httpClient = null)
        {
#pragma warning disable CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
            Connect(timeout, httpClient);
#pragma warning restore CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
        }

        public void CloseAsync()
        {
#pragma warning disable CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
            Close();
#pragma warning restore CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
        }

        private async Task Close()
        {
            try
            {
                lock (_ctsLocker)
                {
                    if (_cts != null)
                    {
                        _cts.Cancel();
                    }
                }

                if (_receiveTask != null)
                {
                    try
                    {
                        // Give receive loop some time to exit gracefully
                        await Task.WhenAny(_receiveTask, Task.Delay(TimeSpan.FromSeconds(5)));
                    }
                    catch { /* ignored */ }
                }

                if (_client.State == System.Net.WebSockets.WebSocketState.Open || _client.State == System.Net.WebSockets.WebSocketState.CloseSent)
                {
                    try
                    {
                        // Timeout for closing operation
                        var closeCts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                        await _client.CloseAsync(WebSocketCloseStatus.NormalClosure, "Client initiated close", closeCts.Token);
                    }
                    catch (Exception) { /* Ignore close errors, client might be disposed already or connection lost */ }
                }

                lock (_ctsLocker)
                {
                    if (_cts != null)
                    {
                        _cts.Dispose();
                        _cts = null;
                    }
                }
            }
            catch
            {
                // ignore
            }

            ReadyState = WebSocketState.Closed;
        }

        public void SendAsync(string message)
        {
#pragma warning disable CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
            Send(message);
#pragma warning restore CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
        }

        public async Task SendSync(string message)
        {
            await Send(message);
        }

        private async Task Send(string message)
        {
            if (_client.State == System.Net.WebSockets.WebSocketState.Open && _cts != null && !_cts.IsCancellationRequested)
            {
                try
                {
                    var messageBuffer = Encoding.UTF8.GetBytes(message);
                    await _client.SendAsync(new ArraySegment<byte>(messageBuffer), WebSocketMessageType.Text, true, _cts.Token);
                }
                catch (Exception ex)
                {
                    ErrorEventArgs eventArgs = new ErrorEventArgs();
                    eventArgs.Exception = ex;

                    if (OnError != null)
                    {
                        OnError(this, eventArgs);
                    }
                }
            }
        }

        public bool Ping()
        {
            try
            {
                if (_client.State == System.Net.WebSockets.WebSocketState.Open
                    && _cts != null
                    && !_cts.IsCancellationRequested)
                {
                    try
                    {
                        string message = "ping";

                        var messageBuffer = Encoding.UTF8.GetBytes(message);
                        Task sendTask = _client.SendAsync(new ArraySegment<byte>(messageBuffer), WebSocketMessageType.Text, true, _cts.Token);
                        sendTask.ContinueWith(ReportPingFailure, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);

                        return true;
                    }
                    catch
                    {
                        return false;
                    }
                }
            }
            catch
            {
                return false;
            }

            return false;
        }

        // Observes the fire-and-forget send started by Ping(). The fault of the returned task has
        // to be read: otherwise the discarded task dies as an unobserved task exception and the
        // keepalive failure stays silent. Teardown races (cancelled token, disposed socket) stay
        // silent, matching the synchronous catch; only transport faults reach OnError, at most
        // once per connection. The whole body is guarded on purpose: a consumer handler throwing
        // here would resurface as a new unobserved exception inside this continuation.
        private void ReportPingFailure(Task task)
        {
            try
            {
                AggregateException fault = task.Exception;
                if (fault == null)
                {
                    return;
                }

                Exception inner = fault.Flatten().InnerException;
                if (inner == null)
                {
                    return;
                }

                // Expected race with Close()/Dispose(): suppress before the raise list below.
                // ObjectDisposedException derives from InvalidOperationException, so this check
                // must stay ahead of the InvalidOperationException raise branch.
                if (inner is OperationCanceledException
                    || inner is ObjectDisposedException)
                {
                    return;
                }

                if (inner is WebSocketException
                    || inner is IOException
                    || inner is InvalidOperationException)
                {
                    if (Interlocked.Exchange(ref _pingFaultReported, 1) != 0)
                    {
                        return;
                    }

                    Action<object, ErrorEventArgs> handler = OnError;
                    if (handler != null)
                    {
                        ErrorEventArgs eventArgs = new ErrorEventArgs();
                        eventArgs.Exception = inner;

                        handler(this, eventArgs);
                    }
                }
            }
            catch
            {
                // A throwing consumer handler is the consumer's error, not ours: rethrowing inside
                // the continuation would only create a new unobserved task exception.
            }
        }

        public void Dispose()
        {
            try
            {
                Close().GetAwaiter().GetResult();
            }
            catch { /* ignored */ }

            try
            {
                _client.Dispose();
            }
            catch { /* ignored */ }
        }

        private async Task ReceiveLoopAsync(CancellationToken token)
        {
            try
            {
                if (token.IsCancellationRequested)
                {
                    return;
                }

                var buffer = new byte[8192 * 2]; // 16KB buffer, adjust as needed

                while (_client.State == System.Net.WebSockets.WebSocketState.Open && !token.IsCancellationRequested)
                {
                    using (var ms = new MemoryStream())
                    {
                        WebSocketReceiveResult result;
                        do
                        {
                            var segment = new ArraySegment<byte>(buffer);
                            result = await _client.ReceiveAsync(segment, token);

                            if (token.IsCancellationRequested) break;

                            ms.Write(segment.Array, segment.Offset, result.Count);
                        }
                        while (!result.EndOfMessage);

                        if (token.IsCancellationRequested) break;

                        ms.Seek(0, SeekOrigin.Begin);
                        byte[] receivedData = ms.ToArray();

                        if (result.MessageType == WebSocketMessageType.Text)
                        {
                            var message = Encoding.UTF8.GetString(receivedData);

                            if (EmitOnPing == true
                                && (message == "ping" || message == "Ping"))
                            {
                                await Send("pong");
                            }
                            else
                            {
                                MessageEventArgs messageValue = new MessageEventArgs();
                                messageValue.Data = message;
                                messageValue.IsText = true;

                                if (OnMessage != null)
                                {
                                    OnMessage(this, messageValue);
                                }
                            }
                        }
                        else if (result.MessageType == WebSocketMessageType.Binary)
                        {
                            MessageEventArgs messageValue = new MessageEventArgs();
                            messageValue.RawData = receivedData;
                            messageValue.IsBinary = true;

                            if (OnMessage != null)
                            {
                                OnMessage(this, messageValue);
                            }
                        }
                        else if (result.MessageType == WebSocketMessageType.Close)
                        {
                            ReadyState = WebSocketState.Closed;
                            // If server initiates close, acknowledge it.
                            if (_client.State == System.Net.WebSockets.WebSocketState.CloseReceived)
                            {
                                await _client.CloseAsync(WebSocketCloseStatus.NormalClosure, "Client acknowledging close", CancellationToken.None);
                            }

                            CloseEventArgs closeEventArgs = new CloseEventArgs();
                            closeEventArgs.Code = result.CloseStatus.ToString();
                            closeEventArgs.Reason = result.CloseStatusDescription;

                            if (OnClose != null)
                            {
                                OnClose(this, closeEventArgs);
                            }

                            return;
                        }
                    }
                }
            }
            catch (WebSocketException ex) when (ex.WebSocketErrorCode == WebSocketError.ConnectionClosedPrematurely
                                                || _client.State != System.Net.WebSockets.WebSocketState.Open)
            {
                ReadyState = WebSocketState.Closed;
                ErrorEventArgs eventArgs = new ErrorEventArgs();
                eventArgs.Exception = ex;

                if (OnError != null)
                {
                    OnError(this, eventArgs);
                }
            }
            catch (OperationCanceledException)
            {
                ReadyState = WebSocketState.Closed;
                // Expected when token is cancelled
            }
            catch (Exception ex)
            {
                ReadyState = WebSocketState.Closed;
                ErrorEventArgs eventArgs = new ErrorEventArgs();
                eventArgs.Exception = ex;

                if (OnError != null)
                {
                    OnError(this, eventArgs);
                }
            }
            finally
            {
                ReadyState = WebSocketState.Closed;
                // Ensure onClose is called if the loop exits for any reason other than explicit dispose
                if (!token.IsCancellationRequested
                    || _client.State != System.Net.WebSockets.WebSocketState.Aborted)
                {
                    CloseEventArgs closeEventArgs = new CloseEventArgs();
                    closeEventArgs.Code = "Finally socket closed";

                    if (OnClose != null)
                    {
                        OnClose(this, closeEventArgs);
                    }
                }
            }
        }

        public event Action<object, EventArgs> OnOpen;

        public event Action<object, CloseEventArgs> OnClose;

        public event Action<object, MessageEventArgs> OnMessage;

        public event Action<object, ErrorEventArgs> OnError;
    }

    public class CloseEventArgs
    {
        public string Code;

        public string Reason;
    }

    public class MessageEventArgs
    {
        public bool IsBinary = false;

        public bool IsText = false;

        public byte[] RawData;

        public string Data;

    }

    public class ErrorEventArgs
    {
        public Exception Exception;
    }

    public enum WebSocketState
    {
        Connecting,
        Open,
        Closing,
        Closed
    }
}
