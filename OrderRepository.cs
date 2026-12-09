using Dapper;
using Npgsql;

// Один раз на старте приложения:
DefaultTypeMap.MatchNamesWithUnderscores = true;   

public sealed class OrderRepository
{
    private readonly string _cs;
    public OrderRepository(string connectionString) => _cs = connectionString;

    private NpgsqlConnection Open()
    {
        var conn = new NpgsqlConnection(_cs);
        conn.Open();
        return conn;
    }

    // ---------- 2. Чтение ----------

    public Customer? GetCustomerByEmail(string email)
    {
        const string sql = """
            SELECT id, full_name, email, created_at
            FROM customers
            WHERE email = @email;
            """;
        using var conn = Open();
        return conn.QueryFirstOrDefault<Customer>(sql, new { email });
    }

    public Order? GetOrder(long id)
    {
        const string sql = """
            SELECT id, customer_id, created_at, status FROM orders WHERE id = @id;

            SELECT oi.product_id, p.title, oi.qty, oi.unit_price
            FROM order_items oi
            JOIN products p ON p.id = oi.product_id
            WHERE oi.order_id = @id
            ORDER BY p.title;
            """;
        using var conn = Open();
        using var multi = conn.QueryMultiple(sql, new { id });

        var order = multi.ReadFirstOrDefault<Order>();
        if (order is null) return null;

        order.Items.AddRange(multi.Read<OrderItem>());
        return order;
    }

    public PagedProducts GetProducts(string? search, int page, int pageSize)
    {

        page     = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var offset = (page - 1) * pageSize;

  
        var pattern = string.IsNullOrWhiteSpace(search) ? null : $"%{search.Trim()}%";

        const string sql = """
            SELECT id, title, price, stock
            FROM products
            WHERE @pattern::text IS NULL OR title ILIKE @pattern
            ORDER BY id
            LIMIT @pageSize OFFSET @offset;

            SELECT COUNT(*)
            FROM products
            WHERE @pattern::text IS NULL OR title ILIKE @pattern;
            """;
        using var conn = Open();
        using var multi = conn.QueryMultiple(sql, new { pattern, pageSize, offset });

        var items = multi.Read<Product>().ToList();
        var total = multi.ReadSingle<long>();
        return new PagedProducts(items, total);
    }

    // ---------- 3. Запись ----------

    public long CreateCustomer(string fullName, string email)
    {
        const string sql = """
            INSERT INTO customers (full_name, email)
            VALUES (@fullName, @email)
            RETURNING id;
            """;
        using var conn = Open();
        return conn.ExecuteScalar<long>(sql, new { fullName, email });
    }

    public int UpdateProductPrice(long id, decimal price)
    {
        const string sql = "UPDATE products SET price = @price WHERE id = @id;";
        using var conn = Open();
        return conn.Execute(sql, new { id, price });  // 0 = не нашли
    }

    // ---------- 4. Аналитика ----------

    public IReadOnlyList<TopProduct> GetTopProducts(DateOnly from, DateOnly to, int topN)
    {
        const string sql = """
            SELECT p.title,
                   SUM(oi.qty)::bigint           AS units,
                   SUM(oi.qty * oi.unit_price)   AS revenue
            FROM order_items oi
            JOIN orders   o ON o.id = oi.order_id
            JOIN products p ON p.id = oi.product_id
            WHERE o.created_at >= @from::date
              AND o.created_at <  (@to::date + INTERVAL '1 day')
            GROUP BY p.id, p.title
            ORDER BY revenue DESC
            LIMIT @topN;
            """;
        using var conn = Open();
        return conn.Query<TopProduct>(sql, new { from, to, topN }).ToList();
    }
}