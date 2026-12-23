CREATE TABLE IF NOT EXISTS payments (
    payment_reference  VARCHAR(64)  NOT NULL PRIMARY KEY,
    idempotency_key    VARCHAR(64)  NULL,
    correlation_id     VARCHAR(64)  NOT NULL,
    customer_reference VARCHAR(64)  NOT NULL,
    booking_type       VARCHAR(10)  NOT NULL,
    sender_postcode    CHAR(4)      NOT NULL,
    recipient_postcode CHAR(4)      NOT NULL,
    weight_kg          DECIMAL(7,3) NOT NULL,
    amount_minor       BIGINT       NOT NULL,
    currency           CHAR(3)      NOT NULL,
    status             VARCHAR(20)  NOT NULL,
    refund_id          VARCHAR(80)  NULL,
    created_at         DATETIME(6)  NOT NULL DEFAULT (UTC_TIMESTAMP(6)),
    updated_at         DATETIME(6)  NOT NULL DEFAULT (UTC_TIMESTAMP(6)),
    UNIQUE KEY ux_payments_idempotency (idempotency_key)
) DEFAULT CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_bin;
