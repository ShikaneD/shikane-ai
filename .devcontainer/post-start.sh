#!/usr/bin/env bash
# Runs every time the Codespace starts: bring up SQL Server only.
if [ -z "$SA_PASSWORD" ]; then
  echo "SA_PASSWORD is not set, so SQL Server was not started. Add it as a Codespaces secret."
  exit 0
fi
docker compose up db -d
