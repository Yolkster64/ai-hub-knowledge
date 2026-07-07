// Azure Codex Pipeline Framework — Infrastructure as Code
// Bicep: Key Vault + Event Hub + Azure Functions (Flex Consumption)
// Managed Identity — zero connection strings, zero secrets in code

targetScope = 'resourceGroup'

@description('Short prefix for all resource names')
param prefix string = 'codex'

@description('Azure region for all resources')
param location string = resourceGroup().location

@description('GitHub repo (owner/repo)')
param githubRepo string = 'Yolkster64/ai-hub-knowledge'

@description('Azure OpenAI endpoint URL')
param openAiEndpoint string = 'https://YOUR-RESOURCE.openai.azure.com/'

@description('Tags applied to all resources')
param tags object = {
  environment: 'production'
  project: 'codex-pipeline-framework'
  managedBy: 'bicep'
}

var suffix = uniqueString(resourceGroup().id)
var kvName = '${prefix}-kv-${suffix}'
var ehNsName = '${prefix}-evhns-${suffix}'
var funcName = '${prefix}-orchestrator'
var storName = '${prefix}stor${suffix}'
var appInsightsName = '${prefix}-appi'
var logWorkspaceName = '${prefix}-law'

resource logWorkspace 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: logWorkspaceName
  location: location
  tags: tags
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 30
  }
}

resource appInsights 'Microsoft.Insights/components@2020-02-02' = {
  name: appInsightsName
  location: location
  tags: tags
  kind: 'web'
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: logWorkspace.id
    RetentionInDays: 30
  }
}

resource storage 'Microsoft.Storage/storageAccounts@2023-05-01' = {
  name: storName
  location: location
  tags: tags
  sku: { name: 'Standard_LRS' }
  kind: 'StorageV2'
  properties: {
    minimumTlsVersion: 'TLS1_2'
    allowBlobPublicAccess: false
    supportsHttpsTrafficOnly: true
  }
}

resource blobService 'Microsoft.Storage/storageAccounts/blobServices@2023-05-01' = {
  parent: storage
  name: 'default'
}

resource deployContainer 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' = {
  parent: blobService
  name: 'function-releases'
  properties: { publicAccess: 'None' }
}

resource keyVault 'Microsoft.KeyVault/vaults@2023-07-01' = {
  name: kvName
  location: location
  tags: tags
  properties: {
    sku: { family: 'A', name: 'standard' }
    tenantId: subscription().tenantId
    enableRbacAuthorization: true
    enableSoftDelete: true
    softDeleteRetentionInDays: 90
    enablePurgeProtection: true
    publicNetworkAccess: 'Enabled'
    networkAcls: {
      defaultAction: 'Allow'
      bypass: 'AzureServices'
    }
  }
}

resource secretOpenAiKey 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: keyVault
  name: 'AZURE-OPENAI-KEY'
  properties: { value: 'REPLACE_ME_azure_openai_key' }
}

resource secretGithubPat 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: keyVault
  name: 'GITHUB-PAT'
  properties: { value: 'REPLACE_ME_github_pat' }
}

resource secretCodexEndpoint 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: keyVault
  name: 'CODEX-ENDPOINT'
  properties: { value: openAiEndpoint }
}

resource secretDevOpsToken 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: keyVault
  name: 'AZURE-DEVOPS-TOKEN'
  properties: { value: 'REPLACE_ME_devops_pat' }
}

resource eventHubNamespace 'Microsoft.EventHub/namespaces@2024-01-01' = {
  name: ehNsName
  location: location
  tags: tags
  sku: { name: 'Standard', tier: 'Standard', capacity: 2 }
  properties: {
    minimumTlsVersion: '1.2'
    isAutoInflateEnabled: true
    maximumThroughputUnits: 10
  }
}

resource hubCodePush 'Microsoft.EventHub/namespaces/eventhubs@2024-01-01' = {
  parent: eventHubNamespace
  name: 'code-push-events'
  properties: {
    partitionCount: 32
    messageRetentionInDays: 7
  }
}

resource cgCodex 'Microsoft.EventHub/namespaces/eventhubs/consumergroups@2024-01-01' = {
  parent: hubCodePush
  name: 'codex-agent'
}

resource hubPipelineEvents 'Microsoft.EventHub/namespaces/eventhubs@2024-01-01' = {
  parent: eventHubNamespace
  name: 'pipeline-events'
  properties: {
    partitionCount: 16
    messageRetentionInDays: 3
  }
}

resource funcApp 'Microsoft.Web/sites@2024-04-01' = {
  name: funcName
  location: location
  tags: tags
  kind: 'functionapp,linux'
  identity: { type: 'SystemAssigned' }
  properties: {
    functionAppConfig: {
      deployment: {
        storage: {
          type: 'blobContainer'
          value: '${storage.properties.primaryEndpoints.blob}${deployContainer.name}'
          authentication: { type: 'SystemAssignedIdentity' }
        }
      }
      runtime: { name: 'dotnet-isolated', version: '8.0' }
      scaleAndConcurrency: { maximumInstanceCount: 100, instanceMemoryMB: 2048 }
    }
    siteConfig: {
      appSettings: [
        { name: 'APPLICATIONINSIGHTS_CONNECTION_STRING', value: appInsights.properties.ConnectionString }
        { name: 'AZURE_OPENAI_KEY', value: '@Microsoft.KeyVault(VaultName=${kvName};SecretName=AZURE-OPENAI-KEY)' }
        { name: 'GITHUB_PAT', value: '@Microsoft.KeyVault(VaultName=${kvName};SecretName=GITHUB-PAT)' }
        { name: 'CODEX_ENDPOINT', value: '@Microsoft.KeyVault(VaultName=${kvName};SecretName=CODEX-ENDPOINT)' }
        { name: 'DEVOPS_TOKEN', value: '@Microsoft.KeyVault(VaultName=${kvName};SecretName=AZURE-DEVOPS-TOKEN)' }
        { name: 'EventHubConnection__fullyQualifiedNamespace', value: '${eventHubNamespace.name}.servicebus.windows.net' }
        { name: 'EventHubConnection__credential', value: 'managedidentity' }
        { name: 'EVENTHUB_NAME', value: 'code-push-events' }
        { name: 'EVENTHUB_CONSUMER_GROUP', value: 'codex-agent' }
        { name: 'GITHUB_REPO', value: githubRepo }
        { name: 'CODEX_MODEL', value: 'gpt-4o' }
        { name: 'AzureWebJobsStorage__accountName', value: storage.name }
        { name: 'AzureWebJobsStorage__credential', value: 'managedidentity' }
      ]
    }
  }
}

resource rbacKvSecretsUser 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: keyVault
  name: guid(keyVault.id, funcApp.id, 'KVSecretsUser')
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '4633458b-17de-408a-b874-0445c86b69e6')
    principalId: funcApp.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

resource rbacEhReceiver 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: eventHubNamespace
  name: guid(eventHubNamespace.id, funcApp.id, 'EHDataReceiver')
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', 'a638d3c7-ab3a-418d-83e6-5f17a39d4fde')
    principalId: funcApp.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

resource rbacEhSender 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: eventHubNamespace
  name: guid(eventHubNamespace.id, funcApp.id, 'EHDataSender')
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '2b629674-e913-4c01-ae53-ef4638d8f975')
    principalId: funcApp.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

resource rbacStorageOwner 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: storage
  name: guid(storage.id, funcApp.id, 'StorageBlobOwner')
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', 'b7e6dc6d-f1e8-4753-8033-0f276bb0955b')
    principalId: funcApp.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

output keyVaultName string = keyVault.name
output keyVaultUri string = keyVault.properties.vaultUri
output eventHubNamespaceName string = eventHubNamespace.name
output eventHubNamespaceFqdn string = '${eventHubNamespace.name}.servicebus.windows.net'
output functionAppName string = funcApp.name
output functionAppPrincipalId string = funcApp.identity.principalId
output storageAccountName string = storage.name
output appInsightsConnectionString string = appInsights.properties.ConnectionString
