-- Postcode ranges where Nerdy Logistics collects and delivers parcels. Synthetic test data.
CREATE TABLE IF NOT EXISTS delivery_areas (
    first_postcode CHAR(4)     NOT NULL PRIMARY KEY,
    last_postcode  CHAR(4)     NOT NULL,
    name           VARCHAR(60) NOT NULL
) DEFAULT CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_bin;

-- All of mainland Norway. Svalbard (9170-9179) is left out, so a booking there fails and is refunded.
INSERT IGNORE INTO delivery_areas VALUES
    ('0001', '9169', 'Mainland Norway'),
    ('9180', '9999', 'Mainland Norway, far north');

CREATE TABLE IF NOT EXISTS bookings (
    booking_id         VARCHAR(64)  NOT NULL PRIMARY KEY,
    payment_reference  VARCHAR(64)  NOT NULL,
    correlation_id     VARCHAR(64)  NOT NULL,
    customer_reference VARCHAR(64)  NOT NULL,
    booking_type       VARCHAR(10)  NOT NULL,
    sender_postcode    CHAR(4)      NOT NULL,
    recipient_postcode CHAR(4)      NOT NULL,
    weight_kg          DECIMAL(7,3) NOT NULL,
    status             VARCHAR(20)  NOT NULL,
    failure_reason     VARCHAR(100) NULL,
    created_at         DATETIME(6)  NOT NULL DEFAULT (UTC_TIMESTAMP(6)),
    UNIQUE KEY ux_bookings_payment (payment_reference)
) DEFAULT CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_bin;
