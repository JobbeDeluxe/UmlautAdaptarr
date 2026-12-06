using Microsoft.Extensions.Options;
using System.Net;
using System.Net.Sockets;
using System.Text;
using UmlautAdaptarr.Options;

namespace UmlautAdaptarr.Services
{
    public class HttpProxyService : IHostedService
    {
        private TcpListener _listener;
        private readonly ILogger<HttpProxyService> _logger;
        private readonly IHttpClientFactory _clientFactory;
        private readonly GlobalOptions _options;
        private readonly HashSet<string> _knownHosts = [];
        private readonly object _hostsLock = new();
        private readonly IConfiguration _configuration;
        private static readonly string[] newLineSeparator = ["\r\n"];

        public HttpProxyService(ILogger<HttpProxyService> logger, IHttpClientFactory clientFactory, IConfiguration configuration, IOptions<GlobalOptions> options)
        {
            _options = options.Value;
            _logger = logger;
            _configuration = configuration;
            _clientFactory = clientFactory;
            _knownHosts.Add("prowlarr.servarr.com");
        }

        private async Task HandleRequests(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var clientSocket = await _listener.AcceptSocketAsync();
                _ = Task.Run(() => ProcessRequest(clientSocket), stoppingToken);
            }
        }

        private async Task ProcessRequest(Socket clientSocket)
        {
            using var clientStream = new NetworkStream(clientSocket, ownsSocket: true);
            var buffer = new byte[8192];
            var received = 0;
            var headerEnd = 0;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try
            {
                while (received < buffer.Length)
                {
                    var searchStart = Math.Max(0, received - 3);
                    var count = await clientStream.ReadAsync(buffer.AsMemory(received), timeout.Token);
                    if (count == 0)
                    {
                        return;
                    }

                    received += count;
                    var terminator = buffer.AsSpan(searchStart, received - searchStart).IndexOf("\r\n\r\n"u8);
                    if (terminator >= 0)
                    {
                        headerEnd = searchStart + terminator + 4;
                        break;
                    }
                }

                if (headerEnd == 0)
                {
                    await clientStream.WriteAsync("HTTP/1.1 431 Request Header Fields Too Large\r\nContent-Length: 0\r\n\r\n"u8.ToArray());
                    return;
                }
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException)
            {
                return;
            }

            var header = Encoding.ASCII.GetString(buffer, 0, headerEnd);
            var lineEnd = header.IndexOf("\r\n", StringComparison.Ordinal);
            var requestLine = header[..lineEnd].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (requestLine.Length != 3 || !requestLine[2].StartsWith("HTTP/", StringComparison.Ordinal))
            {
                await WriteBadRequest(clientStream);
                return;
            }
            var headers = ParseHeaders(header);

            if (!string.IsNullOrEmpty(_options.ApiKey))
            {
                if (!headers.TryGetValue("Proxy-Authorization", out var proxyAuthorizationHeader) ||
                    !ValidateApiKey(proxyAuthorizationHeader))
                {
                    var isFirstRequest = !headers.ContainsKey("Proxy-Authorization");
                    if (!isFirstRequest)
                    {
                        _logger.LogWarning("Unauthorized access attempt.");
                    }
                    await clientStream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 407 Proxy Authentication Required\r\nProxy-Authenticate: Basic realm=\"Proxy\"\r\n\r\n"));
                    clientSocket.Close();
                    return;
                }
            }

            var target = requestLine[1];
            if (requestLine[0] == "CONNECT")
            {
                if (!TryParseConnectTarget(target, out var host, out var port))
                {
                    await WriteBadRequest(clientStream);
                    return;
                }
                await HandleHttpsConnect(host, port, clientStream, clientSocket, buffer.AsMemory(headerEnd, received - headerEnd));
            }
            else if (Uri.TryCreate(target, UriKind.Absolute, out var uri) && uri.Scheme is ("http" or "https") && uri.Host.Length > 0)
            {
                await HandleHttp(uri, headers.GetValueOrDefault("User-Agent"), clientStream, clientSocket);
            }
            else
            {
                await WriteBadRequest(clientStream);
            }
        }
        
        private bool ValidateApiKey(string proxyAuthorizationHeader)
        {
            // Expect the header to be in the format: "Basic <base64encodedApiKey>"
            if (proxyAuthorizationHeader.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
            {
                var encodedKey = proxyAuthorizationHeader["Basic ".Length..].Trim();
                var decodedBytes = new byte[encodedKey.Length];
                if (Convert.TryFromBase64String(encodedKey, decodedBytes, out var length))
                {
                    var credentials = Encoding.ASCII.GetString(decodedBytes, 0, length);
                    var separator = credentials.IndexOf(':');
                    return separator >= 0 && credentials[(separator + 1)..] == _options.ApiKey;
                }
            }
            return false;
        }

        private static ValueTask WriteBadRequest(NetworkStream stream) =>
            stream.WriteAsync("HTTP/1.1 400 Bad Request\r\nContent-Length: 0\r\n\r\n"u8.ToArray());

        private async Task HandleHttpsConnect(string host, int port, NetworkStream clientStream, Socket clientSocket,
            ReadOnlyMemory<byte> bufferedTraffic)
        {
            bool knownHost;
            lock (_hostsLock)
            {
                knownHost = _knownHosts.Contains(host);
            }

            // Prowlarr will send grab requests via https which cannot be changed
            if (!knownHost)
            {
                _logger.LogWarning($"IMPORTANT! {Environment.NewLine} Indexer {host} needs to be set to http:// instead of https:// {Environment.NewLine}" +
                    $"UmlautAdaptarr will not work for {host}!");
            }
            using var targetSocket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                await targetSocket.ConnectAsync(host, port);
                await clientStream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 Connection Established\r\n\r\n"));
                using var targetStream = new NetworkStream(targetSocket, ownsSocket: true);
                if (!bufferedTraffic.IsEmpty)
                {
                    await targetStream.WriteAsync(bufferedTraffic);
                }
                await RelayTraffic(clientStream, targetStream);
            }
            catch (Exception ex)
            {
                _logger.LogError($"Failed to connect to target: {ex.Message}");
                clientSocket.Close();
            }
        }

        private async Task HandleHttp(Uri uri, string? userAgent, NetworkStream clientStream, Socket clientSocket)
        {
            try
            {
                // Add to known hosts if not already present
                lock (_hostsLock)
                {
                    if (!_knownHosts.Contains(uri.Host))
                    {
                        _knownHosts.Add(uri.Host);
                    }
                }

                var url = _configuration["Kestrel:Endpoints:Http:Url"];
                var port = new Uri(url).Port;

                var apiKey = string.IsNullOrEmpty(_options.ApiKey) ? "_" : _options.ApiKey;

                var modifiedUri = $"http://localhost:{port}/{apiKey}/{uri.Host}{uri.PathAndQuery}";
                using var client = _clientFactory.CreateClient();
                var httpRequestMessage = new HttpRequestMessage(HttpMethod.Get, modifiedUri);
                if (!string.IsNullOrEmpty(userAgent))
                {
                    httpRequestMessage.Headers.Add("User-Agent", userAgent);
                }
                var result = await client.SendAsync(httpRequestMessage);

                if (result.IsSuccessStatusCode)
                {
                    var responseData = await result.Content.ReadAsByteArrayAsync();
                    await clientStream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {responseData.Length}\r\n\r\n"));
                    await clientStream.WriteAsync(responseData);
                }
                else
                {
                    await clientStream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {(int)result.StatusCode} {result.ReasonPhrase}\r\nContent-Length: 0\r\n\r\n"));
                }
            }
            catch (Exception ex)
            {
                _logger.LogError($"HTTP Proxy error: {ex.Message}");
                await clientStream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 500 Internal Server Error\r\n\r\n"));
            }
            finally
            {
                clientSocket.Close();
            }
        }

        private static Dictionary<string, string> ParseHeaders(string header)
        {
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var lines = header.Split(newLineSeparator, StringSplitOptions.RemoveEmptyEntries);
            foreach (var line in lines.Skip(1)) // Skip the request line
            {
                var colonIndex = line.IndexOf(':');
                if (colonIndex > 0)
                {
                    var key = line[..colonIndex].Trim();
                    var value = line[(colonIndex + 1)..].Trim();
                    headers[key] = value;
                }
            }
            return headers;
        }

        private static bool TryParseConnectTarget(string target, out string host, out int port)
        {
            var separator = target.LastIndexOf(':');
            port = 0;
            host = separator > 0 ? target[..separator] : "";
            return Uri.CheckHostName(host) != UriHostNameType.Unknown &&
                int.TryParse(target.AsSpan(separator + 1), out port) && port is > 0 and <= 65535;
        }

        private async Task RelayTraffic(NetworkStream clientStream, NetworkStream targetStream)
        {
            var clientToTargetTask = RelayStream(clientStream, targetStream);
            var targetToClientTask = RelayStream(targetStream, clientStream);
            await Task.WhenAll(clientToTargetTask, targetToClientTask);
        }

        private static async Task RelayStream(NetworkStream input, NetworkStream output)
        {
            byte[] buffer = new byte[8192];
            int bytesRead;
            while ((bytesRead = await input.ReadAsync(buffer.AsMemory(0, buffer.Length))) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, bytesRead));
                await output.FlushAsync();
            }
        }

        public Task StartAsync(CancellationToken cancellationToken)
        {
            _listener = new TcpListener(IPAddress.Any, _options.ProxyPort);
            _listener.Start();
            Task.Run(() => HandleRequests(cancellationToken), cancellationToken);
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            _listener.Stop();
            return Task.CompletedTask;
        }
    }
}
