#!/bin/bash
# Creates multiple PostgreSQL databases for microservices
set -e
psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" <<-EOSQL
  CREATE DATABASE poker_auth;
  CREATE DATABASE poker_lobby;
  CREATE DATABASE poker_player;
  CREATE DATABASE poker_payment;
  GRANT ALL PRIVILEGES ON DATABASE poker_auth    TO $POSTGRES_USER;
  GRANT ALL PRIVILEGES ON DATABASE poker_lobby   TO $POSTGRES_USER;
  GRANT ALL PRIVILEGES ON DATABASE poker_player  TO $POSTGRES_USER;
  GRANT ALL PRIVILEGES ON DATABASE poker_payment TO $POSTGRES_USER;
EOSQL
