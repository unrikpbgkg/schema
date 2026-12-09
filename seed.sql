INSERT INTO customers (full_name, email)
SELECT 'Customer ' || g, 'customer' || g || '@example.com'
FROM generate_series(1, 10) g;

INSERT INTO products (title, price, stock)
SELECT 'Product ' || g, (random() * 1000)::numeric(10,2), (random() * 100)::int
FROM generate_series(1, 20) g;

INSERT INTO orders (customer_id, status) VALUES
 (1,'new'), (1,'paid'), (1,'new'), (2,'new'), (2,'paid');

INSERT INTO order_items (order_id, product_id, qty, unit_price)
SELECT o.id, p.id, 1 + (random()*4)::int, p.price
FROM orders o
JOIN products p ON p.id <= 2 + (o.id % 3);