#!/bin/sh
# Runs the standard parcel journeys through local-journey.sh and reports PASS or FAIL for each.
# Plain POSIX sh, so it also runs inside the cluster (tests/smoke/cluster-journey.sh).
#
#   journeys.sh          the four cases: a delivery, a return, and two refused parcels
#   journeys.sh quick    one delivery
#   journeys.sh page     one customer's whole journey through the customer page (customer-journey.sh)
#
# The addresses are the same as for local-journey.sh: compose by default.
set -u
DIR=$(dirname "$0")
pass=0; fail=0

# scenario NAME TEXT1 TEXT2 ARGS...: passes when the journey succeeds and its output has both texts.
scenario() {
  name=$1; text1=$2; text2=$3; shift 3
  if out=$(sh "$DIR/local-journey.sh" "$@" 2>&1) \
     && printf '%s' "$out" | grep -q "$text1" && printf '%s' "$out" | grep -q "$text2"; then
    echo "PASS  $name"; pass=$((pass+1))
  else
    echo "FAIL  $name"; printf '%s\n' "$out" | sed 's/^/      /'; fail=$((fail+1))
  fi
}

if [ "${1:-all}" = page ]; then
  if out=$(sh "$DIR/customer-journey.sh" 2>&1); then echo "PASS  A customer signs up, sends, tracks and deletes the account, all through the page"
  else echo "FAIL  A customer signs up, sends, tracks and deletes the account, all through the page"; printf '%s\n' "$out" | sed 's/^/      /'; exit 1; fi
  exit 0
fi

scenario "Delivery 0150 to 5003, 2.5 kg, reaches tracking" '"consignmentNumber":"NL' '"status":"TrackingStarted"' \
  delivery 0150 5003 2.5
if [ "${1:-all}" != quick ]; then
  scenario "Return 5003 to 0150, 0.8 kg, reaches tracking" '"bookingType":"return"' '"status":"TrackingStarted"' \
    return 5003 0150 0.8
  scenario "Svalbard (9170) fails the booking and is refunded" OUTSIDE_DELIVERY_AREA '"status":"Refunded"' \
    delivery 0150 9170 2.5
  scenario "40 kg fails the booking and is refunded" OVER_WEIGHT_LIMIT '"status":"Refunded"' \
    delivery 0150 5003 40
fi

echo "== journeys: $pass passed, $fail failed"
[ "$fail" -eq 0 ]
