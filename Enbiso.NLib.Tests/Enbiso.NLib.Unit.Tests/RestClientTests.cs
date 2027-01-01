using System.Net;
using System.Text;
using Enbiso.NLib.RestClient;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace Enbiso.NLib.Unit.Tests;

public class RestClientTests
{
    private readonly Server _server = new();

    [Fact]
    public async Task Concurrent_calls_share_one_token()
    {
        var client = Client();

        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => client.Get("orders", "/1")));

        Assert.Equal(1, _server.TokensIssued);
        Assert.Equal(20, _server.Accepted);
    }

    [Fact]
    public async Task Concurrent_calls_replace_a_rejected_token_once()
    {
        var client = Client();
        await client.Get("orders", "/1");
        _server.ExpireToken();

        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => client.Post("orders", "/", new { })));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(2, _server.TokensIssued);
    }

    private RestClient.RestClient Client()
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(_server, disposeHandler: false));
        return new RestClient.RestClient(factory, Options.Create(new RestClientOptions
        {
            TokenEndpoint = "http://identity/token",
            ClientId = "id",
            ClientSecret = "secret",
            Scope = "orders",
            Services = new Dictionary<string, string> { ["orders"] = "http://orders" }
        }));
    }

    private class Server : HttpMessageHandler
    {
        private int _tokensIssued;
        private int _accepted;
        private volatile string _valid;

        public int TokensIssued => _tokensIssued;
        public int Accepted => _accepted;
        public void ExpireToken() => _valid = null;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            await Task.Delay(10, token);
            if (request.RequestUri!.Host == "identity")
            {
                _valid = $"token{Interlocked.Increment(ref _tokensIssued)}";
                return Json($$"""{"access_token":"{{_valid}}","token_type":"Bearer","expires_in":60}""");
            }

            if (_valid == null || request.Headers.Authorization?.Parameter != _valid)
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);

            Interlocked.Increment(ref _accepted);
            return Json("{}");
        }

        private static HttpResponseMessage Json(string json) =>
            new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}
