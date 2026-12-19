using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Break-it pass 5: attacks on the pass-4 fixes of UpdateAsync / UpdateRangeAsync. A failing test is a defect;
/// tests named Control_ pin the behaviour the attack is compared with.
/// </summary>
public sealed class BreakItP5QueryP4FixesAttackTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<P5Context> _options;

    public BreakItP5QueryP4FixesAttackTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<P5Context>().UseSqlite(_connection).Options;

        using P5Context seed = new(_options);
        seed.Database.EnsureCreated();

        seed.AddRange(new Status { Id = 0, Name = "New" }, new Status { Id = 1, Name = "Open" }, new Status { Id = 2, Name = "Closed" });
        seed.Add(new Ticket { Id = 1, Title = "T", StatusId = 1 });

        seed.Add(new Category { Id = 1, Name = "Root" });
        seed.Add(new Category { Id = 2, Name = "Other" });
        seed.Add(new Category { Id = 3, Name = "Leaf", ParentId = 1 });

        seed.AddRange(
            new Warehouse { Region = 0, Code = "A", Name = "0-A" },
            new Warehouse { Region = 0, Code = "B", Name = "0-B" },
            new Warehouse { Region = 1, Code = "A", Name = "1-A" },
            new Warehouse { Region = 1, Code = "B", Name = "1-B" });
        seed.Add(new Shelf { Id = 1, Label = "zero", WarehouseRegion = 0, WarehouseCode = "A" });
        seed.Add(new Shelf { Id = 2, Label = "one", WarehouseRegion = 1, WarehouseCode = "A" });

        Country jordan = new() { Id = 7, Name = "Jordan" };
        Country egypt = new() { Id = 8, Name = "Egypt" };
        Product pen = new() { Id = 1, Name = "Pen" };
        Product ink = new() { Id = 2, Name = "Ink" };
        seed.AddRange(jordan, egypt, pen, ink);
        seed.Add(new Order
        {
            Id = 1, Title = "First",
            Address = new Address { City = "Amman", Country = jordan },
            Lines = [new Line { Id = 1, Quantity = 1, Product = pen }]
        });
        seed.Add(new Order { Id = 2, Title = "Second" });

        Label red = new() { Id = 1, Name = "red" };
        Label blue = new() { Id = 2, Name = "blue" };
        seed.Add(new Post { Id = 1, Title = "Hello", Labels = [red, blue] });

        seed.Add(new Store { Id = 1, Name = "Main", Tags = [new Tag { Id = 1, Text = "red" }] });
        seed.Add(new Store { Id = 2, Name = "Other", Tags = [new Tag { Id = 7, Text = "theirs" }] });

        seed.AddRange(new Team { Id = 1, Name = "Red" }, new Team { Id = 2, Name = "Blue" }, new Team { Id = 3, Name = "Green" });
        seed.Add(new Member { Id = 1, Name = "Mo", TeamId = 1 });

        seed.Add(new Shop
        {
            Id = 1, Name = "Closed shop", IsDeleted = true,
            Place = new Place { Street = "Main St" },
            Contact = new Contact { Phone = "555" }
        });

        seed.Add(new Doc
        {
            Id = 1, Title = "Doc",
            Meta = new Meta { Note = "n", Shipping = new Shipping { Carrier = "DHL" }, Items = [new MetaItem { Name = "a" }, new MetaItem { Name = "b" }] }
        });

        seed.Add(new Invoice { Id = 1, Title = "I", Total = new Money { Amount = 10, Currency = "USD" }, TeamId = 1 });
        seed.Add(new Parcel { Id = 1, Title = "P", Destination = new Destination { City = "Amman", Country = jordan } });
        seed.AddRange(new Room { Code = "A", Name = "Room A" }, new Room { Code = "B", Name = "Room B" });
        seed.Add(new Seat { Id = 1, Label = "1", RoomCode = "A" });

        seed.SaveChanges();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _connection.Dispose();

    private sealed class Repository<T>(DbContext context) : RepositoryBase<T>(context)
        where T : class;

    private async Task<long?> ScalarAsync(string sql)
    {
        await using SqliteCommand command = _connection.CreateCommand();
        command.CommandText = sql;
        object? value = await command.ExecuteScalarAsync(Ct);
        return value is null or DBNull ? null : Convert.ToInt64(value);
    }

    private async Task<string?> TextAsync(string sql)
    {
        await using SqliteCommand command = _connection.CreateCommand();
        command.CommandText = sql;
        object? value = await command.ExecuteScalarAsync(Ct);
        return value is null or DBNull ? null : Convert.ToString(value);
    }

    // ------------------------------------------------------------------------------------------------------
    // 1. A foreign key the caller set to its default value, which is a real value, over a stale navigation.
    // ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task UpdateAsync_Should_Save_A_Foreign_Key_Changed_To_Zero_Over_A_Stale_Navigation()
    {
        Ticket ticket;
        await using (P5Context read = new(_options))
            ticket = await read.Tickets.AsNoTracking().Include(t => t.Status).SingleAsync(Ct);

        ticket.Status.ShouldNotBeNull().Id.ShouldBe(1);
        ticket.StatusId = 0;

        await using (P5Context write = new(_options))
            await new Repository<Ticket>(write).UpdateAsync(ticket, Ct);

        (await ScalarAsync("select StatusId from Tickets where Id = 1")).ShouldBe(0);
    }

    // Control: the same change to a non-default key is saved.
    [Fact]
    public async Task Control_UpdateAsync_Saves_A_Foreign_Key_Changed_To_Two_Over_A_Stale_Navigation()
    {
        Ticket ticket;
        await using (P5Context read = new(_options))
            ticket = await read.Tickets.AsNoTracking().Include(t => t.Status).SingleAsync(Ct);

        ticket.StatusId = 2;

        await using (P5Context write = new(_options))
            await new Repository<Ticket>(write).UpdateAsync(ticket, Ct);

        (await ScalarAsync("select StatusId from Tickets where Id = 1")).ShouldBe(2);
    }

    [Fact]
    public async Task UpdateAsync_Should_Save_An_Optional_Foreign_Key_Cleared_Over_A_Stale_Navigation()
    {
        Category leaf;
        await using (P5Context read = new(_options))
            leaf = await read.Categories.AsNoTracking().Include(c => c.Parent).SingleAsync(c => c.Id == 3, Ct);

        leaf.Parent.ShouldNotBeNull();
        leaf.ParentId = null;

        await using (P5Context write = new(_options))
            await new Repository<Category>(write).UpdateAsync(leaf, Ct);

        (await ScalarAsync("select ParentId from Categories where Id = 3")).ShouldBeNull();
    }

    [Fact]
    public async Task UpdateRangeAsync_Should_Save_An_Optional_Foreign_Key_Cleared_When_The_Parent_Is_In_The_Same_Range()
    {
        Category root;
        await using (P5Context read = new(_options))
            root = await read.Categories.AsNoTracking().Include(c => c.Children).SingleAsync(c => c.Id == 1, Ct);

        Category leaf = root.Children.Single();
        root.Name = "Root renamed";
        leaf.ParentId = null;

        await using (P5Context write = new(_options))
            await new Repository<Category>(write).UpdateRangeAsync([root, leaf], Ct);

        (await ScalarAsync("select ParentId from Categories where Id = 3")).ShouldBeNull();
    }

    [Fact]
    public async Task UpdateAsync_Should_Save_A_Composite_Foreign_Key_With_A_Zero_Part_Changed_Over_A_Stale_Navigation()
    {
        Shelf shelf;
        await using (P5Context read = new(_options))
            shelf = await read.Shelves.AsNoTracking().Include(s => s.Warehouse).SingleAsync(s => s.Id == 1, Ct);

        shelf.Warehouse.ShouldNotBeNull().Code.ShouldBe("A");
        shelf.WarehouseCode = "B";

        await using (P5Context write = new(_options))
            await new Repository<Shelf>(write).UpdateAsync(shelf, Ct);

        (await TextAsync("select WarehouseRegion || '-' || WarehouseCode from Shelves where Id = 1")).ShouldBe("0-B");
    }

    [Fact]
    public async Task UpdateAsync_Should_Save_A_Composite_Foreign_Key_Part_Changed_To_Zero_Over_A_Stale_Navigation()
    {
        Shelf shelf;
        await using (P5Context read = new(_options))
            shelf = await read.Shelves.AsNoTracking().Include(s => s.Warehouse).SingleAsync(s => s.Id == 2, Ct);

        shelf.WarehouseRegion = 0;

        await using (P5Context write = new(_options))
            await new Repository<Shelf>(write).UpdateAsync(shelf, Ct);

        (await TextAsync("select WarehouseRegion || '-' || WarehouseCode from Shelves where Id = 2")).ShouldBe("0-A");
    }

    // Control: with no zero part the same change is saved.
    [Fact]
    public async Task Control_UpdateAsync_Saves_A_Composite_Foreign_Key_Without_A_Zero_Part()
    {
        Shelf shelf;
        await using (P5Context read = new(_options))
            shelf = await read.Shelves.AsNoTracking().Include(s => s.Warehouse).SingleAsync(s => s.Id == 2, Ct);

        shelf.WarehouseCode = "B";

        await using (P5Context write = new(_options))
            await new Repository<Shelf>(write).UpdateAsync(shelf, Ct);

        (await TextAsync("select WarehouseRegion || '-' || WarehouseCode from Shelves where Id = 2")).ShouldBe("1-B");
    }

    // The documented refusal: key and navigation changed to different rows. With a zero part nothing is refused.
    [Fact]
    public async Task UpdateAsync_Should_Refuse_A_Composite_Key_With_A_Zero_Part_And_A_Navigation_Changed_To_Different_Rows()
    {
        Shelf shelf;
        await using (P5Context read = new(_options))
            shelf = await read.Shelves.AsNoTracking().Include(s => s.Warehouse).SingleAsync(s => s.Id == 1, Ct);

        shelf.WarehouseCode = "B";                                                // (0, B)
        shelf.Warehouse = new Warehouse { Region = 1, Code = "A", Name = "1-A" }; // (1, A)

        await using P5Context write = new(_options);
        await Should.ThrowAsync<InvalidOperationException>(() => new Repository<Shelf>(write).UpdateAsync(shelf, Ct));
    }

    // ------------------------------------------------------------------------------------------------------
    // 2. An owned entity as the dependent of a reference.
    // ------------------------------------------------------------------------------------------------------

    private async Task<Order> LoadOrderAsync(int id)
    {
        await using P5Context read = new(_options);
        return await read.Orders.AsNoTracking()
            .Include(o => o.Address!.Country)
            .Include(o => o.Lines).ThenInclude(l => l.Product)
            .SingleAsync(o => o.Id == id, Ct);
    }

    // Control: the key of an owned entity changed over a stale navigation, nothing else tracked.
    [Fact]
    public async Task Control_UpdateAsync_Saves_A_Changed_Foreign_Key_Of_An_Owned_Entity_Over_A_Stale_Navigation()
    {
        Order order = await LoadOrderAsync(1);
        order.Address.ShouldNotBeNull().CountryId = 8;

        await using (P5Context write = new(_options))
            await new Repository<Order>(write).UpdateAsync(order, Ct);

        (await ScalarAsync("select Address_CountryId from Orders where Id = 1")).ShouldBe(8);
    }

    [Fact]
    public async Task UpdateAsync_Should_Keep_A_Changed_Foreign_Key_Of_An_Owned_Entity_When_The_Stale_Principal_Was_Updated_First()
    {
        Order order = await LoadOrderAsync(1);
        Country jordan = order.Address.ShouldNotBeNull().Country.ShouldNotBeNull();
        jordan.Name = "Hashemite Kingdom of Jordan";
        order.Address.CountryId = 8;

        await using (P5Context write = new(_options))
        {
            await new Repository<Country>(write).UpdateAsync(jordan, Ct);
            await new Repository<Order>(write).UpdateAsync(order, Ct);
        }

        (await ScalarAsync("select Address_CountryId from Orders where Id = 1")).ShouldBe(8);
    }

    [Fact]
    public async Task UpdateAsync_Should_Save_A_Value_Of_An_Owned_Entity_Changed_Together_With_Its_Reference()
    {
        Order order = await LoadOrderAsync(1);
        order.Address.ShouldNotBeNull().City = "Cairo";
        order.Address.Country = new Country { Id = 8, Name = "Egypt" };

        await using (P5Context write = new(_options))
            await new Repository<Order>(write).UpdateAsync(order, Ct);

        (await TextAsync("select Address_City || '/' || Address_CountryId from Orders where Id = 1")).ShouldBe("Cairo/8");
    }

    // Control: either change alone is saved.
    [Fact]
    public async Task Control_UpdateAsync_Saves_A_Value_Or_A_Reference_Of_An_Owned_Entity_Changed_Alone()
    {
        Order order = await LoadOrderAsync(1);
        order.Address.ShouldNotBeNull().City = "Zarqa";

        await using (P5Context write = new(_options))
            await new Repository<Order>(write).UpdateAsync(order, Ct);

        (await TextAsync("select Address_City || '/' || Address_CountryId from Orders where Id = 1")).ShouldBe("Zarqa/7");

        order = await LoadOrderAsync(1);
        order.Address.ShouldNotBeNull().Country = new Country { Id = 8, Name = "Egypt" };

        await using (P5Context write = new(_options))
            await new Repository<Order>(write).UpdateAsync(order, Ct);

        (await TextAsync("select Address_City || '/' || Address_CountryId from Orders where Id = 1")).ShouldBe("Zarqa/8");
    }

    [Fact]
    public async Task UpdateAsync_Should_Save_An_Owned_Reference_Set_With_Its_Navigation_Where_None_Was_Stored()
    {
        Order order = await LoadOrderAsync(2);
        order.Address.ShouldBeNull();
        order.Address = new Address { City = "Cairo", Country = new Country { Id = 8, Name = "Egypt" } };

        await using (P5Context write = new(_options))
            await new Repository<Order>(write).UpdateAsync(order, Ct);

        (await TextAsync("select Address_City || '/' || Address_CountryId from Orders where Id = 2")).ShouldBe("Cairo/8");
    }

    [Fact]
    public async Task UpdateAsync_Should_Save_A_Value_Of_An_Owned_Item_Read_With_Its_Principal()
    {
        Order order = await LoadOrderAsync(1);
        Line line = order.Lines.Single();
        line.Product.ShouldNotBeNull().Id.ShouldBe(1);
        line.Quantity = 5;

        await using (P5Context write = new(_options))
            await new Repository<Order>(write).UpdateAsync(order, Ct);

        (await TextAsync("select Quantity || '/' || ProductId from OrderLines where Id = 1")).ShouldBe("5/1");
    }

    // Control: the same item read without its principal.
    [Fact]
    public async Task Control_UpdateAsync_Saves_A_Value_Of_An_Owned_Item_Read_Without_Its_Principal()
    {
        Order order;
        await using (P5Context read = new(_options))
            order = await read.Orders.AsNoTracking().SingleAsync(o => o.Id == 1, Ct);

        Line line = order.Lines.Single();
        line.Product.ShouldBeNull();
        line.Quantity = 5;

        await using (P5Context write = new(_options))
            await new Repository<Order>(write).UpdateAsync(order, Ct);

        (await TextAsync("select Quantity || '/' || ProductId from OrderLines where Id = 1")).ShouldBe("5/1");
    }

    [Fact]
    public async Task UpdateAsync_Should_Insert_A_New_Owned_Item_That_Points_To_A_Principal()
    {
        Order order = await LoadOrderAsync(1);
        order.Lines.Add(new Line { Id = 2, Quantity = 3, Product = new Product { Id = 2, Name = "Ink" } });

        await using (P5Context write = new(_options))
            await new Repository<Order>(write).UpdateAsync(order, Ct);

        (await TextAsync("select Quantity || '/' || ProductId from OrderLines where Id = 2")).ShouldBe("3/2");
    }

    // Control: a new owned item without a navigation is inserted.
    [Fact]
    public async Task Control_UpdateAsync_Inserts_A_New_Owned_Item_Without_A_Principal()
    {
        Order order = await LoadOrderAsync(1);
        order.Lines.Add(new Line { Id = 2, Quantity = 3 });

        await using (P5Context write = new(_options))
            await new Repository<Order>(write).UpdateAsync(order, Ct);

        (await ScalarAsync("select Quantity from OrderLines where Id = 2")).ShouldBe(3);
    }

    // ------------------------------------------------------------------------------------------------------
    // 3. Many-to-many: the other side is tracked on the same context.
    // ------------------------------------------------------------------------------------------------------

    private async Task<Post> LoadPostAsync()
    {
        await using P5Context read = new(_options);
        return await read.Posts.AsNoTracking().Include(p => p.Labels).SingleAsync(Ct);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UpdateAsync_Should_Accept_Both_Sides_Of_A_Many_To_Many_On_The_Same_Context(bool labelFirst)
    {
        Post post = await LoadPostAsync();
        Label label = post.Labels.Single(l => l.Id == 1);
        post.Title = "Hello again";
        label.Name = "crimson";

        await using (P5Context write = new(_options))
        {
            if (labelFirst)
            {
                await new Repository<Label>(write).UpdateAsync(label, Ct);
                await new Repository<Post>(write).UpdateAsync(post, Ct);
            }
            else
            {
                await new Repository<Post>(write).UpdateAsync(post, Ct);
                await new Repository<Label>(write).UpdateAsync(label, Ct);
            }
        }

        (await TextAsync("select Title from Posts where Id = 1")).ShouldBe("Hello again");
        (await TextAsync("select Name from Labels where Id = 1")).ShouldBe("crimson");
        (await ScalarAsync("select count(*) from LabelPost")).ShouldBe(2);
    }

    // Control: either side alone.
    [Fact]
    public async Task Control_UpdateAsync_Accepts_One_Side_Of_A_Many_To_Many()
    {
        Post post = await LoadPostAsync();
        post.Title = "Hello again";

        await using (P5Context write = new(_options))
            await new Repository<Post>(write).UpdateAsync(post, Ct);

        (await TextAsync("select Title from Posts where Id = 1")).ShouldBe("Hello again");
        (await ScalarAsync("select count(*) from LabelPost")).ShouldBe(2);
    }

    // ------------------------------------------------------------------------------------------------------
    // 4. What an update that throws leaves behind.
    // ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task UpdateAsync_That_Threw_On_An_Owned_Item_Of_A_Tracked_Owner_Should_Not_Be_Saved_By_The_Next_Operation()
    {
        Store store;
        await using (P5Context read = new(_options))
            store = await read.Stores.AsNoTracking().SingleAsync(s => s.Id == 1, Ct);

        store.Name = "Rejected";
        store.Tags.Add(new Tag { Id = 7, Text = "mine" });

        await using (P5Context scoped = new(_options))
        {
            // The scoped context has read the other store through the repository, which tracks it.
            (await new Repository<Store>(scoped).GetByIdAsync(2, Ct)).ShouldNotBeNull();

            Exception? thrown = await Record.ExceptionAsync(() => new Repository<Store>(scoped).UpdateAsync(store, Ct));
            thrown.ShouldNotBeNull();

            await new Repository<Team>(scoped).AddAsync(new Team { Id = 9, Name = "Unrelated" }, Ct);
        }

        (await TextAsync("select Name from Stores where Id = 1")).ShouldBe("Main");
        (await TextAsync("select Text from StoreTags where Id = 7")).ShouldBe("theirs");
    }

    [Fact]
    public async Task UpdateAsync_That_Threw_On_A_Duplicate_Owned_Item_Should_Not_Be_Saved_By_The_Next_Operation()
    {
        Store store;
        await using (P5Context read = new(_options))
            store = await read.Stores.AsNoTracking().SingleAsync(s => s.Id == 1, Ct);

        store.Name = "Rejected";
        store.Tags.Add(new Tag { Id = 5, Text = "a" });
        store.Tags.Add(new Tag { Id = 5, Text = "b" });

        await using (P5Context scoped = new(_options))
        {
            Exception? thrown = await Record.ExceptionAsync(() => new Repository<Store>(scoped).UpdateAsync(store, Ct));
            thrown.ShouldNotBeNull();

            await new Repository<Team>(scoped).AddAsync(new Team { Id = 9, Name = "Unrelated" }, Ct);
        }

        (await TextAsync("select Name from Stores where Id = 1")).ShouldBe("Main");
    }

    // ------------------------------------------------------------------------------------------------------
    // 5. A cleared owned reference of an owner hidden by a global query filter.
    // ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task UpdateAsync_Should_Remove_A_Cleared_Owned_Reference_Of_An_Entity_Hidden_By_A_Query_Filter()
    {
        Shop shop;
        await using (P5Context read = new(_options))
            shop = await read.Shops.IgnoreQueryFilters().AsNoTracking().SingleAsync(Ct);

        shop.Place.ShouldNotBeNull();
        shop.Contact.ShouldNotBeNull();
        shop.IsDeleted = false;
        shop.Place = null;
        shop.Contact = null;

        await using (P5Context write = new(_options))
            await new Repository<Shop>(write).UpdateAsync(shop, Ct);

        (await ScalarAsync("select IsDeleted from Shops where Id = 1")).ShouldBe(0);
        string state = $"street={await TextAsync("select Place_Street from Shops where Id = 1")} contacts={await ScalarAsync("select count(*) from ShopContacts")}";
        state.ShouldBe("street= contacts=0");
    }

    // Control: the same update of a visible owner.
    [Fact]
    public async Task Control_UpdateAsync_Removes_A_Cleared_Owned_Reference_Of_A_Visible_Entity()
    {
        await using (SqliteCommand command = _connection.CreateCommand())
        {
            command.CommandText = "update Shops set IsDeleted = 0";
            await command.ExecuteNonQueryAsync(Ct);
        }

        Shop shop;
        await using (P5Context read = new(_options))
            shop = await read.Shops.AsNoTracking().SingleAsync(Ct);

        shop.Place = null;
        shop.Contact = null;

        await using (P5Context write = new(_options))
            await new Repository<Shop>(write).UpdateAsync(shop, Ct);

        string state = $"street={await TextAsync("select Place_Street from Shops where Id = 1")} contacts={await ScalarAsync("select count(*) from ShopContacts")}";
        state.ShouldBe("street= contacts=0");
    }

    [Fact]
    public async Task UpdateAsync_Should_Save_Owned_Values_Of_An_Entity_Hidden_By_A_Query_Filter()
    {
        Shop shop;
        await using (P5Context read = new(_options))
            shop = await read.Shops.IgnoreQueryFilters().AsNoTracking().SingleAsync(Ct);

        shop.Place.ShouldNotBeNull().Street = "Side St";
        shop.Contact.ShouldNotBeNull().Phone = "777";

        await using (P5Context write = new(_options))
            await new Repository<Shop>(write).UpdateAsync(shop, Ct);

        string state = $"street={await TextAsync("select Place_Street from Shops where Id = 1")} phone={await TextAsync("select Phone from ShopContacts")}";
        state.ShouldBe("street=Side St phone=777");
    }

    // ------------------------------------------------------------------------------------------------------
    // 6. JSON: a nested reference cleared, and a cleared parent with nested values.
    // ------------------------------------------------------------------------------------------------------

    private async Task<Doc> LoadDocAsync()
    {
        await using P5Context read = new(_options);
        return await read.Docs.AsNoTracking().SingleAsync(Ct);
    }

    [Fact]
    public async Task UpdateAsync_Should_Save_A_Nested_Json_Reference_Cleared_On_A_Detached_Entity()
    {
        Doc doc = await LoadDocAsync();
        doc.Meta.ShouldNotBeNull().Shipping.ShouldNotBeNull();
        doc.Meta.Shipping = null;

        await using (P5Context write = new(_options))
            await new Repository<Doc>(write).UpdateAsync(doc, Ct);

        Doc saved = await LoadDocAsync();
        saved.Meta.ShouldNotBeNull().Shipping.ShouldBeNull();
        saved.Meta.Note.ShouldBe("n");
        saved.Meta.Items.Select(i => i.Name).ShouldBe(["a", "b"]);
    }

    [Fact]
    public async Task UpdateAsync_Should_Clear_A_Json_Reference_With_Nested_Values()
    {
        Doc doc = await LoadDocAsync();
        doc.Meta = null;

        await using (P5Context write = new(_options))
            await new Repository<Doc>(write).UpdateAsync(doc, Ct);

        (await LoadDocAsync()).Meta.ShouldBeNull();
    }

    [Fact]
    public async Task UpdateAsync_Should_Save_Json_Items_Changed_On_A_Detached_Entity()
    {
        Doc doc = await LoadDocAsync();
        doc.Title = "Renamed";
        doc.Meta.ShouldNotBeNull().Items.RemoveAt(0);
        doc.Meta.Items.Add(new MetaItem { Name = "c" });

        await using (P5Context write = new(_options))
            await new Repository<Doc>(write).UpdateAsync(doc, Ct);

        Doc saved = await LoadDocAsync();
        saved.Title.ShouldBe("Renamed");
        saved.Meta.ShouldNotBeNull().Items.Select(i => i.Name).ShouldBe(["b", "c"]);
        saved.Meta.Shipping.ShouldNotBeNull().Carrier.ShouldBe("DHL");
    }

    // ------------------------------------------------------------------------------------------------------
    // 7. A reference moved through its navigation while the old principal, which still lists the entity, is
    //    updated on the same context.
    // ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task UpdateAsync_Should_Save_A_Moved_Reference_When_The_Old_Principal_Was_Updated_First()
    {
        Team red;
        await using (P5Context read = new(_options))
            red = await read.Teams.AsNoTracking().Include(t => t.Members).SingleAsync(t => t.Id == 1, Ct);

        Member member = red.Members.Single();
        red.Name = "Crimson";
        member.Team = new Team { Id = 2, Name = "Blue" };

        await using (P5Context write = new(_options))
        {
            await new Repository<Team>(write).UpdateAsync(red, Ct);
            await new Repository<Member>(write).UpdateAsync(member, Ct);
        }

        (await ScalarAsync("select TeamId from Members where Id = 1")).ShouldBe(2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UpdateRangeAsync_Should_Save_A_Moved_Reference_When_The_Old_Principal_Is_In_The_Same_Range(bool parentFirst)
    {
        Category root;
        await using (P5Context read = new(_options))
            root = await read.Categories.AsNoTracking().Include(c => c.Children).SingleAsync(c => c.Id == 1, Ct);

        Category leaf = root.Children.Single();
        root.Name = "Root renamed";
        leaf.Parent = new Category { Id = 2, Name = "Other" };

        await using (P5Context write = new(_options))
            await new Repository<Category>(write).UpdateRangeAsync(parentFirst ? [root, leaf] : [leaf, root], Ct);

        (await ScalarAsync("select ParentId from Categories where Id = 3")).ShouldBe(2);
    }

    // Control: the moved reference on its own.
    [Fact]
    public async Task Control_UpdateAsync_Saves_A_Moved_Reference_On_Its_Own()
    {
        Team red;
        await using (P5Context read = new(_options))
            red = await read.Teams.AsNoTracking().Include(t => t.Members).SingleAsync(t => t.Id == 1, Ct);

        Member member = red.Members.Single();
        member.Team = new Team { Id = 2, Name = "Blue" };

        await using (P5Context write = new(_options))
            await new Repository<Member>(write).UpdateAsync(member, Ct);

        (await ScalarAsync("select TeamId from Members where Id = 1")).ShouldBe(2);
    }

    // ------------------------------------------------------------------------------------------------------
    // 8. Shapes the values of the entity are now cloned for: complex properties.
    // ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task UpdateAsync_Should_Save_An_Entity_With_A_Complex_Property()
    {
        Invoice invoice;
        await using (P5Context read = new(_options))
            invoice = await read.Invoices.AsNoTracking().Include(i => i.Team).SingleAsync(Ct);

        invoice.Total = new Money { Amount = 20, Currency = "EUR" };
        invoice.TeamId = 2;

        await using (P5Context write = new(_options))
            await new Repository<Invoice>(write).UpdateAsync(invoice, Ct);

        (await TextAsync("select cast(Total_Amount as integer) || Total_Currency || '/' || TeamId from Invoices where Id = 1")).ShouldBe("20EUR/2");
    }

    // ------------------------------------------------------------------------------------------------------
    // 9. What the exception is when the other owner is tracked.
    // ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task UpdateAsync_Should_Throw_A_DbUpdateException_For_An_Owned_Item_Of_A_Tracked_Owner()
    {
        Store store;
        await using (P5Context read = new(_options))
            store = await read.Stores.AsNoTracking().SingleAsync(s => s.Id == 1, Ct);

        store.Tags.Add(new Tag { Id = 7, Text = "mine" });

        await using P5Context scoped = new(_options);
        (await new Repository<Store>(scoped).GetByIdAsync(2, Ct)).ShouldNotBeNull();

        Exception? thrown = await Record.ExceptionAsync(() => new Repository<Store>(scoped).UpdateAsync(store, Ct));
        thrown.ShouldBeOfType<DbUpdateException>();
        scoped.Entry(store).State.ShouldBe(EntityState.Detached);
    }

    // ------------------------------------------------------------------------------------------------------
    // 10. A cleared owned reference whose stored value loads a principal by itself (AutoInclude).
    // ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task UpdateAsync_Should_Clear_An_Owned_Reference_That_Auto_Includes_A_Principal()
    {
        Parcel parcel;
        await using (P5Context read = new(_options))
            parcel = await read.Parcels.AsNoTracking().SingleAsync(Ct);

        parcel.Destination.ShouldNotBeNull().Country.ShouldNotBeNull();
        parcel.Destination = null;

        await using (P5Context write = new(_options))
            await new Repository<Parcel>(write).UpdateAsync(parcel, Ct);

        (await TextAsync("select Destination_City from Parcels where Id = 1")).ShouldBeNull();
        (await TextAsync("select Name from Country where Id = 7")).ShouldBe("Jordan");
    }

    // ------------------------------------------------------------------------------------------------------
    // 11. A principal key that is an alternate key.
    // ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task UpdateAsync_Should_Save_A_Foreign_Key_To_An_Alternate_Key_Changed_Over_A_Stale_Navigation()
    {
        Seat seat;
        await using (P5Context read = new(_options))
            seat = await read.Seats.AsNoTracking().Include(s => s.Room).SingleAsync(Ct);

        seat.RoomCode = "B";

        await using (P5Context write = new(_options))
            await new Repository<Seat>(write).UpdateAsync(seat, Ct);

        (await TextAsync("select RoomCode from Seats where Id = 1")).ShouldBe("B");
    }

    [Fact]
    public async Task UpdateAsync_Should_Save_A_Reference_To_An_Alternate_Key_Moved_Through_Its_Navigation()
    {
        Seat seat;
        Room other;
        await using (P5Context read = new(_options))
        {
            seat = await read.Seats.AsNoTracking().Include(s => s.Room).SingleAsync(Ct);
            other = await read.Rooms.AsNoTracking().SingleAsync(r => r.Code == "B", Ct);
        }

        seat.Room = other;

        await using (P5Context write = new(_options))
            await new Repository<Seat>(write).UpdateAsync(seat, Ct);

        (await TextAsync("select RoomCode from Seats where Id = 1")).ShouldBe("B");
    }

    // ------------------------------------------------------------------------------------------------------
    // 12. An owned item keyed like an item of another owner, which also points to a principal.
    // ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task UpdateAsync_Should_Not_Write_To_An_Owned_Item_Of_Another_Owner_Through_An_Item_That_Points_To_A_Principal()
    {
        Order second = await LoadOrderAsync(2);
        second.Lines.Add(new Line { Id = 1, Quantity = 99, Product = new Product { Id = 2, Name = "Ink" } });

        try
        {
            await using P5Context write = new(_options);
            await new Repository<Order>(write).UpdateAsync(second, Ct);
        }
        catch (DbUpdateException)
        {
            // A refused write is fine; a silent write to the other owner's row is not.
        }

        (await TextAsync("select OrderId || ':' || Quantity || '/' || ProductId from OrderLines where Id = 1")).ShouldBe("1:1/1");
    }

    // Control: the same item without a principal is refused by the database.
    [Fact]
    public async Task Control_UpdateAsync_Refuses_An_Owned_Item_Keyed_Like_An_Item_Of_Another_Owner()
    {
        Order second = await LoadOrderAsync(2);
        second.Lines.Add(new Line { Id = 1, Quantity = 99 });

        await using (P5Context write = new(_options))
            await Should.ThrowAsync<DbUpdateException>(() => new Repository<Order>(write).UpdateAsync(second, Ct));

        (await TextAsync("select OrderId || ':' || Quantity || '/' || ProductId from OrderLines where Id = 1")).ShouldBe("1:1/1");
    }

    [Fact]
    public async Task UpdateAsync_Should_Save_A_Value_And_A_Reference_Of_An_Owned_Item_Changed_Together()
    {
        Order order = await LoadOrderAsync(1);
        Line line = order.Lines.Single();
        line.Quantity = 5;
        line.Product = new Product { Id = 2, Name = "Ink" };

        await using (P5Context write = new(_options))
            await new Repository<Order>(write).UpdateAsync(order, Ct);

        (await TextAsync("select Quantity || '/' || ProductId from OrderLines where Id = 1")).ShouldBe("5/2");
    }

    // ------------------------------------------------------------------------------------------------------
    // Model
    // ------------------------------------------------------------------------------------------------------

    public sealed class Status
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";
    }

    public sealed class Ticket
    {
        public int Id { get; set; }

        public string Title { get; set; } = "";

        public int StatusId { get; set; }

        public Status? Status { get; set; }
    }

    public sealed class Category
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public int? ParentId { get; set; }

        public Category? Parent { get; set; }

        public List<Category> Children { get; set; } = [];
    }

    public sealed class Warehouse
    {
        public int Region { get; set; }

        public string Code { get; set; } = "";

        public string Name { get; set; } = "";
    }

    public sealed class Shelf
    {
        public int Id { get; set; }

        public string Label { get; set; } = "";

        public int WarehouseRegion { get; set; }

        public string WarehouseCode { get; set; } = "";

        public Warehouse? Warehouse { get; set; }
    }

    public sealed class Country
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";
    }

    public sealed class Product
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";
    }

    public sealed class Address
    {
        public string City { get; set; } = "";

        public int CountryId { get; set; }

        public Country? Country { get; set; }
    }

    public sealed class Line
    {
        public int Id { get; set; }

        public int Quantity { get; set; }

        public Product? Product { get; set; }
    }

    public sealed class Order
    {
        public int Id { get; set; }

        public string Title { get; set; } = "";

        public Address? Address { get; set; }

        public List<Line> Lines { get; set; } = [];
    }

    public sealed class Label
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public List<Post> Posts { get; set; } = [];
    }

    public sealed class Post
    {
        public int Id { get; set; }

        public string Title { get; set; } = "";

        public List<Label> Labels { get; set; } = [];
    }

    public sealed class Tag
    {
        public int Id { get; set; }

        public string Text { get; set; } = "";
    }

    public sealed class Store
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public List<Tag> Tags { get; set; } = [];
    }

    public sealed class Team
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public List<Member> Members { get; set; } = [];
    }

    public sealed class Member
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public int TeamId { get; set; }

        public Team? Team { get; set; }
    }

    public sealed class Place
    {
        public string Street { get; set; } = "";
    }

    public sealed class Contact
    {
        public string Phone { get; set; } = "";
    }

    public sealed class Shop
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public bool IsDeleted { get; set; }

        public Place? Place { get; set; }

        public Contact? Contact { get; set; }
    }

    public sealed class Shipping
    {
        public string Carrier { get; set; } = "";
    }

    public sealed class MetaItem
    {
        public string Name { get; set; } = "";
    }

    public sealed class Meta
    {
        public string Note { get; set; } = "";

        public Shipping? Shipping { get; set; }

        public List<MetaItem> Items { get; set; } = [];
    }

    public sealed class Doc
    {
        public int Id { get; set; }

        public string Title { get; set; } = "";

        public Meta? Meta { get; set; }
    }

    public sealed class Money
    {
        public decimal Amount { get; set; }

        public string Currency { get; set; } = "";
    }

    public sealed class Invoice
    {
        public int Id { get; set; }

        public string Title { get; set; } = "";

        public Money Total { get; set; } = new();

        public int TeamId { get; set; }

        public Team? Team { get; set; }
    }

    public sealed class Destination
    {
        public string City { get; set; } = "";

        public Country? Country { get; set; }
    }

    public sealed class Parcel
    {
        public int Id { get; set; }

        public string Title { get; set; } = "";

        public Destination? Destination { get; set; }
    }

    public sealed class Room
    {
        public int Id { get; set; }

        public string Code { get; set; } = "";

        public string Name { get; set; } = "";
    }

    public sealed class Seat
    {
        public int Id { get; set; }

        public string Label { get; set; } = "";

        public string RoomCode { get; set; } = "";

        public Room? Room { get; set; }
    }

    public sealed class P5Context(DbContextOptions<P5Context> options) : DbContext(options)
    {
        public DbSet<Ticket> Tickets => Set<Ticket>();

        public DbSet<Category> Categories => Set<Category>();

        public DbSet<Shelf> Shelves => Set<Shelf>();

        public DbSet<Order> Orders => Set<Order>();

        public DbSet<Post> Posts => Set<Post>();

        public DbSet<Label> Labels => Set<Label>();

        public DbSet<Store> Stores => Set<Store>();

        public DbSet<Team> Teams => Set<Team>();

        public DbSet<Member> Members => Set<Member>();

        public DbSet<Shop> Shops => Set<Shop>();

        public DbSet<Doc> Docs => Set<Doc>();

        public DbSet<Invoice> Invoices => Set<Invoice>();

        public DbSet<Parcel> Parcels => Set<Parcel>();

        public DbSet<Room> Rooms => Set<Room>();

        public DbSet<Seat> Seats => Set<Seat>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Status>().Property(s => s.Id).ValueGeneratedNever();
            modelBuilder.Entity<Ticket>(ticket =>
            {
                ticket.Property(t => t.Id).ValueGeneratedNever();
                ticket.HasOne(t => t.Status).WithMany().HasForeignKey(t => t.StatusId);
            });
            modelBuilder.Entity<Category>(category =>
            {
                category.Property(c => c.Id).ValueGeneratedNever();
                category.HasOne(c => c.Parent).WithMany(c => c.Children).HasForeignKey(c => c.ParentId);
            });
            modelBuilder.Entity<Warehouse>().HasKey(w => new { w.Region, w.Code });
            modelBuilder.Entity<Shelf>(shelf =>
            {
                shelf.Property(s => s.Id).ValueGeneratedNever();
                shelf.HasOne(s => s.Warehouse).WithMany().HasForeignKey(s => new { s.WarehouseRegion, s.WarehouseCode });
            });
            modelBuilder.Entity<Country>().Property(c => c.Id).ValueGeneratedNever();
            modelBuilder.Entity<Product>().Property(p => p.Id).ValueGeneratedNever();
            modelBuilder.Entity<Order>(order =>
            {
                order.Property(o => o.Id).ValueGeneratedNever();
                order.OwnsOne(o => o.Address, address =>
                    address.HasOne(a => a.Country).WithMany().HasForeignKey(a => a.CountryId));
                order.OwnsMany(o => o.Lines, line =>
                {
                    line.ToTable("OrderLines");
                    line.WithOwner().HasForeignKey("OrderId");
                    line.HasKey(l => l.Id);
                    line.Property(l => l.Id).ValueGeneratedNever();
                    line.HasOne(l => l.Product).WithMany();
                });
            });
            modelBuilder.Entity<Label>().Property(l => l.Id).ValueGeneratedNever();
            modelBuilder.Entity<Post>(post =>
            {
                post.Property(p => p.Id).ValueGeneratedNever();
                post.HasMany(p => p.Labels).WithMany(l => l.Posts);
            });
            modelBuilder.Entity<Store>(store =>
            {
                store.Property(s => s.Id).ValueGeneratedNever();
                store.OwnsMany(s => s.Tags, tag =>
                {
                    tag.ToTable("StoreTags");
                    tag.WithOwner().HasForeignKey("StoreId");
                    tag.HasKey(t => t.Id);
                    tag.Property(t => t.Id).ValueGeneratedNever();
                });
            });
            modelBuilder.Entity<Team>().Property(t => t.Id).ValueGeneratedNever();
            modelBuilder.Entity<Member>(member =>
            {
                member.Property(m => m.Id).ValueGeneratedNever();
                member.HasOne(m => m.Team).WithMany(t => t.Members).HasForeignKey(m => m.TeamId);
            });
            modelBuilder.Entity<Shop>(shop =>
            {
                shop.Property(s => s.Id).ValueGeneratedNever();
                shop.HasQueryFilter(s => !s.IsDeleted);
                shop.OwnsOne(s => s.Place);
                shop.OwnsOne(s => s.Contact, contact => contact.ToTable("ShopContacts"));
            });
            modelBuilder.Entity<Invoice>(invoice =>
            {
                invoice.Property(i => i.Id).ValueGeneratedNever();
                invoice.ComplexProperty(i => i.Total);
                invoice.HasOne(i => i.Team).WithMany().HasForeignKey(i => i.TeamId);
            });
            modelBuilder.Entity<Parcel>(parcel =>
            {
                parcel.Property(p => p.Id).ValueGeneratedNever();
                parcel.OwnsOne(p => p.Destination, destination =>
                {
                    destination.HasOne(d => d.Country).WithMany();
                    destination.Navigation(d => d.Country).AutoInclude();
                });
            });
            modelBuilder.Entity<Room>().HasAlternateKey(r => r.Code);
            modelBuilder.Entity<Seat>(seat =>
            {
                seat.Property(s => s.Id).ValueGeneratedNever();
                seat.HasOne(s => s.Room).WithMany().HasForeignKey(s => s.RoomCode).HasPrincipalKey(r => r.Code);
            });
            modelBuilder.Entity<Doc>(doc =>
            {
                doc.Property(d => d.Id).ValueGeneratedNever();
                doc.OwnsOne(d => d.Meta, meta =>
                {
                    meta.ToJson();
                    meta.OwnsOne(m => m.Shipping);
                    meta.OwnsMany(m => m.Items);
                });
            });
        }
    }
}
