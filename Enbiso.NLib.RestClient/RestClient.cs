using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;

namespace Enbiso.NLib.RestClient
{
    public interface IRestClient
    {
        Task<HttpResponseMessage> Post(string service, string path, object payload);
        Task<HttpResponseMessage> Get(string service, string path);
        Task<HttpResponseMessage> Put(string service, string path, object payload);
        Task<HttpResponseMessage> Delete(string service, string path);
        Task<T> Post<T>(string service, string path, object payload);
        Task<T> Get<T>(string service, string path);
        Task<T> Put<T>(string service, string path, object payload);
        Task<T> Delete<T>(string service, string path);
    }
    
    public class RestClient: IRestClient
    {
        private readonly IHttpClientFactory _clientFactory;
        private readonly HttpClient _insecureClient;
        private readonly RestClientOptions _options;
        private readonly SemaphoreSlim _tokenLock = new(1, 1);
        private volatile AuthenticationHeaderValue _authorization;

        public RestClient(IHttpClientFactory clientFactory, IOptions<RestClientOptions> options)
        {
            _options = options.Value;
            _clientFactory = clientFactory;
            if (_options.IgnoreInvalidSSL)
            {
                _insecureClient = new HttpClient(new HttpClientHandler
                {
                    ClientCertificateOptions = ClientCertificateOption.Manual,
                    ServerCertificateCustomValidationCallback = (_, _, _, _) => true
                });
            }
        }

        public Task<HttpResponseMessage> Post(string service, string path, object payload)
            => Send(HttpMethod.Post, service, path, JsonSerializer.Serialize(payload));

        public Task<HttpResponseMessage> Put(string service, string path, object payload)
            => Send(HttpMethod.Put, service, path, JsonSerializer.Serialize(payload));

        public Task<HttpResponseMessage> Get(string service, string path)
            => Send(HttpMethod.Get, service, path);

        public Task<HttpResponseMessage> Delete(string service, string path)
            => Send(HttpMethod.Delete, service, path);

        public async Task<T> Post<T>(string service, string path, object payload) =>
            await ParseResponse<T>(await Post(service, path, payload));

        public async Task<T> Get<T>(string service, string path) => await ParseResponse<T>(await Get(service, path));

        public async Task<T> Put<T>(string service, string path, object payload) =>
            await ParseResponse<T>(await Put(service, path, payload));

        public async Task<T> Delete<T>(string service, string path) =>
            await ParseResponse<T>(await Delete(service, path));

        // a client from the factory is cheap, and a new one per call picks up DNS changes
        private HttpClient Client => _insecureClient ?? _clientFactory.CreateClient();

        private async Task<HttpResponseMessage> Send(HttpMethod method, string service, string path, string json = null)
        {
            if (_options.Services == null || !_options.Services.TryGetValue(service, out var baseUrl))
                throw new Exception($"Service {service} not found");

            var authorization = _authorization ?? await RefreshToken(null);
            var response = await SendOnce(authorization);
            if (response.StatusCode != HttpStatusCode.Unauthorized) return response;

            response.Dispose();
            return await SendOnce(await RefreshToken(authorization));

            Task<HttpResponseMessage> SendOnce(AuthenticationHeaderValue header)
            {
                var request = new HttpRequestMessage(method, $"{baseUrl}{path}");
                request.Headers.Authorization = header;
                if (json != null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
                return Client.SendAsync(request);
            }
        }

        /// <summary>
        /// Get a new token, unless another call already replaced the rejected one
        /// </summary>
        private async Task<AuthenticationHeaderValue> RefreshToken(AuthenticationHeaderValue rejected)
        {
            if (string.IsNullOrEmpty(_options.TokenEndpoint)) return null;

            await _tokenLock.WaitAsync();
            try
            {
                if (_authorization != null && !ReferenceEquals(_authorization, rejected)) return _authorization;

                using var resp = await Client.PostAsync(_options.TokenEndpoint, new FormUrlEncodedContent(
                    new Dictionary<string, string>
                    {
                        {"client_id", _options.ClientId},
                        {"client_secret", _options.ClientSecret},
                        {"grant_type", _options.GrantType},
                        {"scope", _options.Scope},
                    }));

                if (!resp.IsSuccessStatusCode)
                    throw new Exception($"Unable to get a token from the identity service ({(int)resp.StatusCode})");

                var token = JsonSerializer.Deserialize<Token>(await resp.Content.ReadAsStringAsync());
                return _authorization = new AuthenticationHeaderValue(token.TokenType, token.AccessToken);
            }
            finally
            {
                _tokenLock.Release();
            }
        }

        private static async Task<T> ParseResponse<T>(HttpResponseMessage resp)
        {
            var content = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode)
                throw new RestRequestFailedException(resp.StatusCode, content);
            return JsonSerializer.Deserialize<T>(content);
        }
        
        private class Token
        {
            [JsonPropertyName("access_token")]
            public string AccessToken { get; set; }
            [JsonPropertyName("expires_in")]
            public int ExpireIn { get; set; }
            [JsonPropertyName("token_type")]
            public string TokenType { get; set; }
        }
    }
}