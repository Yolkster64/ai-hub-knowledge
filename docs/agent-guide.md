# Agent Developer Guide — AI Hub Knowledge Hub

Every agent in this platform follows the same contract:
**Pull goals from GitHub → Execute with Codex → Push knowledge back → Notify peers via Event Hub.**

---

## Agent Lifecycle

```
Startup
  |
  v
sync_goals()          <- pulls goals/registry.json from GitHub
  |
  v
for each goal where status == "in_progress":
  |
  +-- execute_goal()  <- calls Azure OpenAI (key from Key Vault)
  |
  +-- share_knowledge() <- git commit to knowledge/{agent}/ in this repo
  |
  +-- emit_event()    <- EventHub notification -> all other agents wake up
  |
  v
Wait for next Event Hub trigger (or timer, or GitHub webhook)
```

---

## Shared Context Every Agent Gets

When an agent calls `sync_goals()`, it also receives `sharedContext` from the registry:

| Context Key | Path in Repo | What It Contains |
|---|---|---|
| `codePatterns` | `shared/patterns/` | Common code patterns flagged/approved by CodexReviewer |
| `securityRules` | `shared/security/` | OWASP rules, CVE watchlist, banned APIs from SecurityScanner |
| `testTemplates` | `shared/tests/` | Reusable test templates from TestWriter |
| `infraTemplates` | `shared/infra/` | Approved Bicep modules from InfraBot |
| `openApiSpecs` | `shared/specs/` | OpenAPI specs maintained by DocGen |
| `runbooks` | `shared/runbooks/` | Operational runbooks for all deployed functions |

---

## Goal Priority Levels

| Priority | Label | SLA | Example |
|---|---|---|---|
| P0 | Critical | Fix immediately, block merge | Hardcoded secret detected |
| P1 | High | Fix within 1 pipeline run | Test coverage dropped below 80% |
| P2 | Medium | Fix within 1 week | Build time over 5 minutes |
| P3 | Backlog | Fix when capacity allows | Add FinOps tags to resources |

---

## Building a New Agent (5 steps)

### 1. Register in goals/registry.json

```json
"YourAgentName": {
  "goals": [
    {
      "id": "YA-001",
      "priority": "P1",
      "description": "What your agent achieves",
      "metric": "How success is measured (quantifiable)",
      "status": "in_progress",
      "progress": 0.0,
      "assignedRepos": ["repo-a", "repo-b"]
    }
  ],
  "knowledgeBase": "knowledge/your-agent-name/",
  "syncInterval": "on_every_push",
  "model": "gpt-4o",
  "azureEndpoint": "@Microsoft.KeyVault(SecretUri=...CODEX-ENDPOINT...)"
}
```

### 2. Create your knowledge folder

```bash
mkdir -p knowledge/your-agent-name
echo "# YourAgent Knowledge Base" > knowledge/your-agent-name/README.md
git add knowledge/your-agent-name/
git commit -m "feat: register YourAgent in AI Hub"
git push
```

### 3. Add Azure Function trigger

Copy `functions/CodexOrchestrator/CodexOrchestratorFunction.cs` and change:
- `consumerGroup` to `"your-agent-name"`
- Implement `ExecuteGoalAsync()` with your agent's specific logic
- Output goes to `knowledge/{agent}/` via GitHub commit

### 4. Add consumer group to Event Hub (Bicep)

In `infra/main.bicep`, add:
```bicep
resource cgYourAgent 'Microsoft.EventHub/namespaces/eventhubs/consumergroups@2024-01-01' = {
  parent: hubCodePush
  name: 'your-agent-name'
}
```

### 5. Push — KnowledgeSyncer does the rest

On next KnowledgeSyncer run, it discovers the new agent, adds it to its broadcast list, and starts routing relevant events to your new consumer group automatically.

---

## Knowledge Artifact Schema

Every file pushed to `knowledge/{agent}/` should follow this schema:

```json
{
  "agent": "CodexReviewer",
  "version": "2026-07-07T09:42:00Z",
  "goalId": "CR-001",
  "artifactType": "pattern | finding | metric | report",
  "confidence": 0.94,
  "repoContext": "auth-service",
  "content": { },
  "usefulFor": ["SecurityScanner", "TestWriter"],
  "expiresAt": "2026-08-07T00:00:00Z"
}
```

The `usefulFor` array tells KnowledgeSyncer which other agents should receive a notification when this artifact is pushed.

---

## Repo Structure

```
ai-hub-knowledge/
  goals/
    registry.json          <- single source of truth for all 8 agents
  knowledge/
    codex-reviewer/        <- CodexReviewer outputs
    pipeline-orchestrator/ <- PipelineOrchestrator outputs
    security-scanner/      <- SecurityScanner outputs
    doc-gen/               <- DocGen outputs
    test-writer/           <- TestWriter outputs
    infra-bot/             <- InfraBot outputs
    dependency-manager/    <- DependencyManager outputs
    knowledge-syncer/      <- KnowledgeSyncer outputs
  shared/
    patterns/              <- cross-agent code patterns
    security/              <- shared security rules
    tests/                 <- shared test templates
    infra/                 <- shared Bicep modules
    specs/                 <- OpenAPI specs
    runbooks/              <- operational runbooks
  infra/
    main.bicep             <- full Azure IaC
  functions/
    CodexOrchestrator/     <- .NET 8 Event Hub trigger function
  scripts/
    bootstrap.sh           <- one-shot deploy script
  .azuredevops/
    azure-pipeline.yml     <- 6-stage Azure DevOps pipeline
  .github/
    workflows/
      codex-agent.yml      <- GitHub Actions OIDC workflow
  docs/
    agent-guide.md         <- this file
  README.md
```

---

## Security Model

- **Zero secrets in code** — all credentials live in Azure Key Vault
- **Managed Identity** — Function App reads KV via SystemAssigned identity (no passwords)
- **OIDC Federated Auth** — GitHub Actions authenticates to Azure without stored credentials
- **RBAC only** — Key Vault Secrets User, Event Hubs Data Receiver/Sender, Storage Blob Owner
- **GitLeaks on every PR** — CodexReviewer blocks any hardcoded secret before merge

---

*Generated by Azure Codex Pipeline Framework | Yolkster64/ai-hub-knowledge*
