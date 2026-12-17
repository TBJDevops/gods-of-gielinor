"""Turns fights.csv of one or more balance runs into strengths that can be compared. Needs numpy.

    python tools/Pantheon.BalanceRunner/analyse.py OUT.json RUN_DIR [RUN_DIR ...]

Final boards say who lasted long, not who is strong: dear units and full traits are on them because their owner was still alive.
So this looks at single fights. A logistic regression explains who won by everything on both boards at once:
how many units of each cost and star, each unit, each trait step, items, favors, god and champion.
What a unit gets here is what it adds over an ordinary unit of the same cost and stars, in percentage points of
win chance in an even fight, with its traits counted apart.
"""
import csv, json, sys
from collections import defaultdict
from pathlib import Path
import numpy as np

ROOT = Path(__file__).resolve().parents[2]
out, runs = sys.argv[1], [Path(p) for p in sys.argv[2:]]


def load(name):
    return json.loads((ROOT / 'data' / name).read_text('utf8'))


units = {}
for f in (ROOT / 'data/units').glob('*.json'):
    d = json.loads(f.read_text('utf8'))
    for u in (d if isinstance(d, list) else d['units']):
        units[u['id']] = u
traits = {t['id']: t for t in load('traits.json')['traits']}
items = {i['id']: i for i in load('items.json')['items']}

index = {}


def col(name):
    return index.setdefault(name, len(index))


def features(side):
    god, power, champ, tier, level, favors, tr, board = side.split('|')
    x = defaultdict(float)
    x[col(f'god:{god}')] += 1
    if power == '2': x[col(f'godpower:{god}')] += 1
    if champ: x[col(f'champ:{champ}:{tier}')] += 1
    for f in favors.split(): x[col(f'favor:{f}')] += 1
    for t in tr.split(): x[col(f'trait:{t}')] += 1
    for u in board.split():
        uid, star, held = u.split('*')
        d = units[uid]
        if d['category'] != 'hero':
            x[col(f"size:{d['cost']}:{star}")] += 1
            x[col(f'unit:{uid}')] += 1
            if star == '3': x[col(f'unit3:{uid}')] += 1
        for i in filter(None, held.split('+')):
            x[col('items' if items[i]['kind'] != 'component' else 'components')] += 1
            x[col(f'item:{i}')] += 1
    return x


ri, ci, va, ys, game, stage, ticks = [], [], [], [], [], [], []
trait_seen, count = defaultdict(lambda: defaultdict(int)), 0
raw = defaultdict(lambda: [0, 0.0])                     # (stage, trait:tier) -> fights, wins
late = defaultdict(lambda: [0, 0.0])                    # from stage 4: unit, trait pair -> fights, wins
tier_round = defaultdict(lambda: [0, 0, 0, 0])          # round -> boards with a champion of tier 0..3
side_stage = defaultdict(lambda: [0, 0.0])              # stage, god or champion -> fights, wins
versus = defaultdict(lambda: [0, 0.0])                  # champion tier against a lower one -> fights, wins
for run in runs:
    with open(run / 'fights.csv', encoding='utf8') as f:
        for r in csv.DictReader(f):
            if r['ghost'] == '1': continue              # a copy of a board that is already in the round
            a, b, y = features(r['a']), features(r['b']), float(r['score_a'])
            for k, v in a.items(): b[k] = v - b.get(k, 0) if k in b else v
            for k in list(b):
                if k not in a: b[k] = -b[k]
            for k, v in b.items():
                if v: ri.append(count); ci.append(k); va.append(v)
            ys.append(y); game.append(int(r['seed'])); stage.append(int(r['stage'])); ticks.append(int(r['ticks']))
            for s, w in ((r['a'], y), (r['b'], 1 - y)):
                for t in s.split('|')[6].split():
                    c = raw[(int(r['stage']), t)]; c[0] += 1; c[1] += w
                p = s.split('|')
                tier_round[r['round']][int(p[3])] += 1
                for q in ('god:' + p[0], 'champ:' + p[2], f'pair:{p[0]}+{p[2]}'):
                    c = side_stage[f"{r['stage']}|{q}"]; c[0] += 1; c[1] += w
                if int(r['stage']) >= 4:
                    big = sorted(t.split(':')[0] for t in p[6].split() if int(t[-1]) >= 2 or t == 'commander:2')
                    keys = {'unit:' + u.split('*')[0] for u in p[7].split()} | {f'pair:{q}+{z}' for i, q in enumerate(big) for z in big[i + 1:]}
                    for q in keys: late[q][0] += 1; late[q][1] += w
            ta, tb = int(r['a'].split('|')[3]), int(r['b'].split('|')[3])
            if ta != tb:
                c = versus[f'{max(ta, tb)} v {min(ta, tb)}']; c[0] += 1; c[1] += y if ta > tb else 1 - y
            count += 1
ri, ci, va = np.array(ri, np.int32), np.array(ci, np.int32), np.array(va, np.float32)
y, game, stage, ticks = np.array(ys), np.array(game), np.array(stage), np.array(ticks)
n, k = len(y), len(index)
order = np.argsort(ri, kind='stable'); ri, ci, va = ri[order], ci[order], va[order]
start = np.searchsorted(ri, np.arange(n + 1))
CH = 20000


def chunks(rows=None):
    for s in range(0, n, CH):
        e = min(n, s + CH); a, b = start[s], start[e]
        X = np.zeros((e - s, k)); X[ri[a:b] - s, ci[a:b]] = va[a:b]
        yield s, e, X


names = [None] * k
for name, i in index.items(): names[i] = name
kind = [x.split(':')[0] for x in names]
# A light pull to zero: strong where a number is only about differences between things of one sort.
ridge = np.array([0.5 if q in ('size', 'items', 'components', 'trait', 'champ', 'god') else 8.0 for q in kind])


def fit(w):
    beta = np.zeros(k)
    for _ in range(7):
        H, g = np.diag(ridge).astype(float), -ridge * beta
        for s, e, X in chunks():
            p = 1 / (1 + np.exp(-X @ beta)); ww = w[s:e]
            g += X.T @ (ww * (y[s:e] - p)); H += (X * (ww * p * (1 - p))[:, None]).T @ X
        step = np.linalg.solve(H, g); beta += step
        if abs(step).max() < 1e-4: break
    return beta, H


beta, H = fit(np.ones(n))
inv = np.linalg.inv(H)
# Errors that allow for the same two boards meeting again: sum scores per game.
ids, gi = np.unique(game, return_inverse=True)
G = np.zeros((len(ids), k)); right = 0.0; pred = np.zeros(n)
for s, e, X in chunks():
    p = 1 / (1 + np.exp(-X @ beta)); pred[s:e] = p
    np.add.at(G, gi[s:e], X * (y[s:e] - p)[:, None])
V = inv @ (G.T @ G) @ inv
decided = y != 0.5
accuracy = float(((pred > .5) == (y > .5))[decided].mean())
PT = 25.0                                               # one unit of log odds is 25 points at 50%


def value(parts):
    v = np.zeros(k)
    for name, w in parts.items():
        if name in index: v[index[name]] += w
    return round(float(PT * v @ beta), 2), round(float(PT * np.sqrt(max(0, v @ V @ v))), 2)


def seen(name):
    i = index.get(name); return 0 if i is None else int((ci == i).sum())


# ---------- placements ----------
players = []
for run in runs:
    with open(run / 'players.csv', encoding='utf8') as f: players += list(csv.DictReader(f))


def place(rows):
    p = np.array([int(r['placement']) for r in rows])
    return {'n': len(p), 'avg': round(float(p.mean()), 3), 'se': round(float(p.std() / np.sqrt(len(p))), 3),
            'top4': round(100 * float((p <= 4).mean()), 2), 'win': round(100 * float((p == 1).mean()), 2)}


def by(key, rows=players):
    g = defaultdict(list)
    for r in rows:
        for q in key(r): g[q].append(r)
    return {q: place(v) for q, v in g.items()}


damage = defaultdict(lambda: np.zeros(8))
for run in runs:
    with open(run / 'damage.csv', encoding='utf8') as f:
        for r in csv.DictReader(f):
            m = float(r['fights'])
            damage[(r['unit'], int(r['star']))] += np.array([m] + [m * float(r[c]) for c in ('dealt', 'taken', 'healed', 'kills', 'survived_pct', 'damage_share_pct')] + [0])

# A favor against what the same game's other players picked in the same round: they were offered the same tier, and lived as long.
turn = defaultdict(list)
for r in players:
    for i, f in enumerate(r['favors'].split()): turn[(r['seed'], i)].append((f, int(r['placement'])))
gap = defaultdict(list)
for picks in turn.values():
    if len(picks) < 2: continue
    total = sum(q for _, q in picks)
    for f, q in picks: gap[f].append(q - (total - q) / (len(picks) - 1))

res = {
    'late': {q: [c[0], round(100 * c[1] / c[0], 2)] for q, c in late.items() if c[0] >= 1000},
    'late_boards': int(2 * (stage >= 4).sum()),
    'tier_round': dict(tier_round), 'versus': {q: [c[0], round(100 * c[1] / c[0], 2)] for q, c in versus.items()},
    'favor_gap': {f: [round(float(np.mean(v)), 3), round(float(np.std(v) / np.sqrt(len(v))), 3), len(v)] for f, v in gap.items()},
    'side_stage': {q: [c[0], round(100 * c[1] / c[0], 2)] for q, c in side_stage.items()},
    'games': len(players) // 8, 'fights': n, 'accuracy': round(accuracy, 4), 'draws': round(100 * float((~decided).mean()), 2),
    'seconds': {int(s): round(float(np.median(ticks[stage == s])) / 20, 1) for s in np.unique(stage)},
    'fights_by_stage': {int(s): int((stage == s).sum()) for s in np.unique(stage)},
    'final_round': {q: v['n'] for q, v in by(lambda r: [r['final_round']], [r for r in players if r['placement'] == '1']).items()},
    'patrons': by(lambda r: [r['patron']]),
    'champions': by(lambda r: [r['champion']] if r['champion'] else []),
    'pairs': by(lambda r: [f"{r['patron']}+{r['champion']}"] if r['champion'] else []),
    'tiers': by(lambda r: [r['tier']]),
    'favors': by(lambda r: r['favors'].split()),
    'final_units': by(lambda r: sorted({u.split('*')[0] for u in r['board'].split()})),
    'final_traits': by(lambda r: r['traits'].split()),
    'final_items': by(lambda r: sorted({i.split('/')[1] for i in r['items'].split()})),
    'trait_by_stage': {f'{s}|{t}': [c[0], round(100 * c[1] / c[0], 2)] for (s, t), c in raw.items()},
    'units': {}, 'traits': {}, 'items': {}, 'favor_strength': {}, 'champion_strength': {}, 'size': {},
    'damage': {f'{u}*{s}': [int(d[0])] + [round(float(x / d[0]), 2) for x in d[1:7]] for (u, s), d in damage.items()},
}
pct = lambda name: value({name: 1})
for uid, u in units.items():
    if f'unit:{uid}' in index:
        peers = [q for q, d in units.items() if d['cost'] == u['cost'] and f'unit:{q}' in index]
        parts = {f'unit:{q}': -1 / len(peers) for q in peers}; parts[f'unit:{uid}'] = parts.get(f'unit:{uid}', 0) + 1
        v, se = value(parts)
        res['units'][uid] = {'v': v, 'se': se, 'n': seen(f'unit:{uid}')}
for t, d in traits.items():
    res['traits'][t] = [dict(zip(('v', 'se'), pct(f'trait:{t}:{i + 1}')), n=seen(f'trait:{t}:{i + 1}'), at=b) for i, b in enumerate(d['breakpoints'])]
full = [i for i in items if items[i]['kind'] != 'component' and f'item:{i}' in index]
for i in full:
    parts = {f'item:{q}': -1 / len(full) for q in full}; parts[f'item:{i}'] += 1
    v, se = value(parts); res['items'][i] = {'v': v, 'se': se, 'n': seen(f'item:{i}')}
for name in index:
    q = name.split(':')
    if q[0] == 'favor': res['favor_strength'][q[1]] = dict(zip(('v', 'se'), pct(name)), n=seen(name))
    if q[0] == 'champ': res['champion_strength'][f'{q[1]}:{q[2]}'] = dict(zip(('v', 'se'), pct(name)), n=seen(name))
    if q[0] == 'size': res['size'][f'{q[1]}:{q[2]}'] = dict(zip(('v', 'se'), pct(name)), n=seen(name))
res['item_worth'] = pct('items')
Path(out).write_text(json.dumps(res, indent=1), 'utf8')
print(f"{res['games']} games, {n} fights, {k} things measured; the result explains {100 * accuracy:.1f}% of the winners")
