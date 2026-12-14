using System.Collections.Concurrent;

namespace Api;

public record Item(int Id, string Name, bool Done);

public record CreateItem(string? Name);

/// <summary>Almacen de tareas. En el cluster se usa Redis (compartido entre replicas).</summary>
public interface IItemStore
{
    IReadOnlyList<Item> GetAll();
    Item? Get(int id);
    Item Add(string? name);
    Item? Toggle(int id);
    bool Remove(int id);
}

/// <summary>
/// Almacen en memoria, thread-safe. Se usa en pruebas y en local (sin REDIS_CONNECTION).
/// No sirve con varias replicas: cada pod tendria sus propios datos.
/// </summary>
public class ItemStore : IItemStore
{
    public const int MaxNameLength = 100;

    private readonly ConcurrentDictionary<int, Item> _items = new();
    private int _nextId;

    public IReadOnlyList<Item> GetAll() => _items.Values.OrderBy(i => i.Id).ToList();

    public Item? Get(int id) => _items.TryGetValue(id, out var item) ? item : null;

    public Item Add(string? name)
    {
        var clean = Validate(name);
        var item = new Item(Interlocked.Increment(ref _nextId), clean, false);
        _items[item.Id] = item;
        return item;
    }

    public Item? Toggle(int id)
    {
        while (_items.TryGetValue(id, out var current))
        {
            var updated = current with { Done = !current.Done };
            if (_items.TryUpdate(id, updated, current)) return updated;
        }
        return null;
    }

    public bool Remove(int id) => _items.TryRemove(id, out _);

    public static string Validate(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("El nombre es obligatorio.", nameof(name));
        var clean = name.Trim();
        if (clean.Length > MaxNameLength)
            throw new ArgumentException($"El nombre no puede superar {MaxNameLength} caracteres.", nameof(name));
        return clean;
    }
}
