#!/bin/bash
# Local testing only. Creates one database and one user per service, like the Azure server.
# Runs once, when the MySQL container starts with an empty data folder.
for service in payment booking shipment tracking; do
  mysql -uroot -p"$MYSQL_ROOT_PASSWORD" <<SQL
CREATE DATABASE IF NOT EXISTS \`$service\`;
CREATE USER IF NOT EXISTS '$service'@'%' IDENTIFIED BY '$LOCAL_DB_PASSWORD';
GRANT SELECT, INSERT, UPDATE, DELETE, CREATE, ALTER, INDEX ON \`$service\`.* TO '$service'@'%';
SQL
done
