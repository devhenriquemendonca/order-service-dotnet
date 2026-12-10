using System.Net;
using System.Net.Http.Json;

namespace OrderService.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public class AuthTests(ApiFactory api)
{
    [Fact]
    public async Task Orders_require_a_token()
    {
        var response = await api.CreateClient().GetAsync("/orders");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Wrong_credentials_are_rejected()
    {
        var response = await api.CreateClient().PostAsJsonAsync("/auth/token", new { username = "admin", password = "nope" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_tampered_token_is_rejected()
    {
        var client = await api.CreateClientForAsync("admin");
        var token = client.DefaultRequestHeaders.Authorization!.Parameter!;
        client.DefaultRequestHeaders.Authorization = new("Bearer", token[..^4] + "AAAA");

        var response = await client.GetAsync("/orders");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Health_endpoint_is_public()
    {
        var response = await api.CreateClient().GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}