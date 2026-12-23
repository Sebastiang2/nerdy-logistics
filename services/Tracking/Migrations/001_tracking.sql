CREATE TABLE IF NOT EXISTS tracking (
    consignment_number CHAR(14)    NOT NULL PRIMARY KEY,
    booking_id         VARCHAR(64) NOT NULL,
    booking_type       VARCHAR(10) NOT NULL,
    correlation_id     VARCHAR(64) NOT NULL,
    status             VARCHAR(40) NOT NULL,
    UNIQUE KEY ux_tracking_booking (booking_id)
) DEFAULT CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_bin;

CREATE TABLE IF NOT EXISTS tracking_history (
    id                 BIGINT      NOT NULL AUTO_INCREMENT PRIMARY KEY,
    consignment_number CHAR(14)    NOT NULL,
    status             VARCHAR(40) NOT NULL,
    occurred_at        DATETIME(6) NOT NULL,
    KEY ix_history_consignment (consignment_number, occurred_at)
) DEFAULT CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_bin;
