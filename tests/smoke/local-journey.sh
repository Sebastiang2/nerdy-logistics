#!/usr/bin/env bash
# Books and pays for one parcel through the services started by "docker compose up",
# then follows it through Booking, Shipment and Tracking.
#
#   local-journey.sh [TYPE] [FROM_POSTCODE] [TO_POSTCODE] [WEIGHT_KG]
#   local-journey.sh                          delivery, 0150 Oslo to 5003 Bergen, 2.5 kg
#   local-journey.sh return 5003 0150         a customer returns a parcel
#   local-journey.sh delivery 0150 9170       Svalbard is outside the delivery area: refunded
#   local-journey.sh delivery 0150 5003 40    over the 35 kg limit: refunded
set -euo pipefail
TYPE=${1:-delivery}; FROM=${2:-0150}; TO=${3:-5003}; WEIGHT=${4:-2.5}
get() { for _ in $(seq 1 30); do curl -fsS "$1" 2>/dev/null && return 0; sleep 1; done; echo "timed out: $1" >&2; return 1; }
field() { python3 -c "import json,sys; print(json.load(sys.stdin)['$1'])"; }

for port in 8081 8082 8083 8084; do
  if ! curl -fsS -o /dev/null "localhost:$port/health/ready" 2>/dev/null; then
    echo "Nothing is answering on localhost:$port. Start the services first:" >&2
    echo "  docker compose up -d --build --wait" >&2
    exit 1
  fi
done

echo "1. Payment   POST /payments ($TYPE, $FROM -> $TO, $WEIGHT kg)"
payment=$(curl -sS -X POST localhost:8081/payments -H 'Content-Type: application/json' -w '\n%{http_code}' \
  -d "{\"customerReference\":\"cust-demo\",\"bookingType\":\"$TYPE\",\"senderPostcode\":\"$FROM\",\"recipientPostcode\":\"$TO\",\"weightKg\":$WEIGHT,\"amountMinor\":12900,\"currency\":\"NOK\"}")
status=${payment##*$'\n'}; payment=${payment%$'\n'*}
if [ "$status" != 201 ]; then
  echo "   HTTP $status: the request was refused. TYPE is delivery or return, postcodes have 4 digits, weight is in kg." >&2
  exit 1
fi
echo "   $payment"
reference=$(echo "$payment" | field paymentReference)

echo "2. Booking   GET /bookings?paymentReference=$reference"
booking=$(get "localhost:8082/bookings?paymentReference=$reference"); echo "   $booking"
booking_id=$(echo "$booking" | field bookingId)
if [ "$(echo "$booking" | field status)" = Failed ]; then
  sleep 2; echo "3. Refund    GET /payments/$reference"; echo "   $(get "localhost:8081/payments/$reference")"; exit 0
fi

echo "3. Shipment  GET /shipments?bookingId=$booking_id"
shipment=$(get "localhost:8083/shipments?bookingId=$booking_id"); echo "   $shipment"
consignment=$(echo "$shipment" | field consignmentNumber)
echo "4. Tracking  GET /tracking/$consignment"
echo "   $(get "localhost:8084/tracking/$consignment")"
