// As telas de resultados, iguais no AMS2 Hub, na rede de casa e no site. Trabalha só com os dados recebidos, sem pedir nada a ninguém.
// Resultados(raiz, {extra: [{id, nome, painel}], mudou}) devolve {dados(d), abre(id), tabela()}.
function Resultados(raiz, op = {}) {
  const el = (t, p = {}, ...f) => { const e = document.createElement(t); for (const k in p) k in e ? e[k] = p[k] : e.setAttribute(k, p[k]); e.append(...f); return e; };
  const nf = (v, c = 0) => v.toLocaleString('pt-BR', { minimumFractionDigits: c, maximumFractionDigits: c });
  const tempo = ms => { const m = Math.floor(ms / 60000), s = (ms % 60000 / 1000).toFixed(3).padStart(6, '0').replace('.', ','); return `${m}:${s}`; };
  const dia = d => d.split('-').reverse().join('/'), MES = ['Janeiro', 'Fevereiro', 'Março', 'Abril', 'Maio', 'Junho', 'Julho', 'Agosto', 'Setembro', 'Outubro', 'Novembro', 'Dezembro'], mes = m => `${MES[+m.slice(5) - 1]} de ${m.slice(0, 4)}`;
  const ordem = (a, b) => a.localeCompare(b, 'pt-BR', { sensitivity: 'base' });
  let C = [], P = [], vista = 'classificacao', per = '', cat = '', cor = -1, pil = -1, pis = '', pcat = '', plan = null;

  // ---- contas: pontos, pole e volta mais rápida de cada corrida
  function calcula(d) {
    P = d.pilotos; C = d.corridas.map((c, i) => {
      const l = c.l.map(([p, pos, est, carro, lar, v, vq]) => ({ p, pos, est, carro: d.carros[carro][0], cl: d.carros[carro][1], lar, v, vq, pts: 0 })), L = l.filter(x => x.est < 3);
      const rap = L.filter(x => x.v > 0).reduce((a, b) => !a || b.v < a.v ? b : a, null);
      for (const x of L) { x.rap = x == rap; x.pole = x.lar == 1; x.pts = (x.est == 0 ? d.pontos[x.pos - 1] || 0 : 0) + (x.pole ? d.pole : 0) + (x.rap ? d.volta : 0); }
      L.sort((a, b) => (a.est > 0) - (b.est > 0) || (a.pos || 999) - (b.pos || 999));
      return { i, d: c.d, h: c.h, pista: c.p, L, so: l.filter(x => x.est == 3), cl: [...new Set(L.map(x => x.cl))].sort(ordem) };
    });
  }
  const soma = linhas => { const t = { pts: 0, c: 0, v: 0, po: 0, pl: 0, s: 0, f: 0 }; for (const x of linhas) { t.pts += x.pts; t.c++; if (x.pole) t.pl++; if (!x.est) { t.f++; t.s += x.pos; if (x.pos == 1) t.v++; if (x.pos < 4) t.po++; } } return t; };

  // ---- peças
  const fim = x => x.est == 1 ? 'Não terminou' : x.est == 2 ? 'Desclassificado' : '';
  const escolha = (nome, ops, valor, f) => { const s = el('select'); for (const o of ops) s.append(o.g ? el('optgroup', { label: o.g }, ...o.o.map(x => el('option', { value: x[0], textContent: x[1] }))) : el('option', { value: o[0], textContent: o[1] })); s.value = valor; s.onchange = () => { f(s.value); pinta(s.dataset.k); }; s.dataset.k = nome; return el('label', {}, nome, s); };
  const filtros = (...f) => el('div', { className: 'filtros' }, ...f);
  const piloto = p => { const b = el('button', { className: 'lk', textContent: P[p] }); b.onclick = () => { pil = p; vai('pilotos'); }; return b; };
  // colunas: [nome, número?, forte?]; célula: texto, elemento ou [texto, apoio]
  function tabela(cols, linhas, vazio, nome) {
    if (!linhas.length) return el('p', { className: 'cx dim', textContent: vazio });
    const cel = (v, [, r, b], i) => { const t = el('td', { className: (r ? 'r' : '') + (b ? ' pt' : '') + (cols[i][0] == 'Pos.' ? ' pos' : '') }); if (Array.isArray(v)) { t.append(v[0]); if (v[1]) t.append(el('span', { className: 'ap', textContent: v[1] })); } else t.append(v ?? ''); return t; };
    if (nome) plan = { nome, linhas: [cols.map(c => c[0]), ...linhas.map(l => l.map(v => { if (Array.isArray(v)) return [v[0].textContent ?? v[0], v[1]].filter(x => x !== '' && x != null).join(', '); return v?.textContent ?? v ?? ''; }))] };
    return el('div', { className: 'cx tab' }, el('table', {}, el('tr', {}, ...cols.map(c => el('th', { className: (c[1] ? 'r' : '') + (c[0] == 'Pos.' ? ' pos' : ''), textContent: c[0], scope: 'col' }))), ...linhas.map(l => el('tr', {}, ...l.map((v, i) => cel(v, cols[i], i))))));
  }
  const cats = cs => [['', 'Todas as categorias'], ...[...new Set(cs.flatMap(c => c.cl))].sort(ordem).map(c => [c, c])];
  const media = t => t.f ? nf(t.s / t.f, 1) : '';

  const V = {
    classificacao() {
      const ms = [...new Set(C.map(c => c.d.slice(0, 7)))].reverse(), as = [...new Set(ms.map(m => m.slice(0, 4)))]; if (per && !C.some(c => c.d.startsWith(per))) per = '';
      const no = C.filter(c => c.d.startsWith(per)); if (cat && !no.some(c => c.cl.includes(cat))) cat = '';
      const T = new Map(); for (const c of no) for (const x of c.L) if (!cat || x.cl == cat) { if (!T.has(x.p)) T.set(x.p, []); T.get(x.p).push(x); }
      const l = [...T].map(([p, x]) => [p, soma(x)]).sort(([a, x], [b, y]) => y.pts - x.pts || y.v - x.v || y.po - x.po || ordem(P[a], P[b])), n = no.filter(c => !cat || c.cl.includes(cat)).length;
      return [filtros(escolha('Período', [['', `Todas as corridas`], ...(as.length > 1 ? as.map(a => [a, `${a} inteiro`]) : []), ...ms.map(m => [m, mes(m)])], per, v => per = v), escolha('Categoria', cats(no), cat, v => cat = v)),
        el('p', { className: 'ap', textContent: `${n == 1 ? '1 corrida' : nf(n) + ' corridas'} ${n == 1 ? 'conta' : 'contam'} para esta classificação.` }),
        tabela([['Pos.'], ['Piloto'], ['Pontos', 1, 1], ['Corridas', 1], ['Vitórias', 1], ['Pódios', 1], ['Poles', 1], ['Chegada média', 1]], l.map(([p, t], i) => [i + 1, piloto(p), t.pts, t.c, t.v, t.po, t.pl, media(t)]), '', 'Classificação' + (per ? ' ' + per : '') + (cat ? ' ' + cat : ''))];
    },
    corridas() {
      if (!C[cor]) cor = C.length - 1; const c = C[cor], g = []; for (const x of [...C].reverse()) { const m = mes(x.d.slice(0, 7)); if (!g.length || g.at(-1).g != m) g.push({ g: m, o: [] }); g.at(-1).o.push([x.i, `${dia(x.d).slice(0, 5)}, ${x.h}, ${x.pista}, ${x.cl.join(' e ')}`]); }
      return [filtros(escolha('Corrida', g, cor, v => cor = +v)),
        tabela([['Pos.'], ['Piloto'], ['Carro'], ['Largada', 1], ['Melhor volta', 1], ['Pontos', 1, 1]], c.L.map(x => [x.est ? '' : x.pos, [piloto(x.p), fim(x)], x.carro, x.lar || '', x.v ? [tempo(x.v), x.rap ? 'A mais rápida' : ''] : '', x.pts]), '', `Corrida ${c.d} ${c.h.replace(':', 'h')} ${c.pista}`)];
    },
    pilotos() {
      const quem = [...new Set(C.flatMap(c => c.L.map(x => x.p)))].sort((a, b) => ordem(P[a], P[b])); if (!quem.includes(pil)) { const n = new Map(); for (const c of C) for (const x of c.L) n.set(x.p, (n.get(x.p) || 0) + x.pts); pil = [...n].sort((a, b) => b[1] - a[1])[0][0]; }
      const l = C.flatMap(c => c.L.filter(x => x.p == pil).map(x => [c, x])).reverse(), t = soma(l.map(x => x[1]));
      return [filtros(escolha('Piloto', quem.map(p => [p, P[p]]), pil, v => pil = +v)),
        tabela([['Pontos', 1, 1], ['Corridas', 1], ['Vitórias', 1], ['Pódios', 1], ['Poles', 1], ['Chegada média', 1]], [[t.pts, t.c, t.v, t.po, t.pl, media(t)]], ''), el('h2', { textContent: 'Corridas' }),
        tabela([['Data'], ['Pista'], ['Carro'], ['Largada', 1], ['Chegada', 1], ['Melhor volta', 1], ['Pontos', 1, 1]], l.map(([c, x]) => [dia(c.d), c.pista, x.carro, x.lar || '', x.est ? fim(x) : x.pos, x.v ? tempo(x.v) : '', x.pts]), '', P[pil])];
    },
    pistas() {
      const ps = [...new Set(C.map(c => c.pista))].sort(ordem); if (!ps.includes(pis)) pis = C.at(-1).pista; const cs = C.filter(c => c.pista == pis); if (pcat && !cs.some(c => c.cl.includes(pcat))) pcat = '';
      const M = new Map(); for (const c of cs) for (const x of [...c.L, ...c.so]) { if (pcat && x.cl != pcat) continue; for (const [v, s] of [[x.v, 'Corrida'], [x.vq, 'Classificação']]) if (v > 0 && (!M.has(x.p) || v < M.get(x.p).v)) M.set(x.p, { v, s, x, c }); }
      const l = [...M.values()].sort((a, b) => a.v - b.v).slice(0, 30), g = cs.map(c => [c, c.L.find(x => !x.est && x.pos == 1)]).filter(([, x]) => x && (!pcat || x.cl == pcat)).reverse();
      return [filtros(escolha('Pista', ps.map(p => [p, p]), pis, v => pis = v), escolha('Categoria', cats(cs), pcat, v => pcat = v)), el('h2', { textContent: 'Melhor volta de cada piloto' }),
        tabela([['Pos.'], ['Piloto'], ['Carro'], ['Volta', 1, 1], ['Feita em'], ['Data']], l.map((m, i) => [i + 1, piloto(m.x.p), m.x.carro, tempo(m.v), m.s, dia(m.c.d)]), 'Nenhuma volta registrada nesta pista.', `Voltas ${pis}` + (pcat ? ' ' + pcat : '')), el('h2', { textContent: 'Vencedores' }),
        tabela([['Data'], ['Piloto'], ['Carro']], g.map(([c, x]) => [dia(c.d), piloto(x.p), x.carro]), 'Nenhuma vitória nesta categoria.')];
    }
  };

  // ---- abas
  const abas = [['classificacao', 'Classificação'], ['corridas', 'Corridas'], ['pilotos', 'Pilotos'], ['pistas', 'Pistas'], ...(op.extra || []).map(x => [x.id, x.nome])], barra = el('div', { className: 'vistas', role: 'tablist', 'aria-label': 'Resultados' }), corpo = el('div', { role: 'tabpanel', id: 'res-corpo' }), bs = {};
  for (const [id, nome] of abas) { const b = bs[id] = el('button', { role: 'tab', id: 'res-' + id, type: 'button', textContent: nome, 'aria-controls': (op.extra || []).find(x => x.id == id)?.painel.id || 'res-corpo' }); b.onclick = () => vai(id); b.onkeydown = e => { const d = { ArrowRight: 1, ArrowLeft: -1 }[e.key]; if (d) { const i = abas.findIndex(a => a[0] == id), n = abas[(i + d + abas.length) % abas.length][0]; vai(n); bs[n].focus(); } }; barra.append(b); }
  raiz.append(barra, corpo); for (const x of op.extra || []) raiz.append(x.painel);
  function vai(id) { vista = id; pinta(); (raiz.closest('main') || window).scrollTo(0, 0); }
  function pinta(foco) {
    plan = null; for (const id in bs) { bs[id].setAttribute('aria-selected', id == vista); bs[id].tabIndex = id == vista ? 0 : -1; }
    for (const x of op.extra || []) x.painel.hidden = x.id != vista; corpo.hidden = !V[vista]; corpo.setAttribute('aria-labelledby', 'res-' + vista);
    if (V[vista]) corpo.replaceChildren(...(C.length ? V[vista]() : [el('p', { className: 'cx dim', textContent: 'Nenhuma corrida ainda. A primeira aparece aqui quando terminar no servidor.' })]));
    if (foco) corpo.querySelector(`[data-k="${foco}"]`)?.focus(); op.mudou?.(plan);
  }
  return { dados(d) { const ultima = cor == C.length - 1; calcula(d); if (ultima) cor = -1; pinta(corpo.contains(document.activeElement) ? document.activeElement.dataset.k : ''); }, abre: vai, tabela: () => plan };
}
