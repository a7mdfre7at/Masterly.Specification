import React from 'react';
import clsx from 'clsx';
import Link from '@docusaurus/Link';
import useDocusaurusContext from '@docusaurus/useDocusaurusContext';
import Layout from '@theme/Layout';
import Heading from '@theme/Heading';
import CodeBlock from '@theme/CodeBlock';
import Tabs from '@theme/Tabs';
import TabItem from '@theme/TabItem';
import Icon from '@site/src/components/home/Icon';
import CopyCommand from '@site/src/components/home/CopyCommand';
import ForkMark from '@site/src/components/home/ForkMark';
import SpecDemo from '@site/src/components/home/SpecDemo';
import styles from './index.module.css';

// Every sample compiles against the library, and every result was copied from a real run.
const uses = [
  {
    value: 'check',
    label: 'Check an object',
    to: '/docs/core/evaluating',
    caption: 'The specification is compiled once and reused.',
    code: `bool allowed = canPreorder.IsSatisfiedBy(customer);`,
    result: 'False',
  },
  {
    value: 'query',
    label: 'Query a database',
    to: '/docs/querying/entity-framework-core',
    caption: 'The same object becomes SQL through Entity Framework Core.',
    code: `List<Customer> customers = await db.Customers
    .Where(canPreorder)
    .ToListAsync();`,
    language: 'sql',
    result: `SELECT "c"."Id", "c"."Age", "c"."Email", "c"."IsActive", "c"."IsPremium", "c"."Name", "c"."TrialEnds"
FROM "Customers" AS "c"
WHERE "c"."IsActive" AND "c"."IsPremium"`,
  },
  {
    value: 'enforce',
    label: 'Enforce a policy',
    to: '/docs/rules/policies',
    caption: 'A policy reports every violation at once, with a code, a message and a severity.',
    code: `Policy<Customer> policy = Policy.For<Customer>("Preorder")
    .Require(isActive, "The account is closed.", "CUSTOMER.INACTIVE")
    .Warn(isPremium, "Ships after premium orders.", "CUSTOMER.STANDARD");

Console.WriteLine(policy.Evaluate(customer));`,
    result: `Policy 'Preorder' not satisfied:
  - [Error] CUSTOMER.INACTIVE: The account is closed.
  - [Warning] CUSTOMER.STANDARD: Ships after premium orders.`,
  },
  {
    value: 'store',
    label: 'Store it as text',
    to: '/docs/dynamic/serializing',
    caption: 'Write a specification out as text or JSON, and read one back from a user or a settings file.',
    code: `string filter = canPreorder.ToFilterString();
ISpecification<Customer> restored = Spec.Parse<Customer>(filter);`,
    result: 'IsActive == true and IsPremium == true',
  },
];

// The same two conditions and their combination, written in each style.
const classStyle = `public class ActiveCustomer : Specification<Customer>
{
    public override Expression<Func<Customer, bool>>
        ToExpression() => c => c.IsActive;
}

public class PremiumCustomer : Specification<Customer>
{
    public override Expression<Func<Customer, bool>>
        ToExpression() => c => c.IsPremium;
}`;

const classUse = `ISpecification<Customer> canPreorder =
    new ActiveCustomer() & new PremiumCustomer();`;

const fluentStyle = `ISpecification<Customer> isActive =
    Spec.Where<Customer>(c => c.IsActive);

ISpecification<Customer> isPremium =
    Spec.Where<Customer>(c => c.IsPremium);

ISpecification<Customer> canPreorder = isActive & isPremium;

// or in one chain
ISpecification<Customer> sameRule = Spec.For<Customer>()
    .Where(c => c.IsActive)
    .And(c => c.IsPremium)
    .Build();`;

const questions = [
  {question: 'Which rows match?', api: 'db.Customers.Where(spec)', to: '/docs/querying/linq'},
  {question: 'Why did this one fail?', api: 'spec.Trace(customer)', to: '/docs/explaining/tracing'},
  {question: 'What would make it pass?', api: 'spec.HowToSatisfy(customer)', to: '/docs/explaining/counterfactuals'},
  {question: 'When will the answer change?', api: 'spec.NextChange(customer, window)', to: '/docs/explaining/time-travel'},
  {question: 'Can this condition ever be true?', api: 'spec.Analyze()', to: '/docs/explaining/logic-analysis'},
  {question: 'Are these two conditions the same?', api: 'first.IsEquivalentTo(second)', to: '/docs/explaining/logic-analysis'},
  {question: 'Which conditions failed?', api: 'policy.Evaluate(customer)', to: '/docs/rules/policies'},
  {question: 'Who comes first?', api: 'scorecard.Rank(customers)', to: '/docs/rules/scorecards'},
  {question: 'What did the user filter by?', api: 'Spec.Parse<Customer>(text)', to: '/docs/dynamic/text-filters'},
];

const packages = [
  {
    name: 'Masterly.Specification',
    text: 'Specifications, operators, builders, traces, analysis, policies, scorecards, text and JSON filters, query specifications and an in-memory repository.',
    to: '/docs/getting-started/overview',
  },
  {
    name: 'Masterly.Specification.EntityFrameworkCore',
    text: 'Applies query specifications to a DbSet: LIKE search, includes, tracking, split queries and paging, with ready-made repositories.',
    to: '/docs/querying/entity-framework-core',
  },
];

function Hero() {
  return (
    <header className={styles.hero}>
      <div className={clsx('container', styles.heroGrid)}>
        <div className={styles.heroCopy}>
          <Heading as="h1" className={styles.heroTitle}>
            <span className={styles.once}>Say it once.</span> <span className={styles.anywhere}>Query anywhere.</span>
          </Heading>
          <p className={styles.heroLead}>
            Write a condition such as “is active” once, as a named object. Combine conditions with <code>&</code>, <code>|</code>{' '}
            and <code>!</code>. Then use the same object to check an instance, query the database, and explain the answer.
          </p>
          <div className={styles.heroActions}>
            <Link className={clsx('button button--primary button--lg', styles.primaryButton)} to="/docs/getting-started/quick-start">
              Get started
            </Link>
            <Link className={clsx('button button--lg', styles.secondaryButton)} to="/docs/getting-started/overview">
              Read the docs
            </Link>
          </div>
          <CopyCommand command="dotnet add package Masterly.Specification" className={styles.heroInstall} />
        </div>
        <ForkMark />
      </div>
    </header>
  );
}

function Styles() {
  return (
    <section className={styles.section}>
      <div className="container">
        <div className={styles.sectionHeader}>
          <Heading as="h2" className={styles.sectionTitle}>
            Write it as a class, or inline
          </Heading>
          <p className={styles.sectionLead}>
            Both give you the same kind of object, so every feature works with either and you can mix them.
          </p>
        </div>
        <div className={styles.styles}>
          <div>
            <Heading as="h3" className={styles.styleName}>
              A class that inherits <code>Specification&lt;T&gt;</code>
            </Heading>
            <p className={styles.styleText}>
              For conditions with a name in your business. Share them across services and test each one on its own.
            </p>
            <CodeBlock language="csharp">{classStyle}</CodeBlock>
            <CodeBlock language="csharp">{classUse}</CodeBlock>
            <Link to="/docs/core/defining-specifications">Defining specifications</Link>
          </div>
          <div>
            <Heading as="h3" className={styles.styleName}>
              The fluent API
            </Heading>
            <p className={styles.styleText}>
              For conditions used in one place, or assembled at run time from what a user filled in.
            </p>
            <CodeBlock language="csharp">{fluentStyle}</CodeBlock>
            <Link to="/docs/core/builder">Fluent builder</Link>
          </div>
        </div>
      </div>
    </section>
  );
}

function Demo() {
  return (
    <section className={clsx(styles.section, styles.sectionAlt)}>
      <div className={clsx('container', styles.demoGrid)}>
        <div>
          <Heading as="h2" className={styles.sectionTitle}>
            It tells you why, and what to change
          </Heading>
          <p className={styles.sectionLead}>
            Switch the two values. <code>Trace</code> shows which condition failed, and <code>HowToSatisfy</code> finds the
            smallest change that would make the customer pass.
          </p>
        </div>
        <SpecDemo />
      </div>
    </section>
  );
}

function Uses() {
  return (
    <section className={styles.section}>
      <div className="container">
        <div className={styles.sectionHeader}>
          <Heading as="h2" className={styles.sectionTitle}>
            One specification, every job
          </Heading>
          <p className={styles.sectionLead}>
            Every tab uses the same <code>canPreorder</code> specification, or the two it is made of. Nothing is written twice.
          </p>
        </div>
        <Tabs className={styles.tabs}>
          {uses.map((use) => (
            <TabItem key={use.value} value={use.value} label={use.label}>
              <p className={styles.tabCaption}>
                {use.caption} <Link to={use.to}>Read the guide</Link>
              </p>
              <div className={styles.pair}>
                <CodeBlock language="csharp" title="C#">
                  {use.code}
                </CodeBlock>
                <CodeBlock language={use.language ?? 'text'} title={use.language === 'sql' ? 'SQL sent (SQLite)' : 'Result'}>
                  {use.result}
                </CodeBlock>
              </div>
            </TabItem>
          ))}
        </Tabs>
      </div>
    </section>
  );
}

function Questions() {
  return (
    <section className={clsx(styles.section, styles.sectionAlt)}>
      <div className={clsx('container', styles.questionsGrid)}>
        <div>
          <Heading as="h2" className={styles.sectionTitle}>
            Ask a specification anything
          </Heading>
          <p className={styles.sectionLead}>
            A specification is an expression the library can read, not a black box. That is why it can answer more than
            true or false.
          </p>
        </div>
        <ul className={styles.questions}>
          {questions.map((item) => (
            <li key={item.question}>
              <Link to={item.to} className={styles.question}>
                <span>{item.question}</span>
                <code>{item.api}</code>
                <Icon name="arrowRight" size={16} />
              </Link>
            </li>
          ))}
        </ul>
      </div>
    </section>
  );
}

function Packages() {
  const {siteConfig} = useDocusaurusContext();
  return (
    <section className={styles.section}>
      <div className="container">
        <div className={styles.sectionHeader}>
          <Heading as="h2" className={styles.sectionTitle}>
            Two packages
          </Heading>
          <p className={styles.sectionLead}>
            Both are at version {siteConfig.customFields.packageVersion}, MIT licensed, and target .NET 8, .NET 10 and .NET 11.
          </p>
        </div>
        <div className={styles.packages}>
          {packages.map((pkg) => (
            <div key={pkg.name} className={styles.package}>
              <Heading as="h3" className={styles.packageName}>
                <Link to={pkg.to}>{pkg.name}</Link>
              </Heading>
              <p>{pkg.text}</p>
              <CopyCommand command={`dotnet add package ${pkg.name}`} />
            </div>
          ))}
        </div>
      </div>
    </section>
  );
}

export default function Home() {
  return (
    <Layout description="The specification pattern for .NET: small named conditions that combine into one LINQ expression, run in memory or as SQL, and explain their answers.">
      <Hero />
      <main>
        <Styles />
        <Demo />
        <Uses />
        <Questions />
        <Packages />
      </main>
    </Layout>
  );
}
