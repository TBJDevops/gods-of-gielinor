using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace Pantheon.Client.Net
{
    public struct HttpAnswer
    {
        /// <summary>0 = no answer came.</summary>
        public int Status;
        public string Body;
        public TimeSpan RetryAfter;
        /// <summary>The client was disposed meanwhile.</summary>
        public bool Closed;
    }

    /// <summary>Sends one request. Never throws.</summary>
    public interface IHttp : IDisposable
    {
        Task<HttpAnswer> Send(string method, Uri uri, IReadOnlyDictionary<string, string> headers, string body);
    }

    public static class Http
    {
        public const int TimeoutSeconds = 20;

        public static IHttp Create() =>
#if UNITY_WEBGL && !UNITY_EDITOR
            new BrowserHttp();
#else
            new SystemHttp(null);
#endif
    }

    public sealed class SystemHttp : IHttp
    {
        private readonly HttpClient _http;

        /// <param name="handler">Replaces the network in tests; or null.</param>
        public SystemHttp(HttpMessageHandler handler)
        {
            _http = handler != null ? new HttpClient(handler) : new HttpClient();
            _http.Timeout = TimeSpan.FromSeconds(Http.TimeoutSeconds);
        }

        public async Task<HttpAnswer> Send(string method, Uri uri, IReadOnlyDictionary<string, string> headers, string body)
        {
            try
            {
                using (var request = new HttpRequestMessage(new HttpMethod(method), uri))
                {
                    foreach (var h in headers) request.Headers.TryAddWithoutValidation(h.Key, h.Value);
                    if (body != null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                    using (var response = await _http.SendAsync(request).ConfigureAwait(false))
                        return new HttpAnswer
                        {
                            Status = (int)response.StatusCode, Body = await response.Content.ReadAsStringAsync().ConfigureAwait(false),
                            RetryAfter = response.Headers.RetryAfter?.Delta ?? TimeSpan.Zero,
                        };
                }
            }
            catch (HttpRequestException) { }
            catch (OperationCanceledException) { } // the timeout
            catch (IOException) { }
            catch (ObjectDisposedException) { return new HttpAnswer { Closed = true }; }
            return new HttpAnswer();
        }

        public void Dispose() => _http.Dispose();
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    public sealed class BrowserHttp : IHttp
    {
        private bool _closed;

        public async Task<HttpAnswer> Send(string method, Uri uri, IReadOnlyDictionary<string, string> headers, string body)
        {
            using (var request = new UnityEngine.Networking.UnityWebRequest(uri, method) { timeout = Http.TimeoutSeconds })
            {
                request.downloadHandler = new UnityEngine.Networking.DownloadHandlerBuffer();
                if (body != null) request.uploadHandler = new UnityEngine.Networking.UploadHandlerRaw(Encoding.UTF8.GetBytes(body)) { contentType = "application/json" };
                foreach (var h in headers) request.SetRequestHeader(h.Key, h.Value);
                var sending = request.SendWebRequest();
                while (!sending.isDone) await UnityEngine.Awaitable.NextFrameAsync();
                if (_closed) return new HttpAnswer { Closed = true };
                int.TryParse(request.GetResponseHeader("retry-after"), out int after);
                return new HttpAnswer { Status = (int)request.responseCode, Body = request.downloadHandler.text ?? "", RetryAfter = TimeSpan.FromSeconds(after) };
            }
        }

        public void Dispose() => _closed = true;
    }
#endif
}
