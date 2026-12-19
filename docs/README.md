# Masterly.Specification documentation

These pages are also published as a website: [a7mdfre7at.github.io/Masterly.Specification](https://a7mdfre7at.github.io/Masterly.Specification/).

New here? Read the [overview](getting-started/overview.md), then the [quick start](getting-started/quick-start.md).

## Getting started

Install the packages and write your first specification.

- [Overview](getting-started/overview.md)
- [Installation](getting-started/installation.md)
- [Quick start](getting-started/quick-start.md)

## Core concepts

Define a rule once, evaluate it, and combine small rules into bigger ones.

- [Defining specifications](core/defining-specifications.md)
- [Evaluating specifications](core/evaluating.md)
- [Combining specifications](core/combining.md)
- [Counting: all, any, at least, exactly](core/counting.md)
- [The fluent builder](core/builder.md)
- [Performance and caching](core/performance.md)

## Building conditions

Ready-made conditions for properties, dates, related objects and run-time inputs.

- [Property conditions](conditions/properties.md)
- [Dates and times](conditions/dates-and-times.md)
- [Conditional rules](conditions/conditional.md)
- [Related objects](conditions/related-objects.md)
- [Parameterized specifications](conditions/parameterized.md)

## Explaining and analysing

Ask why an object failed, what would change the answer, and whether a rule makes sense.

- [Named specifications](explaining/named.md)
- [Tracing](explaining/tracing.md)
- [Counterfactuals](explaining/counterfactuals.md)
- [Time travel](explaining/time-travel.md)
- [Describing and visualizing](explaining/describing.md)
- [Logic analysis](explaining/logic-analysis.md)
- [Simplifying and comparing](explaining/simplifying-and-comparing.md)
- [Explain and Evaluate](explaining/diagnostics.md)

## Rules and ranking

Report every violation, score and rank objects, and run asynchronous checks.

- [Policies](rules/policies.md)
- [Scorecards](rules/scorecards.md)
- [Async specifications](rules/async.md)

## Filters at run time

Read filters from text or JSON, and write specifications back out.

- [Text filters](dynamic/text-filters.md)
- [JSON rules](dynamic/json-rules.md)
- [Serializing specifications](dynamic/serializing.md)

## Querying data

Describe whole queries and run them in memory, in Entity Framework Core or through repositories.

- [LINQ integration](querying/linq.md)
- [Query specifications](querying/query-specifications.md)
- [Paging](querying/paging.md)
- [Repositories](querying/repositories.md)
- [Entity Framework Core](querying/entity-framework-core.md)
- [Extending evaluation](querying/extending-evaluation.md)
- [Coming from Ardalis.Specification](querying/from-ardalis.md)

## Guides

Complete scenarios, testing, and fixes for common errors.

- [Examples](guides/examples.md)
- [Testing specifications](guides/testing.md)
- [Troubleshooting](guides/troubleshooting.md)

## Reference

Every public type and member, how the library works, and the upgrade guide.

- [API: core package](reference/api-core.md)
- [API: Entity Framework Core package](reference/api-entity-framework.md)
- [How it works](reference/how-it-works.md)
- [Upgrading from 2.x](reference/upgrading-from-2x.md)
