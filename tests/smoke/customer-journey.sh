#!/bin/sh
# One customer's whole journey through the customer page, like a browser without JavaScript:
# create an account, send a parcel, get the consignment number, track it without logging in,
# find it under "Mine pakker" and delete the account. Plain POSIX sh and curl, like local-journey.sh.
#
#   customer-journey.sh        compose: http://localhost:8080
#   WEB_URL=http://web:8080    the page's address inside the cluster
#
# The customer is made up on every run, and its password is never printed.
set -eu
WEB=${WEB_URL:-http://localhost:8080}
dir=$(mktemp -d); trap 'rm -rf "$dir"' EXIT
random=$(od -An -N8 -tx1 /dev/urandom | tr -d ' \n')
email="journey-$random@example.com"; password="pw-$(od -An -N12 -tx1 /dev/urandom | tr -d ' \n')"

stop() { echo "   $1" >&2; exit 1; }
# open PATH and submit PATH FIELD=VALUE... follow redirects and leave the page in $dir/page.
open() { url=$(curl -sS -m 15 -L -b "$dir/jar" -c "$dir/jar" -o "$dir/page" -w '%{url_effective} %{http_code}' "$WEB$1"); }
submit() {
  path=$1; shift; open "$path"
  for name in __RequestVerificationToken Key; do
    value=$(sed -n "s/.*name=\"$name\".* value=\"\([^\"]*\)\".*/\1/p" "$dir/page" | head -n 1)
    [ -z "$value" ] || set -- "$@" "$name=$value"
  done
  count=$#
  while [ "$count" -gt 0 ]; do set -- "$@" --data-urlencode "$1"; shift; count=$((count-1)); done
  url=$(curl -sS -m 15 -L -b "$dir/jar" -c "$dir/jar" -o "$dir/page" -w '%{url_effective} %{http_code}' "$@" "$WEB$path")
}
shows() { grep -q "$1" "$dir/page" || stop "expected \"$1\" on $url"; }

echo "1. Create an account"
submit /ny-konto "Name=Kari Journey" "Email=$email" "Password=$password"; shows "Logg ut"
echo "2. Pay for a parcel, 0150 to 5003, 2.5 kg"
submit /send Type=delivery SenderPostcode=0150 RecipientPostcode=5003 "Weight=2,5" Outcome=succeeded
case "$url" in */kvittering/*) ;; *) stop "expected the receipt, got $url" ;; esac
receipt=${url%% *}; receipt=${receipt#"$WEB"}
echo "3. Wait for the consignment number on the receipt"
i=0; number=
while [ -z "$number" ]; do
  open "$receipt"; number=$(grep -oE 'NL[0-9]{12}' "$dir/page" | head -n 1 || true)
  i=$((i+1)); [ "$i" -le 30 ] || stop "no consignment number after 30 s"
  [ -n "$number" ] || sleep 1
done
echo "   $number"
echo "4. Find it under Mine pakker"
open /mine-pakker; shows "$number"
echo "5. Track it as a visitor, without logging in"
mv "$dir/jar" "$dir/customer"
i=0
until open "/spor?nummer=$number" && grep -q "Sporingen er startet" "$dir/page"; do
  i=$((i+1)); [ "$i" -le 30 ] || stop "tracking had not started after 30 s"; sleep 1
done
open /mine-pakker
case "$url" in */logg-inn*) ;; *) stop "a visitor could open Mine pakker: $url" ;; esac
mv "$dir/customer" "$dir/jar"
echo "6. Delete the account"
submit /min-konto "Password=$password"; shows "Kontoen er slettet"
submit /logg-inn "Email=$email" "Password=$password"; shows "Feil e-post eller passord"
echo "customer journey done"
