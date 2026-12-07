-- FK inference fixture: no declared foreign keys except shipments.order_id.
-- Rows are generated deterministically with recursive CTEs.
--
-- Expected inferences:
--   orders.customer_id  -> customers.id        (table name + "id", 100% of non-null values)
--   OrderLine.OrderId   -> orders.id           (table name + "Id", PascalCase)
--   OrderLine.ProductId -> Product.ProductId   (same key name)
--   staff.reports_to    -> staff.id            (self-reference: hierarchy hint + 100% coverage of its own key)
-- Expected non-inferences:
--   orders.region_id    (name matches regions, but only 60% of values exist)
--   orders.legacy_ref   (100% of values exist in customers.id, but the name does not match)
--   shipments.order_id  (already declared)
--   staff.mentor_id     (hierarchy hint, but only half of the values exist in staff.id)

CREATE TABLE customers (id INTEGER PRIMARY KEY, name TEXT NOT NULL, email TEXT, country TEXT);
CREATE TABLE regions (id INTEGER PRIMARY KEY, name TEXT NOT NULL);
CREATE TABLE orders (id INTEGER PRIMARY KEY, customer_id INTEGER, region_id INTEGER, legacy_ref INTEGER, placed_at TEXT, note BLOB);
CREATE TABLE Product (ProductId INTEGER PRIMARY KEY, Title TEXT NOT NULL, Price REAL);
CREATE TABLE OrderLine (OrderId INTEGER NOT NULL, ProductId INTEGER NOT NULL, Quantity INTEGER NOT NULL, PRIMARY KEY (OrderId, ProductId));
CREATE TABLE shipments (id INTEGER PRIMARY KEY, order_id INTEGER REFERENCES orders (id), carrier TEXT);
CREATE TABLE staff (id INTEGER PRIMARY KEY, name TEXT NOT NULL, reports_to INTEGER, mentor_id INTEGER);

WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 20)
INSERT INTO customers
SELECT i, 'Customer ' || i,
       CASE WHEN i = 20 THEN NULL ELSE 'user' || i || '@example.com' END,
       CASE i % 4 WHEN 0 THEN 'TR' WHEN 1 THEN 'DE' WHEN 2 THEN 'US' ELSE 'FR' END
FROM n;

WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 5)
INSERT INTO regions SELECT i, 'Region ' || i FROM n;

WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 40)
INSERT INTO orders
SELECT i,
       CASE WHEN i % 20 = 0 THEN NULL ELSE ((i - 1) % 20) + 1 END,
       CASE WHEN i % 5 < 3 THEN ((i - 1) % 5) + 1 ELSE 90 + (i % 10) END,
       ((i * 7) % 20) + 1,
       date('2024-01-01', '+' || i || ' days'),
       CASE WHEN i % 10 = 0 THEN x'00FF' ELSE NULL END
FROM n;

WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 10)
INSERT INTO Product SELECT i, 'Product ' || i, i * 1.5 FROM n;

WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 60)
INSERT INTO OrderLine SELECT ((i - 1) % 30) + 1, ((i - 1) / 30) + 1, (i % 5) + 1 FROM n;

WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 10)
INSERT INTO shipments SELECT i, i * 3, CASE WHEN i % 2 = 0 THEN 'DHL' ELSE 'UPS' END FROM n;

WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 12)
INSERT INTO staff
SELECT i, 'Staff ' || i,
       CASE WHEN i = 1 THEN NULL WHEN i <= 4 THEN 1 ELSE ((i - 1) % 3) + 2 END,
       CASE WHEN i % 2 = 0 THEN i + 100 ELSE (i % 12) + 1 END
FROM n;
