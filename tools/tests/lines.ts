/** Sets of line numbers, as text: "3-9,14". */
export function ranges(lines: Iterable<number>): string {
  const all = [...new Set(lines)].sort((a, b) => a - b);
  const out: string[] = [];
  for (let i = 0; i < all.length; ) {
    let j = i;
    while (all[j + 1] === all[j] + 1) j++;
    out.push(i === j ? `${all[i]}` : `${all[i]}-${all[j]}`);
    i = j + 1;
  }
  return out.join(',');
}

export const spans = (text: string): Array<[number, number]> => (text ? text.split(',').map((r) => { const [a, b] = r.split('-').map(Number); return [a, b ?? a]; }) : []);
export const within = (text: string, from: number, to: number) => spans(text).some(([a, b]) => a <= to && b >= from);
