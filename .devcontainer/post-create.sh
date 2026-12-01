#!/usr/bin/env bash
# Runs once when the Codespace is created. Puts secrets into .NET user secrets
# (stored outside the repo) and installs frontend packages.
set -e
API=backend/ShikaneAI.Api

if [ -n "$SA_PASSWORD" ]; then
  dotnet user-secrets set "ConnectionStrings:Default" \
    "Server=localhost,1433;Database=ShikaneAI;User Id=sa;Password=${SA_PASSWORD};TrustServerCertificate=True" \
    --project "$API" >/dev/null
else
  echo "NOTE: SA_PASSWORD is not set. Add it as a Codespaces secret, then rebuild the container."
fi

if [ -n "$GROQ_API_KEY" ]; then
  dotnet user-secrets set "Llm:ApiKey" "$GROQ_API_KEY" --project "$API" >/dev/null
else
  echo "NOTE: GROQ_API_KEY is not set. Add it as a Codespaces secret, then rebuild the container."
fi

if [ -n "$GROQ_MODEL" ]; then
  dotnet user-secrets set "Llm:Model" "$GROQ_MODEL" --project "$API" >/dev/null
fi

(cd frontend/ShikaneAI.Web && npm install)
