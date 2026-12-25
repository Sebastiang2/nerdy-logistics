#!/bin/sh
# Books and pays for one parcel, then follows it through Booking, Shipment and Tracking.
# Plain POSIX sh and curl, so it also runs inside the cluster in the small curl image
# (tests/smoke/cluster-journey.sh). tests/smoke/journeys.sh runs the four standard cases.
#
#   local-journey.sh [TYPE] [FROM_POSTCODE] [TO_POSTCODE] [WEIGHT_KG]
#   local-journey.sh                          delivery, 0150 Oslo to 5003 Bergen, 2.5 kg
#   local-journey.sh return 5003 0150         a customer returns a parcel
#   local-journey.sh delivery 0150 9170       Svalbard is outside the delivery area: refunded
#   local-journey.sh delivery 0150 5003 40    over the 35 kg limit: refunded
#
# Where the services answer:
#   default        localhost:8081 to 8084, as in compose.yaml
#   BASE_PORT=N    localhost:N+1 to N+4
#   PAYMENT_URL, BOOKING_URL, SHIPMENT_URL, TRACKING_URL   one address each, such as http://payment:8080
set -eu
TYPE=${1:-delivery}; FROM=${2:-0150}; TO=${3:-5003}; WEIGHT=${4:-2.5}
BASE_PORT=${BASE_PORT:-8080}
PAYMENT=${PAYMENT_URL:-localhost:$((BASE_PORT+1))}; BOOKING=${BOOKING_URL:-localhost:$((BASE_PORT+2))}
SHIPMENT=${SHIPMENT_URL:-localhost:$((BASE_PORT+3))}; TRACKING=${TRACKING_URL:-localhost:$((BASE_PORT+4))}

# Retries for up to 30 s, because each step happens after the event before it has been processed.
get() {
  i=0
  while [ "$i" -lt 30 ]; do curl -fsS "$1" 2>/dev/null && return 0; i=$((i+1)); sleep 1; done
  echo "timed out: $1" >&2; return 1
}
# Reads one string field from a flat JSON object, which is all these responses need.
field() { sed -n "s/.*\"$1\":\"\([^\"]*\)\".*/\1/p"; }

for service in "$PAYMENT" "$BOOKING" "$SHIPMENT" "$TRACKING"; do
  if ! curl -fsS -o /dev/null "$service/health/ready" 2>/dev/null; then
    echo "Nothing is answering on $service. Start the services first:" >&2
    echo "  docker compose up -d --build --wait     (or tests/kind/kind-journey.sh for kind)" >&2
    exit 1
  fi
done

echo "1. Payment   POST /payments ($TYPE, $FROM -> $TO, $WEIGHT kg)"
response=$(curl -sS -X POST "$PAYMENT/payments" -H 'Content-Type: application/json' -w '\n%{http_code}' \
  -d "{\"customerReference\":\"cust-demo\",\"bookingType\":\"$TYPE\",\"senderPostcode\":\"$FROM\",\"recipientPostcode\":\"$TO\",\"weightKg\":$WEIGHT,\"amountMinor\":12900,\"currency\":\"NOK\"}")
status=$(printf '%s\n' "$response" | tail -n 1); payment=$(printf '%s\n' "$response" | sed '$d')
if [ "$status" != 201 ]; then
  echo "   HTTP $status: the request was refused. TYPE is delivery or return, postcodes have 4 digits, weight is in kg." >&2
  exit 1
fi
echo "   $payment"
reference=$(echo "$payment" | field paymentReference)

echo "2. Booking   GET /bookings?paymentReference=$reference"
booking=$(get "$BOOKING/bookings?paymentReference=$reference"); echo "   $booking"
booking_id=$(echo "$booking" | field bookingId)
if [ "$(echo "$booking" | field status)" = Failed ]; then
  echo "3. Refund    GET /payments/$reference"
  i=0
  while :; do
    payment=$(get "$PAYMENT/payments/$reference")
    [ "$(echo "$payment" | field status)" = Refunded ] && break
    i=$((i+1)); [ "$i" -ge 30 ] && { echo "   $payment"; echo "timed out waiting for the refund" >&2; exit 1; }
    sleep 1
  done
  echo "   $payment"; exit 0
fi

echo "3. Shipment  GET /shipments?bookingId=$booking_id"
shipment=$(get "$SHIPMENT/shipments?bookingId=$booking_id"); echo "   $shipment"
consignment=$(echo "$shipment" | field consignmentNumber)
echo "4. Tracking  GET /tracking/$consignment"
echo "   $(get "$TRACKING/tracking/$consignment")"
