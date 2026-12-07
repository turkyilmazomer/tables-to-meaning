PRAGMA foreign_keys = OFF;
-- Data with problems the knowledge graph must surface: a dangling reference, a value that is not of its declared type,
-- a text date that is not a date, a table without a primary key, and a BLOB that is not mapped.
CREATE TABLE customers (id INTEGER PRIMARY KEY, name TEXT NOT NULL, joined DATETIME, photo BLOB);
CREATE TABLE orders (id INTEGER PRIMARY KEY, customer_id INTEGER REFERENCES customers (id), amount INTEGER, express BOOLEAN);
CREATE TABLE notes (body TEXT);
INSERT INTO customers VALUES (1, 'Ada', '2024-01-05 10:30:00', x'00');
INSERT INTO customers VALUES (2, 'Grace', 'sometime in May', NULL);
INSERT INTO orders VALUES (10, 1, 120, 1);
INSERT INTO orders VALUES (11, 99, 'lots', 0);
INSERT INTO orders VALUES (12, NULL, 30.0, 'yes');
INSERT INTO notes VALUES ('first');
INSERT INTO notes VALUES (NULL);
