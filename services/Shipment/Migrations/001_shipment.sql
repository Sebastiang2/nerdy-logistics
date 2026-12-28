CREATE TABLE IF NOT EXISTS shipments (
    consignment_number CHAR(14)     NOT NULL PRIMARY KEY,
    booking_id         VARCHAR(64)  NOT NULL,
    correlation_id     VARCHAR(64)  NOT NULL,
    booking_type       VARCHAR(10)  NOT NULL,
    sender_postcode    CHAR(4)      NOT NULL,
    recipient_postcode CHAR(4)      NOT NULL,
    weight_kg          DECIMAL(7,3) NOT NULL,
    status             VARCHAR(20)  NOT NULL,
    created_at         DATETIME(6)  NOT NULL DEFAULT (UTC_TIMESTAMP(6)),
    UNIQUE KEY ux_shipments_booking (booking_id)
) DEFAULT CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_bin;
