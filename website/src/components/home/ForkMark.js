import React from 'react';
import styles from './ForkMark.module.css';

/**
 * The brand mark at full size: one specification on the left, and the two places it runs on the right.
 * The colors match the two halves of the slogan beside it.
 */
export default function ForkMark() {
  return (
    <svg
      viewBox="0 0 480 420"
      className={styles.mark}
      role="img"
      aria-label="One specification branches into an in-memory check and a SQL query">
      <defs>
        <radialGradient id="fork-glow">
          <stop offset="0" stopColor="#8b5cf6" stopOpacity="0.6" />
          <stop offset="1" stopColor="#8b5cf6" stopOpacity="0" />
        </radialGradient>
      </defs>
      <circle cx="110" cy="200" r="200" fill="url(#fork-glow)" />

      <path className={styles.memory} d="M142 190C236 190 226 94 312 94" />
      <path className={styles.sql} d="M142 210C236 210 226 306 316 306" />
      <path className={styles.pulse} pathLength="100" d="M142 190C236 190 226 94 312 94" />
      <path className={styles.pulse} pathLength="100" d="M142 210C236 210 226 306 316 306" />

      <circle className={styles.halo} cx="110" cy="200" r="72" />
      <circle cx="110" cy="200" r="42" fill="#ffffff" />

      <g className={styles.memoryGlyph}>
        <rect x="332" y="54" width="80" height="80" rx="14" />
        <path d="M356 54V34M388 54V34M356 134V154M388 134V154M332 78H312M332 110H312M412 78H432M412 110H432" />
      </g>
      <g className={styles.sqlGlyph}>
        <path d="M328 272V340A44 18 0 0 0 416 340V272" />
        <ellipse cx="372" cy="272" rx="44" ry="18" />
        <path d="M328 306A44 18 0 0 0 416 306" />
      </g>

      <g className={styles.labels}>
        <text x="110" y="310" fill="#ffffff">
          specification
        </text>
        <text x="372" y="190" fill="#fbbf24">
          in memory
        </text>
        <text x="372" y="394" fill="#22d3ee">
          as SQL
        </text>
      </g>
    </svg>
  );
}
