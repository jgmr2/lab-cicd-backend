using Api;
using StackExchange.Redis;

namespace Api.IntegrationTests;

/// <summary>
/// Prueba RedisItemStore contra un Redis real. En CI lo levanta un "service container";
/// en local:  docker run -d -p 6379:6379 redis:7-alpine  y  REDIS_TEST_CONNECTION=localhost:6379.
/// Sin la variable, estas pruebas se marcan como omitidas (no como aprobadas).
/// </summary>
public class RedisItemStoreTests : IDisposable
{
    private static readonly string? Connection = Environment.GetEnvironmentVariable("REDIS_TEST_CONNECTION");
    private readonly ConnectionMultiplexer? _mux;

    public RedisItemStoreTests()
    {
        if (string.IsNullOrEmpty(Connection)) return;
        _mux = ConnectionMultiplexer.Connect(Connection + ",allowAdmin=true");
        _mux.GetServers().Single().FlushDatabase();
    }

    public void Dispose() => _mux?.Dispose();

    private RedisItemStore NewStore()
    {
        Skip.If(_mux is null, "REDIS_TEST_CONNECTION no definida");
        return new RedisItemStore(_mux!);
    }

    [SkippableFact]
    public void Two_instances_share_the_same_data()
    {
        // Simula dos replicas del backend detras del balanceador.
        var podA = NewStore();
        var podB = new RedisItemStore(_mux!);

        var created = podA.Add("  compartida ");
        Assert.Equal(new Item(created.Id, "compartida", false), podB.Get(created.Id));

        Assert.True(podB.Toggle(created.Id)!.Done);
        Assert.True(podA.Get(created.Id)!.Done);

        Assert.True(podA.Remove(created.Id));
        Assert.Null(podB.Get(created.Id));
    }

    [SkippableFact]
    public void GetAll_is_ordered_and_ids_are_incremental()
    {
        var store = NewStore();
        var a = store.Add("a"); var b = store.Add("b"); var c = store.Add("c");
        store.Remove(b.Id);

        Assert.Equal(b.Id, a.Id + 1);
        Assert.Equal([a.Id, c.Id], store.GetAll().Select(i => i.Id));
    }

    [SkippableFact]
    public void Unknown_ids_return_nothing_and_blank_names_are_rejected()
    {
        var store = NewStore();
        Assert.Null(store.Get(999));
        Assert.Null(store.Toggle(999));
        Assert.False(store.Remove(999));
        Assert.Throws<ArgumentException>(() => store.Add(" "));
    }
}
