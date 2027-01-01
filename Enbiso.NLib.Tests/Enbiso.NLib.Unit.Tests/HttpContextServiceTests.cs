using Enbiso.NLib.HttpContextService;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Enbiso.NLib.Unit.Tests;

public class HttpContextServiceTests
{
    [Fact]
    public async Task Returns_null_outside_a_request()
    {
        var accessor = new HttpContextAccessor();
        var service = new HttpContextService.HttpContextService(accessor, new HttpContextFetcher(accessor));

        Assert.Null(service.UserId());
        Assert.Null(await service.Fetch(HttpContextFetchRequest.FromQuery("id")));
        Assert.Null(await service.Fetch(HttpContextFetchRequest.FromRoute("id")));
        Assert.Null(await service.Fetch(HttpContextFetchRequest.FromJsonBody("id")));
    }
}
