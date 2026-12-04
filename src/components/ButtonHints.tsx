export type Hint = [btn: 'A' | 'B' | 'X' | 'Y' | 'LB' | 'RB' | '☰', label: string];

export function ButtonHints({ hints, left }: { hints: Hint[]; left?: React.ReactNode }) {
  return (
    <footer className="hints">
      <div className="hints-left">{left}</div>
      <div className="hints-right">
        {hints.map(([b, l]) => (
          <span key={b + l} className="hint">
            <span className={`btn-glyph btn-${b.toLowerCase()}`}>{b}</span>
            {l}
          </span>
        ))}
      </div>
    </footer>
  );
}
