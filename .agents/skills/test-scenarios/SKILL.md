---
name: test-scenarios
description: Use when writing, reviewing or simplifying a test in this repository, when a test body is long or repeats setup, or when asked to make tests more readable. Gives the Arrange, Act and Assert split, scenario objects, custom Should assertions and where each belongs.
license: See repository LICENSE.txt
---

# Write readable tests with scenario objects

The rules are in [Test guidelines](../../../docs/TEST_GUIDELINES.md#scenario-objects). This skill gives the order of
the steps. It does not restate the rules.

## 1. Read before you change

- Read the test file, the scenario or helper classes beside it, and the `Should*` methods it already uses.
- Prefer an existing scenario object, state or assertion over a new one. Name a new one after what it describes.

## 2. Split the test by phase

1. **Arrange**: move repeated setup into a scenario object with a named starting state. Keep in the test only what makes
   this case differ.
2. **Act**: one call that names the operation under test and returns one named result. Never move the act into the
   scenario together with its assertions.
3. **Assert**: replace a repeated group of checks on one result with a `Should*` method on the result or domain type.
   Add it only when a second test needs it.

## 3. Place each part

- Generic to command-line tools, lifetimes or fakes: `SharedKernel.Testing` or `SharedKernel.Testing.Assertions`.
- Specific to one component: the test project that uses it, next to its tests.
- Specific to a consuming application: the application repository, never here.

## 4. Check

- Every test keeps `// Arrange`, `// Act` and `// Assert` in order (`SKTEST007`, `SKTEST027`).
- A custom assertion takes `userMessage` as the guidelines state.
- Build and run the whole test project, not one test, before the conversion is called done. A conversion must not
  change what a test proves: when a check disappears into a helper, the helper keeps it.
