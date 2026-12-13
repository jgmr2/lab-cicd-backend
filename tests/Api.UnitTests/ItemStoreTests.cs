using Api;

namespace Api.UnitTests;

public class ItemStoreTests
{
    [Fact]
    public void Add_assigns_incremental_ids_and_trims_name()
    {
        var store = new ItemStore();

        var a = store.Add("  primero ");
        var b = store.Add("segundo");

        Assert.Equal(1, a.Id);
        Assert.Equal(2, b.Id);
        Assert.Equal("primero", a.Name);
        Assert.False(a.Done);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Add_rejects_blank_names(string? name)
    {
        var store = new ItemStore();
        Assert.Throws<ArgumentException>(() => store.Add(name));
        Assert.Empty(store.GetAll());
    }

    [Fact]
    public void Add_rejects_names_that_are_too_long()
    {
        var store = new ItemStore();
        var tooLong = new string('x', ItemStore.MaxNameLength + 1);
        Assert.Throws<ArgumentException>(() => store.Add(tooLong));
    }

    [Fact]
    public void Toggle_flips_done_flag()
    {
        var store = new ItemStore();
        var item = store.Add("tarea");

        Assert.True(store.Toggle(item.Id)!.Done);
        Assert.False(store.Toggle(item.Id)!.Done);
    }

    [Fact]
    public void Toggle_and_remove_return_nothing_for_unknown_ids()
    {
        var store = new ItemStore();
        Assert.Null(store.Toggle(42));
        Assert.False(store.Remove(42));
    }

    [Fact]
    public void GetAll_returns_items_ordered_by_id()
    {
        var store = new ItemStore();
        store.Add("a"); store.Add("b"); store.Add("c");
        store.Remove(2);

        Assert.Equal([1, 3], store.GetAll().Select(i => i.Id));
    }
}
