# Monado Startup & Sign-In Visual Experience

A presentation-only .NET 8 slice (`src/MonadoStartup`) implementing the Monado
startup/sign-in flow for the governed GUI surface: themes, animation timing,
readiness and account-link display states, accessible profile selection, and
handoff into the Control Center.

## Flow

```
Splash
  → CheckingReadiness ↔ ReadinessBlocked   (non-privileged probes, display only)
  → ProfileSelection                        (keyboard-navigable, screen-reader announcements)
  → AccountLinkReview                       (read-only link status; link/repair = broker request)
  → HandoffToControlCenter                  (typed HandoffContext, no secrets)
```

`StartupStateMachine` sequences these phases, rejects out-of-order operations,
and records every transition with the session correlation ID as an evidence
trail.

## Components

| Component | Purpose |
|---|---|
| `StartupStateMachine` | Phase sequencing, transition log, handoff production |
| `ReadinessItem` / `ReadinessAggregator` | Display-only readiness probes; Blocked > Pending > Degraded > Ready |
| `ProfileSelectionModel` / `OperatorProfile` | Wrapping keyboard navigation, automation IDs, screen-reader announcements |
| `AccountLinkState` | Display states: NotLinked, LinkPending, Linked, LinkError |
| `BrokerRequest` | The only mutation vector: correlation ID, approval class, evidence link; factory rejects secret-like payload keys |
| `ThemeTokens` | Light / Dark / HighContrast token sets |
| `MotionSettings` | Animation timings; reduced-motion collapses all durations to zero |
| `HandoffContext` | Secret-free value passed to the Control Center shell |

## Safety boundaries (non-goals)

This slice must not, and structurally cannot:

- capture, store, or forward credentials or connector secrets
  (`BrokerRequest.Create` rejects payload keys resembling secret material);
- replace the Windows Credential Provider or Winlogon;
- change boot configuration, write disks, create recovery media, or install services;
- perform Azure apply operations.

Any desired mutation (e.g. linking an account) is expressed as a typed
`BrokerRequest` carrying a correlation ID, approval class, and evidence link,
to be handled by the governed broker with its own approval flow.

Ownership boundaries: JOH-30 owns the GUI framework shell, JOH-31 the USB
Wizard, JOH-14 boot-security recovery, and JOH-36 cloud activation.

## Build and test

```bash
dotnet test tests/MonadoStartup.Tests
```

CI runs the same command on every push/PR touching this slice
(`.github/workflows/monado-startup-ci.yml`).
