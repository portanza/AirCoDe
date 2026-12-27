"""Esegue isa(), aero() e solve_trim() del notebook R19 SENZA modificarle.

Le funzioni sono estratte con ast dalla cella 1 del notebook originale (solo import,
G e le definizioni necessarie), poi eseguite. Uscita: JSON su stdout.
Uso: python -I riferimento_python.py <notebook.ipynb> > riferimento_python.json
Servono numpy e scipy (provato con Python 3.11.9, numpy 2.4.6, scipy 1.17.1).
La prova C# lo legge con: dotnet run --project Prove/AirCoDe.Prove -- riferimento_python.json
"""
import ast, json, sys
import numpy as np

nb = json.load(open(sys.argv[1], encoding='utf-8'))
cella = ''.join(nb['cells'][1]['source'])
albero = ast.parse(cella)
servono = {'isa', 'unit', 'Ry', 'wing_slope', 'aero', 'solve_trim'}
nodi = []
for n in albero.body:
    if isinstance(n, (ast.Import, ast.ImportFrom)):
        moduli = [n.module or ''] if isinstance(n, ast.ImportFrom) else [x.name for x in n.names]
        if all(m.split('.')[0] in ('numpy', 'scipy', 'math') for m in moduli):
            nodi.append(n)
    elif isinstance(n, ast.Assign) and any(getattr(t, 'id', '') == 'G' for t in n.targets):
        nodi.append(n)
    elif isinstance(n, ast.FunctionDef) and n.name in servono:
        nodi.append(n)
modulo = ast.Module(body=nodi, type_ignores=[])
spazio = {}
exec(compile(modulo, 'cella1', 'exec'), spazio)
isa, aero, solve_trim, G = spazio['isa'], spazio['aero'], spazio['solve_trim'], spazio['G']
trovate = sorted(n.name for n in nodi if isinstance(n, ast.FunctionDef))

out = {'funzioni_estratte': trovate, 'G': G}
out['isa'] = {str(h): list(map(float, isa(h))) for h in (0, 1000, 2000, 5000, 11000)}

a, de, gam, d, ok, res = solve_trim(120, 0, 530)
out['trim_120'] = dict(alfa=float(a), de=float(de), gamma_rad=float(gam), gamma_gradi=float(np.degrees(gam)),
                       CL=float(d['CL']), CD=float(d['CD']), Cm=float(d['Cm']), ok=ok, residui=list(map(float, res)),
                       theta=float(a - np.degrees(gam)), Vz=float(120 / 3.6 * np.sin(gam)), E=float(d['CL'] / d['CD']))

# Campioni di aero() per confrontare il porting C# punto per punto.
out['aero'] = [dict(alfa=al, de=dd, CL=float(aero(al, dd)['CL']), CD=float(aero(al, dd)['CD']), Cm=float(aero(al, dd)['Cm']))
               for al in (-8, -3.3, 0, 2.5, 4, 7.1, 12) for dd in (-25, -7.5, -2, 0, 3.3, 25)]

def curva(vs):
    righe = []
    for v in vs:
        a, de, gam, d, ok, res = solve_trim(v, 0, 530)
        righe.append(dict(V=float(v), alfa=float(a), de=float(de), gamma=float(gam), ok=ok,
                          E=float(d['CL'] / d['CD']), Vz=float(v / 3.6 * np.sin(gam)), resM=float(res[2])))
    return righe

def sintesi(righe):
    buone = [r for r in righe if r['ok']]
    if not buone: return dict(ammissibili=0, totali=len(righe))
    im = max(buone, key=lambda r: r['E']); iz = min(buone, key=lambda r: r['Vz'])
    return dict(ammissibili=len(buone), totali=len(righe), Emax=im['E'], V_Emax=im['V'], alfa_Emax=im['alfa'], de_Emax=im['de'],
                Vzmin=iz['Vz'], V_Vzmin=iz['V'], max_resM=max(abs(r['resM']) for r in buone),
                Vmin_amm=min(r['V'] for r in buone), Vmax_amm=max(r['V'] for r in buone))

# Esperimento 7.3 identico: linspace(45, 250, 151).
r73 = curva(np.linspace(45, 250, 151))
out['esperimento_7_3'] = sintesi(r73)
out['esperimento_7_3_righe'] = r73
# Stessa griglia della prova C#: 60-200 km/h passo 1.
r60 = curva(np.linspace(60, 200, 141))
out['curva_60_200'] = sintesi(r60)
out['curva_60_200_righe'] = r60
json.dump(out, sys.stdout, indent=1)
