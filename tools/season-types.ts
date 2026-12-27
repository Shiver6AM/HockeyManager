/**
 * The C# types for a league document, generated from sim-core's TypeScript ones.
 *
 *   npm run season:types              write season/core/Model/League.g.cs, and the names players and teams get (Names.g.cs)
 *   npm run season:types -- --check   fail if the file is out of date
 *
 * Everything reachable from `League` in types.ts becomes a class that reads and writes itself:
 *   number -> double (JavaScript has no other kind, and an int would divide differently)
 *   a union of strings -> string; T[] -> List<T>; [a, b] -> (a, b); Record<K, T> -> JsMap<T>, in JavaScript's key order
 *   x?: T -> null when it isn't there; a union of objects -> one class with the fields of all of them
 * The same description of the types puts a document in canonical form (see `canonical`), which is what the two engines
 * are compared in: fields in alphabetical order, maps in their own order.
 */
import { readFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import ts from 'typescript';
import { FRANCHISES, NAME_POOLS } from '../packages/sim-core/src/names';

const root = fileURLToPath(new URL('..', import.meta.url));
export const OUT = `${root}season/core/Model/League.g.cs`;
export const NAMES_OUT = `${root}season/core/Model/Names.g.cs`;

export type Shape =
  | { kind: 'number' | 'string' | 'boolean' }
  | { kind: 'list' | 'map'; of: Shape }
  | { kind: 'tuple'; items: Shape[]; optional: number }
  | { kind: 'object'; name: string }
  | { kind: 'nullable'; of: Shape };

export interface Field {
  name: string;
  shape: Shape;
  optional: boolean;
  doc: string;
}
export interface ObjectType {
  name: string;
  base?: string;
  /** Its own fields and its base's. */
  fields: Field[];
  own: Set<string>;
  doc: string;
}

/** Fields the server sets to null although their type doesn't say so (box scores move to their own table). */
const NULL_ANYWAY = new Set(['GameSummary.box']);
/** Better names for types written inline, by where they are. */
const NAMES: Record<string, string> = {
  PlayerDraft: 'DraftedAs',
  TeamDeadCapItem: 'DeadCapHit',
  FantasyDraftPicksItem: 'FantasyPick',
  PlayerInjuryLogItem: 'PastInjury',
  SkillsCoachAssignmentsItem: 'CoachAssignment',
  LeagueCss: 'CentralScouting',
  TradeProposalAi: 'AiPitch',
  LeagueSettingsSkaterAnchor: 'RatingAnchor',
  LeagueSettingsGoalieAnchor: 'RatingAnchor',
  ScoutTargets: 'ScoutTargets',
  ScoutLegTargets: 'ScoutTargets',
  CareerStoryItem: 'CareerEvent',
  CareerGameLearnedItem: 'CareerLearned',
  CareerGameNotesItem: 'CareerNote',
};

const pascal = (s: string) => s[0].toUpperCase() + s.slice(1);

export interface Model {
  root: Shape;
  objects: Map<string, ObjectType>;
}

let cached: Model | undefined;
export function readModel(): Model {
  if (cached) return cached;
  const entry = `${root}packages/sim-core/src/types.ts`;
  const program = ts.createProgram([entry], { target: ts.ScriptTarget.ES2022, module: ts.ModuleKind.ESNext, moduleResolution: ts.ModuleResolutionKind.Bundler, strict: true, skipLibCheck: true, noEmit: true });
  const checker = program.getTypeChecker();
  const objects = new Map<string, ObjectType>();

  const docOf = (n: ts.Node) =>
    ts
      .getJSDocCommentsAndTags(n)
      .map((d) => (typeof d.comment === 'string' ? d.comment : ''))
      .join(' ')
      .replace(/\s+/g, ' ')
      .trim();

  function declarationOf(node: ts.TypeReferenceNode | ts.ImportTypeNode): ts.Declaration {
    const name = ts.isImportTypeNode(node) ? node.qualifier! : node.typeName;
    let symbol = checker.getSymbolAtLocation(name)!;
    if (symbol.flags & ts.SymbolFlags.Alias) symbol = checker.getAliasedSymbol(symbol);
    return symbol.declarations![0];
  }

  function addObject(name: string, members: Array<{ node: ts.PropertySignature; optional?: boolean }>, doc: string, base?: string): Shape {
    if (objects.has(name)) return { kind: 'object', name };
    const type: ObjectType = { name, base, fields: [], own: new Set(), doc };
    objects.set(name, type); // (first, so a type may contain itself)
    if (base) type.fields.push(...objects.get(base)!.fields);
    for (const { node, optional } of members) {
      const field = (node.name as ts.Identifier).text;
      if (type.fields.some((f) => f.name === field)) continue;
      let shape = shapeOf(node.type!, name + pascal(field));
      if (NULL_ANYWAY.has(`${name}.${field}`)) shape = { kind: 'nullable', of: shape };
      type.fields.push({ name: field, shape, optional: optional ?? !!node.questionToken, doc: docOf(node) });
      type.own.add(field);
    }
    return { kind: 'object', name };
  }
  const props = (members: ts.NodeArray<ts.TypeElement>, optional?: boolean) => members.filter(ts.isPropertySignature).map((node) => ({ node, optional }));

  function shapeOf(node: ts.TypeNode, path: string): Shape {
    if (ts.isParenthesizedTypeNode(node)) return shapeOf(node.type, path);
    if (node.kind === ts.SyntaxKind.NumberKeyword) return { kind: 'number' };
    if (node.kind === ts.SyntaxKind.StringKeyword) return { kind: 'string' };
    if (node.kind === ts.SyntaxKind.BooleanKeyword) return { kind: 'boolean' };
    if (ts.isLiteralTypeNode(node)) {
      if (ts.isStringLiteral(node.literal)) return { kind: 'string' };
      if (ts.isNumericLiteral(node.literal)) return { kind: 'number' };
      if (node.literal.kind === ts.SyntaxKind.TrueKeyword || node.literal.kind === ts.SyntaxKind.FalseKeyword) return { kind: 'boolean' };
    }
    if (ts.isTypeOperatorNode(node)) {
      if (node.operator === ts.SyntaxKind.KeyOfKeyword) return { kind: 'string' };
      return shapeOf(node.type, path);
    }
    if (ts.isArrayTypeNode(node)) return { kind: 'list', of: shapeOf(node.elementType, `${path}Item`) };
    if (ts.isTupleTypeNode(node)) return { kind: 'tuple', items: node.elements.map((e, i) => shapeOf(e as ts.TypeNode, `${path}${i + 1}`)), optional: 0 };
    if (ts.isTypeLiteralNode(node)) {
      const index = node.members.find(ts.isIndexSignatureDeclaration);
      if (index) return { kind: 'map', of: shapeOf(index.type, `${path}Item`) };
      return addObject(NAMES[path] ?? path, props(node.members), '');
    }
    if (ts.isUnionTypeNode(node)) {
      const parts = node.types.filter((t) => !(ts.isLiteralTypeNode(t) && t.literal.kind === ts.SyntaxKind.NullKeyword));
      const nullable = parts.length < node.types.length;
      const wrap = (s: Shape): Shape => (nullable ? { kind: 'nullable', of: s } : s);
      if (parts.length === 1) return wrap(shapeOf(parts[0], path));
      // Several objects: one class with every field, optional unless they all have it.
      if (parts.every(ts.isTypeLiteralNode)) {
        const all = parts.map((p) => props((p as ts.TypeLiteralNode).members));
        const seen = new Map<string, { node: ts.PropertySignature; optional: boolean }>();
        for (const m of all.flat()) {
          const n = (m.node.name as ts.Identifier).text;
          const everywhere = all.every((o) => o.some((x) => (x.node.name as ts.Identifier).text === n && !x.node.questionToken));
          if (!seen.has(n)) seen.set(n, { node: m.node, optional: !everywhere });
        }
        return wrap(addObject(NAMES[path] ?? path, [...seen.values()], ''));
      }
      const shapes = parts.map((p) => shapeOf(p, path));
      if (shapes.every((s) => s.kind === 'tuple')) {
        const longest = shapes.reduce((a, b) => ((b as { items: Shape[] }).items.length > (a as { items: Shape[] }).items.length ? b : a)) as Extract<Shape, { kind: 'tuple' }>;
        const shortest = Math.min(...shapes.map((s) => (s as typeof longest).items.length));
        return wrap({ ...longest, optional: longest.items.length - shortest });
      }
      if (shapes.every((s) => s.kind === shapes[0].kind) && ['number', 'string', 'boolean'].includes(shapes[0].kind)) return wrap(shapes[0]);
      throw new Error(`${path}: can't describe the union ${node.getText()}`);
    }
    if (ts.isTypeReferenceNode(node) || ts.isImportTypeNode(node)) {
      const name = ts.isImportTypeNode(node) ? node.qualifier!.getText() : node.typeName.getText();
      if (name === 'Record') return { kind: 'map', of: shapeOf(node.typeArguments![1], `${path}Item`) };
      if (name === 'Array' || name === 'ReadonlyArray') return { kind: 'list', of: shapeOf(node.typeArguments![0], `${path}Item`) };
      if (name === 'Partial') {
        const inner = node.typeArguments![0];
        if (ts.isTypeReferenceNode(inner) && inner.typeName.getText() !== 'Record') {
          const d = declarationOf(inner) as ts.InterfaceDeclaration;
          return addObject(`Partial${d.name.text}`, props(d.members, true), docOf(d));
        }
        return shapeOf(inner, path);
      }
      const d = declarationOf(node);
      if (ts.isInterfaceDeclaration(d)) {
        const parent = d.heritageClauses?.[0]?.types[0];
        let base: string | undefined;
        if (parent) {
          let s = checker.getSymbolAtLocation(parent.expression)!;
          if (s.flags & ts.SymbolFlags.Alias) s = checker.getAliasedSymbol(s);
          const b = s.declarations![0] as ts.InterfaceDeclaration;
          base = (addObject(b.name.text, props(b.members), docOf(b)) as { name: string }).name;
        }
        return addObject(d.name.text, props(d.members), docOf(d), base);
      }
      if (ts.isTypeAliasDeclaration(d)) return shapeOf(d.type, d.name.text);
    }
    throw new Error(`${path}: can't describe ${ts.SyntaxKind[node.kind]} ${node.getText()}`);
  }

  const source = program.getSourceFile(entry)!;
  const league = source.statements.filter(ts.isInterfaceDeclaration).find((d) => d.name.text === 'League')!;
  const shape = addObject('League', props(league.members), docOf(league));
  return (cached = { root: shape, objects });
}

/* ---------- C# ---------- */

const isValue = (s: Shape): boolean => s.kind === 'number' || s.kind === 'boolean' || s.kind === 'tuple';

export function generate(): string {
  const { objects } = readModel();
  const tuples = new Map<string, string>();

  function type(s: Shape): string {
    switch (s.kind) {
      case 'number': return 'double';
      case 'boolean': return 'bool';
      case 'string': return 'string';
      case 'list': return `List<${type(s.of)}>`;
      case 'map': return `JsMap<${type(s.of)}>`;
      case 'object': return s.name;
      case 'nullable': return `${type(s.of)}?`;
      case 'tuple': return `(${s.items.map((x, i) => (i >= s.items.length - s.optional && x.kind !== 'nullable' ? `${type(x)}?` : type(x))).join(', ')})`;
    }
  }
  function read(s: Shape): string {
    switch (s.kind) {
      case 'number': return 'r.Number()';
      case 'boolean': return 'r.Bool()';
      case 'string': return 'r.String()';
      case 'object': return `${s.name}.Read(r)`;
      case 'list': return `r.List(static r => ${read(s.of)})`;
      case 'map': return `r.Map(static r => ${read(s.of)})`;
      case 'nullable': return `r.Null() ? null : ${isValue(s.of) ? `(${type(s.of)}?)` : ''}${read(s.of)}`;
      case 'tuple': return `Tuples.Read${tuple(s)}(r)`;
    }
  }
  /** Writing `x`, known not to be null unless its shape says it may be. */
  function write(s: Shape, x: string): string {
    switch (s.kind) {
      case 'number': case 'boolean': case 'string': return `w.Value(${x});`;
      case 'object': return `${x}.Write(w);`;
      case 'list': return `w.List(${x}, static (w, x) => { ${write(s.of, 'x')} });`;
      case 'map': return `w.Map(${x}, static (w, x) => { ${write(s.of, 'x')} });`;
      case 'nullable': return `if (${x} == null) w.Null(); else ${write(s.of, isValue(s.of) ? `${x}.Value` : x)}`;
      case 'tuple': return `Tuples.Write${tuple(s)}(w, ${x});`;
    }
  }
  /** The name of a tuple's reader and writer, made the first time it's met. */
  function tuple(s: Extract<Shape, { kind: 'tuple' }>): string {
    const key = type(s);
    const have = tuples.get(key);
    if (have) return have.split('\n')[0];
    const name = s.items.map((x) => pascal(x.kind === 'list' ? 'List' : x.kind)).join('');
    tuples.set(key, name);
    const n = s.items.length;
    const names = s.items.map((_, i) => 'abcdef'[i]);
    const body: string[] = [`public static ${key} Read${name}(JsReader r)`, '{', '    r.BeginArray();'];
    s.items.forEach((x, i) => {
      if (i >= n - s.optional) body.push(`    ${type(x)}? ${names[i]} = r.NextItem() ? ${isValue(x) ? `(${type(x)}?)` : ''}${read(x)} : null;`);
      else body.push(`    r.Item();`, `    var ${names[i]} = ${read(x)};`);
    });
    body.push('    r.EndArray();', `    return (${names.join(', ')});`, '}', `public static void Write${name}(JsWriter w, ${key} t)`, '{', '    w.BeginArray();');
    s.items.forEach((x, i) => {
      const v = `t.Item${i + 1}`;
      if (i >= n - s.optional) body.push(`    if (${v} != null) { w.Item(); ${write(x, isValue(x) ? `${v}.Value` : v)} }`);
      else body.push(`    w.Item();`, `    ${write(x, v)}`);
    });
    body.push('    w.EndArray();', '}');
    tuples.set(key, [name, ...body].join('\n'));
    return name;
  }

  const xml = (s: string) => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
  const out: string[] = [];
  for (const o of [...objects.values()].sort((a, b) => (a.name < b.name ? -1 : 1))) {
    out.push('');
    if (o.doc) out.push(`    /// <summary>${xml(o.doc)}</summary>`);
    const derived = [...objects.values()].some((x) => x.base === o.name);
    out.push(`    public ${derived ? '' : 'sealed '}partial class ${o.name} : ${o.base ?? 'JsObject'}`, '    {');
    for (const f of o.fields.filter((x) => o.own.has(x.name))) {
      const nullable = f.shape.kind === 'nullable';
      const inner = f.shape.kind === 'nullable' ? f.shape.of : f.shape;
      const name = pascal(f.name);
      if (name === o.name) throw new Error(`${o.name}.${f.name} would have its class's name`);
      if (f.doc) out.push(`        /// <summary>${xml(f.doc)}</summary>`);
      if (f.optional && nullable) {
        // Three states: missing, null and a value.
        out.push(`        public ${type(inner)}? ${name} { get => _${f.name}; set { _${f.name} = value; Has${name} = true; } }`);
        out.push(`        private ${type(inner)}? _${f.name};`);
        out.push(`        /// <summary>It's there, even if it's null. Setting it makes it so.</summary>`);
        out.push(`        public bool Has${name};`);
      } else if (f.optional || nullable) out.push(`        public ${type(inner)}? ${name};`);
      else {
        const start = inner.kind === 'string' ? ' = ""' : inner.kind === 'list' || inner.kind === 'map' || inner.kind === 'object' ? ' = null!' : '';
        out.push(`        public ${type(inner)} ${name}${inner.kind === 'list' || inner.kind === 'map' ? ' = new()' : start};`);
      }
    }
    const required = o.fields.filter((f) => !f.optional);
    if (required.length > 64) throw new Error(`${o.name}: too many fields`);
    out.push('', `        public static ${o.base ? 'new ' : ''}${o.name} Read(JsReader r)`, '        {', `            var o = new ${o.name}();`, ...(required.length ? ['            ulong seen = 0;'] : []), '            r.BeginObject();');
    out.push('            while (r.NextKey() is string key)', '                switch (key)', '                {');
    for (const f of o.fields) {
      const bit = required.indexOf(f);
      const lone = f.optional && f.shape.kind !== 'nullable' ? `if (r.Null()) r.Note("null"); else ` : '';
      out.push(`                    case "${f.name}": ${lone}o.${pascal(f.name)} = ${read(f.shape)};${bit >= 0 ? ` seen |= 1UL << ${bit};` : ''} break;`);
    }
    out.push('                    default: o.Keep(key, r); break;', '                }');
    if (required.length) {
      const all = required.length === 64 ? 'ulong.MaxValue' : `(1UL << ${required.length}) - 1`;
      out.push(`            if (seen != ${all}) r.Missing(seen, ${required.map((f) => `"${f.name}"`).join(', ')});`);
    }
    out.push('            return o;', '        }', '', '        public override void Write(JsWriter w)', '        {', '            w.BeginObject();');
    for (const f of [...o.fields].sort((a, b) => (a.name < b.name ? -1 : 1))) {
      const x = pascal(f.name);
      const nullable = f.shape.kind === 'nullable';
      const inner = f.shape.kind === 'nullable' ? f.shape.of : f.shape;
      const value = isValue(inner) ? `${x}.Value` : x;
      if (f.optional && nullable) out.push(`            if (Has${x}) { w.Key("${f.name}"); ${write(f.shape, x)} }`);
      else if (f.optional) out.push(`            if (${x} != null) { w.Key("${f.name}"); ${write(inner, value)} }`);
      else out.push(`            w.Key("${f.name}"); ${write(f.shape, x)}`);
    }
    out.push('            WriteKept(w);', '            w.EndObject();', '        }', '    }');
  }

  const helpers = [...tuples.values()].flatMap((t, i) => [...(i ? [''] : []), ...t.split('\n').slice(1).map((l) => `        ${l}`)]);
  return [
    '// Generated from packages/sim-core/src/types.ts by `npm run season:types`. Do not edit by hand.',
    '#nullable enable',
    'using System.Collections.Generic;',
    '',
    'namespace HockeyGM.Season',
    '{',
    '    /// <summary>Arrays with a fixed place for each value.</summary>',
    '    internal static class Tuples',
    '    {',
    ...helpers,
    '    }',
    ...out,
    '}',
    '',
  ].join('\n');
}

/** The names in names.ts (put together there from their parts) as C#. */
export function generateNames(): string {
  const text = (s: string) => JSON.stringify(s);
  const wrap = (words: string[]) => {
    const lines: string[] = [''];
    for (const w of words) {
      if (lines[lines.length - 1].length + w.length > 140) lines.push('');
      lines[lines.length - 1] += `${w}|`;
    }
    return lines.map((x, i) => text(i === lines.length - 1 ? x.slice(0, -1) : x)).join('\n                + ');
  };
  return [
    '// Generated from packages/sim-core/src/names.ts by `npm run season:types`. Do not edit by hand.',
    '#nullable enable',
    'using System.Collections.Generic;',
    '',
    'namespace HockeyGM.Season',
    '{',
    '    /// <summary>The names new players and teams get. (Orders matter: they are picked at random by place.)</summary>',
    '    public static class Names',
    '    {',
    '        public sealed class Pool',
    '        {',
    '            public readonly string Nationality;',
    '            public readonly double Weight;',
    '            public readonly IReadOnlyList<string> First, Last;',
    '',
    '            internal Pool(string nationality, double weight, string first, string last)',
    '            {',
    '                Nationality = nationality;',
    '                Weight = weight;',
    "                First = first.Split('|');",
    "                Last = last.Split('|');",
    '            }',
    '        }',
    '',
    '        public sealed class Franchise',
    '        {',
    '            public readonly string City, Name, Abbr, Color1, Color2, Conference, Division;',
    '',
    '            internal Franchise(string city, string name, string abbr, string color1, string color2, string conference, string division)',
    '            {',
    '                (City, Name, Abbr, Color1, Color2, Conference, Division) = (city, name, abbr, color1, color2, conference, division);',
    '            }',
    '        }',
    '',
    '        public static readonly IReadOnlyList<Franchise> Franchises = new[]',
    '        {',
    ...FRANCHISES.map((f) => `            new Franchise(${[f.city, f.name, f.abbr, ...f.colors, f.conference, f.division].map(text).join(', ')}),`),
    '        };',
    '',
    '        public static readonly IReadOnlyList<Pool> Pools = new[]',
    '        {',
    ...NAME_POOLS.flatMap((p) => [`            new Pool(${text(p.nationality)}, ${p.weight},`, `                ${wrap(p.first)},`, `                ${wrap(p.last)}),`]),
    '        };',
    '    }',
    '}',
    '',
  ].join('\n');
}

/* ---------- documents ---------- */

/**
 * The document with every object's fields in alphabetical order and every map as it is: the form the C# engine writes.
 * `notes` collects fields the types don't have.
 */
export function canonical(value: unknown, shape: Shape = readModel().root, notes: Set<string> = new Set(), path = ''): unknown {
  if (value === null || value === undefined || typeof value !== 'object') return value;
  switch (shape.kind) {
    case 'nullable': return canonical(value, shape.of, notes, path);
    case 'list': return (value as unknown[]).map((x) => canonical(x, shape.of, notes, `${path}[]`));
    case 'tuple': return (value as unknown[]).map((x, i) => canonical(x, shape.items[i], notes, `${path}[${i}]`));
    case 'map': return Object.fromEntries(Object.entries(value).map(([k, x]) => [k, canonical(x, shape.of, notes, `${path}.*`)]));
    case 'object': {
      const type = readModel().objects.get(shape.name)!;
      const out: Record<string, unknown> = {};
      for (const k of Object.keys(value).sort()) {
        const field = type.fields.find((f) => f.name === k);
        if (!field) notes.add(`${path}.${k}`);
        out[k] = field ? canonical((value as Record<string, unknown>)[k], field.shape, notes, `${path}.${k}`) : (value as Record<string, unknown>)[k];
      }
      return out;
    }
    default: return value;
  }
}

/** A small made-up document: 'full' has every field there is, 'bare' only what must be there, and null wherever that's allowed. */
export function sample(which: 'full' | 'bare'): unknown {
  const { root: top, objects } = readModel();
  const full = which === 'full';
  let n = 0;
  /** What's being made, from the outside in: a type that may hold another of its own is made once inside itself, and no further. */
  const inside: string[] = [];
  const endless = (s: Shape) => s.kind === 'object' && inside.filter((name) => name === s.name).length > 1;
  const make = (s: Shape): unknown => {
    switch (s.kind) {
      case 'number': return ++n % 3 === 0 ? n + 0.125 : n;
      case 'string': return `s${++n}`;
      case 'boolean': return ++n % 2 === 0;
      case 'nullable': return full ? make(s.of) : null;
      case 'list': return full ? [make(s.of), make(s.of)] : [];
      case 'tuple': return s.items.slice(0, full ? undefined : s.items.length - s.optional).map(make);
      case 'map': return full ? { [`k${++n}`]: make(s.of), 10: make(s.of), 2: make(s.of) } : {};
      case 'object': {
        inside.push(s.name);
        const made = Object.fromEntries(objects.get(s.name)!.fields.filter((f) => !f.optional || (full && !endless(f.shape))).map((f) => [f.name, make(f.shape)]));
        inside.pop();
        return made;
      }
    }
  };
  return make(top);
}

const isMain = process.argv[1]?.endsWith('season-types.ts');
if (isMain) {
  const files = [[OUT, generate()], [NAMES_OUT, generateNames()]] as const;
  if (process.argv.includes('--check')) {
    if (files.some(([path, cs]) => readFileSync(path, 'utf8').replace(/\r\n/g, '\n') !== cs)) {
      console.error('The generated files in season/core/Model are out of date: run npm run season:types');
      process.exit(1);
    }
    console.log('The generated files are up to date');
  } else {
    for (const [path, cs] of files) writeFileSync(path, cs);
    console.log(`Wrote ${OUT}: ${readModel().objects.size} types`);
  }
}
