#!/usr/bin/env bash
# Azure Codex Pipeline Framework — One-Shot Bootstrap Script
# Deploys: Key Vault + Event Hub + Azure Function + RBAC
# Run once. Everything is wired automatically after this.
set -euo pipefail

# CONFIG — edit these before running
PREFIX="codex"
RESOURCE_GROUP="rg-codex-dev"
LOCATION="eastus"
GITHUB_REPO="Yolkster64/ai-hub-knowledge"
OPENAI_ENDPOINT="https://YOUR-RESOURCE.openai.azure.com/"
DEVOPS_ORG="https://dev.azure.com/your-org"
DEVOPS_PROJECT="your-project"

# SECRETS — set these as env vars before running
# export AZURE_OPENAI_KEY="sk-..."
# export GITHUB_PAT="ghp_..."
# export AZURE_DEVOPS_TOKEN="..."

echo ""
echo "Azure Codex Pipeline Framework — Bootstrap"
echo ""

# Prerequisite checks
for cmd in az jq curl; do
  command -v "$cmd" &>/dev/null || { echo "ERR: $cmd not found."; exit 1; }
done

for var in AZURE_OPENAI_KEY GITHUB_PAT AZURE_DEVOPS_TOKEN; do
  [[ -z "${!var:-}" ]] && { echo "ERR: $var env var not set."; exit 1; }
done

echo "OK: Prerequisites checked"

# 1. Login check
echo "Checking Azure login..."
ACCOUNT=$(az account show --query "{sub:id,name:name,tenant:tenantId}" -o json 2>/dev/null) || {
  az login
  ACCOUNT=$(az account show --query "{sub:id,name:name,tenant:tenantId}" -o json)
}
SUB_ID=$(echo "$ACCOUNT" | jq -r '.sub')
TENANT_ID=$(echo "$ACCOUNT" | jq -r '.tenant')
echo "OK: Logged in — $(echo "$ACCOUNT" | jq -r '.name') ($SUB_ID)"

# 2. Resource Group
echo "Creating Resource Group: $RESOURCE_GROUP..."
az group create --name "$RESOURCE_GROUP" --location "$LOCATION" --output none
echo "OK: Resource Group ready"

# 3. Deploy Bicep Infrastructure
echo "Deploying infrastructure (Key Vault + Event Hub + Function)..."
DEPLOY_OUTPUT=$(az deployment group create \
  --resource-group "$RESOURCE_GROUP" \
  --template-file infra/main.bicep \
  --parameters prefix="$PREFIX" location="$LOCATION" githubRepo="$GITHUB_REPO" openAiEndpoint="$OPENAI_ENDPOINT" \
  --query "properties.outputs" --output json)

KV_NAME=$(echo "$DEPLOY_OUTPUT"   | jq -r '.keyVaultName.value')
KV_URI=$(echo "$DEPLOY_OUTPUT"    | jq -r '.keyVaultUri.value')
EH_FQDN=$(echo "$DEPLOY_OUTPUT"  | jq -r '.eventHubNamespaceFqdn.value')
FUNC_NAME=$(echo "$DEPLOY_OUTPUT" | jq -r '.functionAppName.value')
FUNC_PID=$(echo "$DEPLOY_OUTPUT"  | jq -r '.functionAppPrincipalId.value')

echo "OK: Infrastructure deployed:"
echo "   Key Vault : $KV_NAME"
echo "   Event Hub : $EH_FQDN"
echo "   Function  : $FUNC_NAME"

# 4. Inject secrets into Key Vault
echo "Writing secrets to Key Vault..."
az keyvault secret set --vault-name "$KV_NAME" --name "AZURE-OPENAI-KEY"   --value "$AZURE_OPENAI_KEY"   --output none
az keyvault secret set --vault-name "$KV_NAME" --name "GITHUB-PAT"         --value "$GITHUB_PAT"         --output none
az keyvault secret set --vault-name "$KV_NAME" --name "CODEX-ENDPOINT"     --value "$OPENAI_ENDPOINT"    --output none
az keyvault secret set --vault-name "$KV_NAME" --name "AZURE-DEVOPS-TOKEN" --value "$AZURE_DEVOPS_TOKEN" --output none
echo "OK: 4 secrets written to Key Vault (zero secrets in code)"

# 5. Deploy Azure Function
echo "Building and deploying CodexOrchestrator function..."
pushd functions/CodexOrchestrator > /dev/null
  dotnet publish -c Release -o ./publish --nologo -q
  zip -r ../../function.zip ./publish/* -q
popd > /dev/null

az functionapp deployment source config-zip \
  --resource-group "$RESOURCE_GROUP" \
  --name "$FUNC_NAME" \
  --src function.zip \
  --output none

rm -f function.zip
echo "OK: CodexOrchestrator deployed"

# 6. GitHub webhook → Event Hub
echo "Configuring GitHub webhook..."
GH_WEBHOOK=$(curl -s -X POST \
  -H "Authorization: Bearer $GITHUB_PAT" \
  -H "Accept: application/vnd.github+json" \
  -H "X-GitHub-Api-Version: 2022-11-28" \
  "https://api.github.com/repos/$GITHUB_REPO/hooks" \
  -d "{\"name\":\"web\",\"active\":true,\"events\":[\"push\",\"pull_request\",\"create\"],\"config\":{\"url\":\"https://$FUNC_NAME.azurewebsites.net/api/github-webhook\",\"content_type\":\"json\",\"insecure_ssl\":\"0\"}}")

WEBHOOK_ID=$(echo "$GH_WEBHOOK" | jq -r '.id // "error"')
if [[ "$WEBHOOK_ID" != "error" && "$WEBHOOK_ID" != "null" ]]; then
  echo "OK: GitHub webhook created (ID: $WEBHOOK_ID)"
else
  echo "WARN: GitHub webhook creation failed — add manually at https://github.com/$GITHUB_REPO/settings/hooks"
fi

# Summary
echo ""
echo "Bootstrap Complete!"
echo "  Resource Group : $RESOURCE_GROUP"
echo "  Key Vault      : $KV_NAME"
echo "  Event Hub      : $EH_FQDN"
echo "  Function App   : $FUNC_NAME"
echo "  GitHub Repo    : $GITHUB_REPO"
echo ""
echo "Next steps:"
echo "  1. Wire KV variable group in Azure DevOps → Pipelines → Library"
echo "  2. Create pipeline in Azure DevOps pointing to .azuredevops/azure-pipeline.yml"
echo "  3. Any git push now auto-runs: GitHub → Event Hub → Function → Codex → Auto PR"
echo "  4. Portal: https://portal.azure.com/#@$TENANT_ID/resource/subscriptions/$SUB_ID/resourceGroups/$RESOURCE_GROUP/overview"
