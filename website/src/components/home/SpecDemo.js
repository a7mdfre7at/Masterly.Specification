import React, {useState} from 'react';
import clsx from 'clsx';
import CodeBlock from '@theme/CodeBlock';
import styles from './SpecDemo.module.css';

// The code and every output below were copied from a real run of the library.
const code = `ISpecification<Customer> canPreorder = isActive & isPremium;

Console.WriteLine(canPreorder.Trace(customer));
Console.WriteLine(canPreorder.HowToSatisfy(customer));`;

const changes = {
  'true,true': 'No change needed.',
  'true,false': '- IsPremium: false -> true',
  'false,true': '- IsActive: false -> true',
  'false,false': '- IsActive: false -> true, IsPremium: false -> true',
};

function Verdict({pass}) {
  return <span className={pass ? styles.pass : styles.fail}>[{pass ? 'PASS' : 'FAIL'}]</span>;
}

function Toggle({label, on, onChange, tone}) {
  return (
    <button type="button" role="switch" aria-checked={on} className={clsx(styles.toggle, styles[tone])} onClick={() => onChange(!on)}>
      <span className={styles.track} aria-hidden="true">
        <span className={styles.thumb} />
      </span>
      <code>{label}</code>
      <span className={styles.value}>{String(on)}</span>
    </button>
  );
}

/**
 * Two conditions as overlapping shapes: the part they share lights up when a customer satisfies both.
 */
export default function SpecDemo() {
  const [active, setActive] = useState(true);
  const [premium, setPremium] = useState(false);
  const both = active && premium;

  return (
    <div className={styles.demo}>
      <div className={styles.stage}>
        <svg viewBox="70 70 372 372" className={styles.mark} aria-hidden="true">
          <circle cx="216" cy="216" r="132" className={clsx(styles.circle, active && styles.on)} />
          <rect x="188" y="188" width="240" height="240" rx="30" className={clsx(styles.square, premium && styles.on)} />
          <path
            className={clsx(styles.both, both && styles.on)}
            d="M188 345V218A30 30 0 0 1 218 188H345A132 132 0 0 1 188 345Z"
          />
          <path className={clsx(styles.check, both && styles.on)} pathLength="1" d="M222 265L250 293L305 233" />
        </svg>
        <div className={styles.toggles}>
          <span className={styles.togglesLabel}>The customer</span>
          <Toggle label="IsActive" on={active} onChange={setActive} tone="green" />
          <Toggle label="IsPremium" on={premium} onChange={setPremium} tone="pink" />
        </div>
      </div>
      <CodeBlock language="csharp" className={styles.code}>
        {code}
      </CodeBlock>
      <pre className={styles.output} aria-live="polite">
        <Verdict pass={both} /> AND{'\n'}
        {'|-- '}
        <Verdict pass={active} /> isActive: IsActive {'  '}(IsActive = {String(active)}){'\n'}
        {'`-- '}
        <Verdict pass={premium} /> isPremium: IsPremium {'  '}(IsPremium = {String(premium)}){'\n'}
        {changes[`${active},${premium}`]}
      </pre>
    </div>
  );
}
