-- "My parcels" looks bookings up by customer, newest first.
CREATE INDEX ix_bookings_customer ON bookings (customer_reference, created_at);
