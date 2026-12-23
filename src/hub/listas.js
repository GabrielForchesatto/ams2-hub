// Refaz web\listas.json (pistas, classes e carros) com o que o servidor dedicado informa. Use quando uma atualização trouxer carro ou pista.
//   1. Abra o servidor com uma configuração temporária, só neste PC: DedicatedServerCmd.exe --config <arquivo>
//      O arquivo precisa de enableHttpApi : true, httpApiInterface : "127.0.0.1", allowEmptyJoin : false
//      e httpApiAccessFilters com [ { "type" : "accept" } ] em "public", "private" e "admin".
//   2. Salve http://127.0.0.1:9000/api/list/tracks?extra_data=1 como tracks.json, e do mesmo jeito vehicle_classes.json e vehicles.json.
//   3. node src\hub\listas.js <pasta dos três arquivos> <data da versão do servidor>
const fs = require('fs'), path = require('path'), [pasta, versao] = process.argv.slice(2);
if (!pasta || !versao) { console.error('Faltou a pasta ou a data.'); process.exit(1) }
const le = f => JSON.parse(fs.readFileSync(path.join(pasta, f + '.json'), 'utf8').replace(/^\uFEFF/, '')).response.list, ordem = (a, b) => a[1].localeCompare(b[1], 'pt'), J = JSON.stringify;
const cl = le('vehicle_classes'), id = Object.fromEntries(cl.map(c => [c.name, c.value]));
const pistas = le('tracks').map(t => [t.id, t.extra_data.translated_name, t.gridsize, t.extra_data.length, [t.default_day, t.default_month, t.default_year]]).sort(ordem);
const classes = cl.map(c => [c.value, c.translated_name || c.name]).sort(ordem), carros = le('vehicles').map(v => [v.id, v.name, id[v.class]]).sort(ordem);
// O mesmo carro em duas classes ganha o nome da classe, para dar para escolher.
const vezes = {}; for (const c of carros) vezes[c[1]] = (vezes[c[1]] || 0) + 1; for (const c of carros) if (vezes[c[1]] > 1) c[1] += ` (${classes.find(x => x[0] == c[2])[1]})`;
for (const [n, l] of [['pistas', pistas], ['classes', classes], ['carros', carros]]) if (new Set(l.map(x => x[1])).size < l.length) { console.error('Nome repetido em ' + n + '. Nada foi gravado.'); process.exit(1) }
const bloco = (n, l) => `"${n}": [\r\n${l.map(J).join(',\r\n')}]`;
fs.writeFileSync(path.join(__dirname, '..', '..', 'web', 'listas.json'), `{"versao": ${J(versao)},\r\n${bloco('pistas', pistas)},\r\n${bloco('classes', classes)},\r\n${bloco('carros', carros)}}\r\n`);
console.log(`${pistas.length} pistas, ${classes.length} classes e ${carros.length} carros`);
