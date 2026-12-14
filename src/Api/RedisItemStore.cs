using StackExchange.Redis;

namespace Api;

/// <summary>
/// Almacen en Redis: todas las replicas del backend ven los mismos datos,
/// asi el balanceo de carga entre pods es transparente para el usuario.
///   lab:items:seq   contador de ids (INCR)
///   lab:items:name  hash id -> nombre
///   lab:items:done  hash id -> "1" | "0"
/// </summary>
public class RedisItemStore(IConnectionMultiplexer redis) : IItemStore
{
    private static readonly RedisKey Seq = "lab:items:seq";
    private static readonly RedisKey Names = "lab:items:name";
    private static readonly RedisKey Done = "lab:items:done";

    // Toggle atomico: devuelve -1 si no existe, 0/1 con el nuevo estado.
    private const string ToggleScript = """
        if redis.call('HEXISTS', KEYS[1], ARGV[1]) == 0 then return -1 end
        local n = (redis.call('HGET', KEYS[2], ARGV[1]) == '1') and '0' or '1'
        redis.call('HSET', KEYS[2], ARGV[1], n)
        return tonumber(n)
        """;

    private IDatabase Db => redis.GetDatabase();

    public IReadOnlyList<Item> GetAll()
    {
        var names = Db.HashGetAll(Names);
        var done = Db.HashGetAll(Done).ToDictionary(e => (string)e.Name!, e => (string?)e.Value);
        return names
            .Select(e => new Item((int)e.Name, e.Value!, done.GetValueOrDefault((string)e.Name!) == "1"))
            .OrderBy(i => i.Id)
            .ToList();
    }

    public Item? Get(int id)
    {
        var name = Db.HashGet(Names, id);
        return name.IsNull ? null : new Item(id, name!, Db.HashGet(Done, id) == "1");
    }

    public Item Add(string? name)
    {
        var clean = ItemStore.Validate(name);
        var id = (int)Db.StringIncrement(Seq);
        var tx = Db.CreateTransaction();
        _ = tx.HashSetAsync(Names, id, clean);
        _ = tx.HashSetAsync(Done, id, "0");
        tx.Execute();
        return new Item(id, clean, false);
    }

    public Item? Toggle(int id)
    {
        var result = (int)Db.ScriptEvaluate(ToggleScript, [Names, Done], [id]);
        if (result < 0) return null;
        var name = Db.HashGet(Names, id);
        return name.IsNull ? null : new Item(id, name!, result == 1);
    }

    public bool Remove(int id)
    {
        var tx = Db.CreateTransaction();
        var removed = tx.HashDeleteAsync(Names, id);
        _ = tx.HashDeleteAsync(Done, id);
        tx.Execute();
        return removed.Result;
    }
}
