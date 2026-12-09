void InsertOrderItemsBatch(long orderId, IEnumerable<(long productId, int qty, decimal price)> items)
{
    const string sql = """
        INSERT INTO order_items (order_id, product_id, qty, unit_price)
        VALUES (@orderId, @productId, @qty, @price);
        """;
    using var conn = Open();
    using var tx = conn.BeginTransaction();

    conn.Execute(sql,
        items.Select(i => new { orderId, productId = i.productId, qty = i.qty, price = i.price }),
        transaction: tx);

    tx.Commit();
}

long PlaceOrder(long customerId, IReadOnlyList<(long productId, int qty)> lines, int maxRetries = 5)
{
    using var conn = Open();

    for (var attempt = 1; ; attempt++)
    {
        using var tx = conn.BeginTransaction(IsolationLevel.Serializable);
        try
        {
            // 1) проверяем и списываем сток атомарно
            foreach (var line in lines)
            {
                var affected = conn.Execute(
                    "UPDATE products SET stock = stock - @qty WHERE id = @id AND stock >= @qty;",
                    new { id = line.productId, qty = line.qty }, tx);
                if (affected == 0)
                    throw new InvalidOperationException($"Недостаточно товара {line.productId}");
            }

            // 2) создаём заказ и позиции
            var orderId = conn.ExecuteScalar<long>(
                "INSERT INTO orders (customer_id) VALUES (@customerId) RETURNING id;",
                new { customerId }, tx);

        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.SerializationFailure)
        {
            tx.Rollback();
            if (attempt >= maxRetries) throw;
            Thread.Sleep(TimeSpan.FromMilliseconds(20 * attempt)); // экспоненциальный бэкофф
        }
    }
}