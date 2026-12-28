#!/bin/bash
# Local testing only. Creates one database and one user per service, like the Azure server.
# "user:database" when the names differ: the customer page (web) owns the customer database (D-32).
# Runs once, when the MySQL container starts with an empty data folder.
for entry in payment booking shipment tracking web:customer; do
  service=${entry%%:*}; database=${entry##*:}
  mysql -uroot -p"$MYSQL_ROOT_PASSWORD" <<SQL
CREATE DATABASE IF NOT EXISTS \`$database\`;
CREATE USER IF NOT EXISTS '$service'@'%' IDENTIFIED BY '$LOCAL_DB_PASSWORD';
GRANT SELECT, INSERT, UPDATE, DELETE, CREATE, ALTER, INDEX ON \`$database\`.* TO '$service'@'%';
SQL
done
