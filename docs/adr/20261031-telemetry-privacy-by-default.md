# Telemetry privacy by default

Date: 2026-10-31. Status: accepted.

`SharedKernel.Observability` owns the OpenTelemetry registration that every host repeats: `AddObservability()` (formerly `ConfigureOpenTelemetry()`) sets up redaction, service identity and runtime metrics. It used to enable formatted messages and scopes in OpenTelemetry logs and register no privacy processor. A host had to call `AddTelemetryPrivacy()` as well, and a host that wired it by hand could override the shared defaults and let its own documentation drift from the code. A live check in ViajantesTurismo found exactly that: the package documentation described the shared defaults while the host overrode them.

## Decision

- `AddObservability()` excludes formatted messages and scopes from OpenTelemetry logs and registers `LogRecordPrivacyProcessor` and `ActivityPrivacyProcessor` with the shared baseline.
- `AddTelemetryPrivacy(predicate)` stays and only adds host-owned private attribute names. Called on its own it applies the baseline too.
- The baseline is registered once however the two calls are combined or ordered. An internal policy object collects the host predicates and the processors read it when they run.
- Exporter selection, ASP.NET Core and other instrumentation, request filters, meter and source names, and the host's private-attribute policy stay in the host; `SharedKernel.Observability/AGENTS.md` keeps exporter wiring and application policy out of the package.

## Cost

- Behavior change for hosts that call only `AddObservability()`: OTLP-bound logs lose formatted messages and scopes, and sensitive attributes are removed. Other logging providers are unaffected. The package is prerelease.
- Hosts that wanted formatted messages or scopes in OpenTelemetry logs have no opt-out. None is known, and an opt-out would reopen the drift this record closes.
- Processors added after an exporter run behind it, so both methods are called before exporters are added; the XML documentation says so.
- No new package and no new dependency, direct or transitive.
