// @ts-check

/**
 * A sidebar category whose label links to a generated overview page of cards (one per page, using each
 * page's front-matter description).
 * @param {string} label
 * @param {string} slug
 * @param {string} description
 * @param {string[]} items
 * @param {boolean} [collapsed]
 * @returns {import('@docusaurus/plugin-content-docs').SidebarItemCategory}
 */
function section(label, slug, description, items, collapsed = false) {
  return {
    type: 'category',
    label,
    collapsed,
    link: {type: 'generated-index', slug: `/category/${slug}`, title: label, description},
    items,
  };
}

/** @type {import('@docusaurus/plugin-content-docs').SidebarsConfig} */
const sidebars = {
  docs: [
    section('Getting started', 'getting-started', 'Install the packages and write your first specification.', [
      'getting-started/overview',
      'getting-started/installation',
      'getting-started/quick-start',
    ]),
    section('Core concepts', 'core', 'Define a rule once, evaluate it, and combine small rules into bigger ones.', [
      'core/defining-specifications',
      'core/evaluating',
      'core/combining',
      'core/counting',
      'core/builder',
      'core/performance',
    ]),
    section('Building conditions', 'conditions', 'Ready-made conditions for properties, dates, related objects and run-time inputs.', [
      'conditions/properties',
      'conditions/dates-and-times',
      'conditions/conditional',
      'conditions/related-objects',
      'conditions/parameterized',
    ]),
    section('Explaining and analysing', 'explaining', 'Ask why an object failed, what would change the answer, and whether a rule makes sense.', [
      'explaining/named',
      'explaining/tracing',
      'explaining/counterfactuals',
      'explaining/time-travel',
      'explaining/describing',
      'explaining/logic-analysis',
      'explaining/simplifying-and-comparing',
      'explaining/diagnostics',
    ]),
    section('Rules and ranking', 'rules', 'Report every violation, score and rank objects, and run asynchronous checks.', [
      'rules/policies',
      'rules/scorecards',
      'rules/async',
    ]),
    section('Filters at run time', 'dynamic', 'Read filters from text or JSON, and write specifications back out.', [
      'dynamic/text-filters',
      'dynamic/json-rules',
      'dynamic/serializing',
    ]),
    section('Querying data', 'querying', 'Describe whole queries and run them in memory, in Entity Framework Core or through repositories.', [
      'querying/linq',
      'querying/query-specifications',
      'querying/paging',
      'querying/repositories',
      'querying/entity-framework-core',
      'querying/extending-evaluation',
      'querying/from-ardalis',
    ]),
    section('Guides', 'guides', 'Complete scenarios, testing, and fixes for common errors.', [
      'guides/examples',
      'guides/testing',
      'guides/troubleshooting',
    ]),
    section('Reference', 'reference', 'Every public type and member, how the library works, and the upgrade guide.', [
      'reference/api-core',
      'reference/api-entity-framework',
      'reference/how-it-works',
      'reference/upgrading-from-2x',
    ]),
  ],
};

export default sidebars;
