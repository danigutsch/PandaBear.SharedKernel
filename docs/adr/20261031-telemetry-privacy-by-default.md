# Telemetry privacy by default

Date: 2026-10-31. Status: accepted.

`SharedKernel.Observability` owns the OpenTelemetry registration that every host repeats: `AddObservability()` sets up redaction, service identity and runtime metrics. OpenTelemetry logs can carry formatted messages and scopes, which hold whatever values a log call interpolates. When privacy processing is a second call that each host must remember, a host that wires it by hand can override the shared defaults and let its own documentation drift from the code, so the package documentation describes defaults that the host does not run.

## Decision

- `AddObservability()` excludes formatted messages and scopes from OpenTelemetry logs and registers `LogRecordPrivacyProcessor` and `ActivityPrivacyProcessor` with the shared baseline.
- `AddTelemetryPrivacy(predicate)` stays and only adds host-owned private attribute names. Called on its own it applies the baseline too.
- The baseline is registered once however the two calls are combined or ordered. An internal policy object collects the host predicates and the processors read it when they run.
- Exporter selection, ASP.NET Core and other instrumentation, request filters, meter and source names, and the host's private-attribute policy stay in the host; `SharedKernel.Observability/AGENTS.md` keeps exporter wiring and application policy out of the package.

## Cost

- OTLP-bound logs of every host that calls `AddObservability()` carry no formatted messages or scopes, and sensitive attributes are removed. Other logging providers are unaffected.
- Hosts that wanted formatted messages or scopes in OpenTelemetry logs have no opt-out. None is known, and an opt-out would reopen the drift this record closes.
- Processors added after an exporter run behind it, so both methods are called before exporters are added; the XML documentation says so.
- No new package and no new dependency, direct or transitive.
