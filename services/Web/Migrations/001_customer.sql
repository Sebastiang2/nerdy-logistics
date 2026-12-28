-- The only table with personal data. The other services see customer_id and nothing else (D-32).
CREATE TABLE IF NOT EXISTS customers (
    customer_id   VARCHAR(64)  NOT NULL PRIMARY KEY,
    email         VARCHAR(254) NOT NULL,
    name          VARCHAR(100) NOT NULL,
    password_hash VARCHAR(255) NOT NULL,
    created_at    DATETIME(6)  NOT NULL DEFAULT (UTC_TIMESTAMP(6)),
    UNIQUE KEY ux_customers_email (email)
) DEFAULT CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_bin;

-- The keys that protect login cookies and forms, shared by every replica.
CREATE TABLE IF NOT EXISTS data_protection_keys (
    key_name VARCHAR(100) NOT NULL PRIMARY KEY,
    xml      TEXT         NOT NULL
) DEFAULT CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_bin;
