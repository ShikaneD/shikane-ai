
#!/usr/bin/env bash
# Runs every time the Codespace starts: start SQL Server and configure API secrets.

API=backend/ShikaneAI.Api

# Start SQL Server if its password is available.
if [ -z "$SA_PASSWORD" ]; then
  echo "SA_PASSWORD is not set, so SQL Server was not started."
else
  docker compose up db -d
fi

# Configure Tavily securely using .NET User Secrets.
if [ -n "$TAVILY_API_KEY" ]; then
  dotnet user-secrets set "Tavily:ApiKey" "$TAVILY_API_KEY" --project "$API" >/dev/null
  echo "Tavily API key configured in .NET User Secrets."
else
  echo "TAVILY_API_KEY is not available. Web search remains disabled."
fi
