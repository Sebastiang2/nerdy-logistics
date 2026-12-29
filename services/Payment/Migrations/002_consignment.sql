-- When the parcel got its consignment number. Payment knows what the customer has paid for, so it can also
-- tell which paid parcels are still waiting (docs/17, D-40).
ALTER TABLE payments
    ADD COLUMN numbered_at DATETIME(6) NULL,
    ADD INDEX ix_payments_waiting (status, numbered_at, created_at);

-- Payments from before this change are not measured. Without this they would count as waiting for ever.
UPDATE payments SET numbered_at = updated_at WHERE status = 'Completed';
