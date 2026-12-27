"""Punto neutro degli appunti R19 (9.2 e 9.3) con aero() e solve_trim() del notebook, SENZA modificarle.

Le funzioni sono estratte con ast dalla cella 1 del notebook, come in riferimento_python.py.
Per V = 80, 105, 120, 160 km/h (530 kg, quota 0): trim di solve_trim, poi
  9.2 riga per riga come nel notebook (derivata della forza verticale in assi corpo fwz + fhz),
  la stessa con dCL/dalfa in assi vento (SM = -Cm_alfa / CL_alfa, la formula del dominio),
e la formula lineare del 9.3 con i parametri di aero() (eta = 0.9, eps_alfa = d(2 ai)/d alfa).
Uso: python -I riferimento_punto_neutro.py <notebook.ipynb> > pn_python.json
I numeri sono copiati in ProveTrimDiagrammi.cs (ProvePuntoNeutro).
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
spazio = {}
exec(compile(ast.Module(body=nodi, type_ignores=[]), 'cella1', 'exec'), spazio)
aero, solve_trim, wing_slope = spazio['aero'], spazio['solve_trim'], spazio['wing_slope']
out = {}
for V in (80, 105, 120, 160):
    S, b, SH, bH, lh, cg = 12.34, 14, 1.873, 3.16, 4, .05
    a, de, g, d, ok, res = solve_trim(V, 0, 530)
    # 9.2, riga per riga come nel notebook
    st = .01; p = aero(a+st, de); m = aero(a-st, de)
    sl = (p['Cm']-m['Cm'])/(2*st); cz = (p['fwz']+p['fhz']-m['fwz']-m['fhz'])/(2*st)
    pn = cg - d['mac']*sl/cz; sm = (pn-cg)/d['mac']
    # variante con dCL/dalfa (assi vento)
    cla = (p['CL']-m['CL'])/(2*st); sm_cl = -sl/cla; pn_cl = cg + sm_cl*d['mac']
    out[str(V)] = dict(ok=bool(ok), alfa=float(a), de=float(de), Cma=float(sl), CZa=float(cz), CLa=float(cla),
                       PN_92=float(pn), SM_92=float(sm), PN_CL=float(pn_cl), SM_CL=float(sm_cl))
# 9.3 con i parametri del modello aero(): eta = 0.9, eps_alfa = d(2 ai)/d alfa
S, b, SH, bH, lh, cg = 12.34, 14, 1.873, 3.16, 4, .05
aw = wing_slope(S, b); ah = wing_slope(SH, bH); AR = b*b/S
epsa = 2*aw*180/np.pi/(np.pi*AR); eta = 0.9
A = aw*S; H = eta*ah*SH*(1-epsa); pn = H*lh/(A+H)
out['9.3'] = dict(aw=float(aw), ah=float(ah), epsa=float(epsa), PN=float(pn), SM=float((pn-cg)/(S/b)))
json.dump(out, sys.stdout, indent=1)
