using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Enbiso.NLib.OpenApi.Attributes;
using Enbiso.NLib.OpenApi.Attributes.Actions;
using Enbiso.NLib.OpenApi.Attributes.Inputs;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Enbiso.NLib.OpenApi.Tests;

public class OpenApiTests
{
    [Fact]
    public async Task Document_has_the_api_details_security_and_schema_extensions()
    {
        var document = await GetDocument();

        Assert.Equal("ORDERS", (string)document["info"]!["title"]);
        Assert.Equal("/api/", (string)document["servers"]![0]!["url"]);

        var flow = document["components"]!["securitySchemes"]!["OAuth2"]!["flows"]!["implicit"]!;
        Assert.Equal("https://identity/connect/authorize", (string)flow["authorizationUrl"]);
        var scopes = document["security"]![0]!["OAuth2"]!.AsArray().Select(s => (string)s).Order();
        Assert.Equal(["extra", "orders"], scopes);

        var schema = document["components"]!["schemas"]!["Order"]!;
        Assert.Equal(["create", "delete"], schema["x-action"]!.AsArray().Select(a => (string)a!["type"]).Order());
        var properties = schema["properties"]!;
        Assert.True((bool)properties["id"]!["x-key"]);
        Assert.Equal("email", (string)properties["contact_email"]!["x-input"]);
        Assert.Null(properties["notes"]!["x-input"]);
    }

    private static async Task<JsonNode> GetDocument()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddOpenApi(o =>
        {
            o.Id = "orders";
            o.Version = "v1";
            o.Description = "Orders API";
            o.Authority = "https://identity";
            o.BasePath = "/api/";
            o.ExtraScopes = ["extra"];
        });
        await using var app = builder.Build();
        app.UseOpenApi();
        app.MapPost("/orders", (Order order) => Results.Ok(order));
        await app.StartAsync(TestContext.Current.CancellationToken);

        return JsonNode.Parse(await app.GetTestClient().GetStringAsync("/swagger.json", TestContext.Current.CancellationToken));
    }

    [ExtActionCreate]
    [ExtActionDelete]
    public class Order
    {
        [ExtKey]
        public string Id { get; set; }

        [JsonPropertyName("contact_email")]
        [ExtInputEmail]
        public string Email { get; set; }

        public string Notes { get; set; }
    }
}
