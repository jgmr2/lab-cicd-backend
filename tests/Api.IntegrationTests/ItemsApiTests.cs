using System.Net;
using System.Net.Http.Json;
using Api;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Api.IntegrationTests;

/// <summary>
/// Levanta la API completa en memoria (pipeline HTTP real, DI, routing, metricas)
/// y la prueba por HTTP, sin red ni contenedores.
/// </summary>
public class ItemsApiTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Healthz_returns_healthy()
    {
        var res = await _client.GetAsync("/healthz");
        res.EnsureSuccessStatusCode();
        Assert.Equal("Healthy", await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Readyz_returns_healthy_without_redis()
    {
        var res = await _client.GetAsync("/readyz");
        res.EnsureSuccessStatusCode();
        Assert.Equal("Healthy", await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Version_endpoint_reports_version_and_pod()
    {
        var res = await _client.GetAsync("/api/version");
        var body = await res.Content.ReadFromJsonAsync<Dictionary<string, string>>();
        Assert.False(string.IsNullOrEmpty(body!["version"]));
        Assert.Equal(Environment.MachineName, body["pod"]);
        Assert.Equal(Environment.MachineName, res.Headers.GetValues("X-Served-By").Single());
    }

    [Fact]
    public async Task Item_lifecycle_create_get_toggle_delete()
    {
        var created = await _client.PostAsJsonAsync("/api/items", new { name = "integracion" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var item = await created.Content.ReadFromJsonAsync<Item>();
        Assert.Equal("integracion", item!.Name);
        Assert.Equal($"/api/items/{item.Id}", created.Headers.Location!.ToString());

        var fetched = await _client.GetFromJsonAsync<Item>($"/api/items/{item.Id}");
        Assert.Equal(item, fetched);

        var toggled = await _client.PatchAsync($"/api/items/{item.Id}/toggle", null);
        Assert.True((await toggled.Content.ReadFromJsonAsync<Item>())!.Done);

        var deleted = await _client.DeleteAsync($"/api/items/{item.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        var missing = await _client.GetAsync($"/api/items/{item.Id}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Creating_item_with_blank_name_returns_400()
    {
        var res = await _client.PostAsJsonAsync("/api/items", new { name = " " });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Metrics_endpoint_exposes_http_metrics()
    {
        await _client.GetAsync("/api/items");
        var metrics = await _client.GetStringAsync("/metrics");
        Assert.Contains("http_requests_received_total", metrics);
    }
}
