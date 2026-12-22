// As corridas guardadas pelo hub: lê o arquivo do addon sms_stats, junta com o que já tinha e entrega o que a tela mostra.
// O servidor guarda só as últimas sessões; aqui ficam todas, em dados\resultados.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

/// <summary>Um piloto numa sessão. Nomes curtos porque vão para o arquivo.</summary>
class Linha { public string s; public int p; public string e; public int l; public int v; } // SteamID, posição, estado, melhor volta em ms, carro
class Sessao { public long t; public int tk; public List<Linha> Q; public List<Linha> R; } // início, pista, classificação, corrida

class Corridas
{
    const int VoltaMaxima = 20 * 60 * 1000;
    readonly string pasta, arq, arqPilotos; readonly object trava = new object(); readonly SortedDictionary<long, Sessao> sessoes = new SortedDictionary<long, Sessao>(); Dictionary<string, string> nomes = new Dictionary<string, string>();
    readonly Dictionary<int, string> pistas = new Dictionary<int, string>(); readonly Dictionary<int, string[]> carros = new Dictionary<int, string[]>(); readonly Dictionary<string, DateTime> lidos = new Dictionary<string, DateTime>();
    /// <summary>Muda quando entra ou muda uma corrida.</summary>
    public int Versao { get; private set; }

    public Corridas(string pastaDados)
    {
        pasta = pastaDados; arq = Path.Combine(pasta, "corridas.jsonl"); arqPilotos = Path.Combine(pasta, "pilotos.json"); Directory.CreateDirectory(pasta); Versao = 1;
        foreach (string t in Listas("pistas.json")) foreach (KeyValuePair<string, object> k in (Dictionary<string, object>)Json(t)) pistas[int.Parse(k.Key, CultureInfo.InvariantCulture)] = (string)k.Value;
        foreach (string t in Listas("carros.json")) foreach (Dictionary<string, object> v in Lista(D(D(Json(t)), "response"), "list")) carros[Int(v, "id")] = new[] { Txt(v, "name"), Txt(v, "class").Replace('_', ' ') };
        JavaScriptSerializer js = Js();
        if (File.Exists(arqPilotos)) nomes = js.Deserialize<Dictionary<string, string>>(File.ReadAllText(arqPilotos, Encoding.UTF8)) ?? nomes;
        if (File.Exists(arq)) foreach (string l in File.ReadAllLines(arq, Encoding.UTF8)) { if (l.Length == 0) continue; Sessao s = js.Deserialize<Sessao>(l); sessoes[s.t] = s; }
    }

    public int Quantas { get { lock (trava) return sessoes.Values.Count(s => s.R != null); } }

    // ------------------------------------------------------------------ leitura
    static JavaScriptSerializer Js() { JavaScriptSerializer j = new JavaScriptSerializer(); j.MaxJsonLength = int.MaxValue; j.RecursionLimit = 200; return j; }
    static object Json(string t) { return Js().DeserializeObject(t); }
    static string Recurso(string n) { using (StreamReader r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(n), Encoding.UTF8)) return r.ReadToEnd(); }
    /// <summary>A lista que vem no programa e, se houver, uma mais nova em dados\resultados, no mesmo formato. Serve para carros e pistas que o jogo ganhou depois.</summary>
    IEnumerable<string> Listas(string n) { yield return Recurso(n); string a = Path.Combine(pasta, n); if (File.Exists(a)) yield return File.ReadAllText(a, Encoding.UTF8); }
    /// <summary>Um nome já chegou do servidor com mais de 1 milhão de letras: corta em 40, mais que o limite da Steam.</summary>
    static string Nome(string n) { n = Regex.Replace(n.Length > 200 ? n.Substring(0, 200) : n, "[\\s\\p{Cc}]+", " ").Trim(); return n.Length > 40 ? n.Substring(0, char.IsHighSurrogate(n[39]) ? 39 : 40).Trim() : n; }
    static Dictionary<string, object> D(object o) { return o as Dictionary<string, object> ?? new Dictionary<string, object>(); }
    static Dictionary<string, object> D(Dictionary<string, object> d, string k) { object o; return d.TryGetValue(k, out o) ? D(o) : new Dictionary<string, object>(); }
    /// <summary>O Lua grava uma tabela vazia ou com furos como objeto, e não como lista: aceita os dois.</summary>
    static IEnumerable<Dictionary<string, object>> Lista(Dictionary<string, object> d, string k)
    {
        object o; if (!d.TryGetValue(k, out o)) return new Dictionary<string, object>[0];
        IEnumerable x = o as object[]; if (x == null) { Dictionary<string, object> m = o as Dictionary<string, object>; x = m == null ? new object[0] : (IEnumerable)m.Values; }
        return x.OfType<Dictionary<string, object>>();
    }
    static string Txt(Dictionary<string, object> d, string k) { object o; return d.TryGetValue(k, out o) && o != null ? Convert.ToString(o, CultureInfo.InvariantCulture) : ""; }
    static long Num(Dictionary<string, object> d, string k) { double v; return double.TryParse(Txt(d, k), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && Math.Abs(v) < 1e15 ? (long)v : 0; }
    static int Int(Dictionary<string, object> d, string k) { long v = Num(d, k); return v > int.MaxValue || v < int.MinValue ? 0 : (int)v; }

    /// <summary>Lê um arquivo do sms_stats, ou o arquivo resumido do painel antigo, se mudou desde a última vez. Devolve false se ele ainda está sendo gravado.</summary>
    public bool Le(string arquivo)
    {
        FileInfo f = new FileInfo(arquivo); if (!f.Exists) return true; DateTime d = f.LastWriteTimeUtc, antes; if (lidos.TryGetValue(arquivo, out antes) && antes == d) return true;
        string t; using (FileStream a = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (StreamReader r = new StreamReader(a, Encoding.UTF8)) t = r.ReadToEnd();
        Dictionary<string, object> stats; try { stats = D(D(Json(Regex.Replace(t, "^[ \\t]*//[^\\r\\n]*", "", RegexOptions.Multiline))), "stats"); } catch (ArgumentException) { return false; } catch (InvalidOperationException) { return false; }
        Dictionary<string, string> novos = new Dictionary<string, string>(); List<Sessao> achadas = stats.ContainsKey("h") ? Resumido(stats, novos) : Completo(stats, novos);
        lock (trava)
        {
            bool mudou = false; JavaScriptSerializer js = Js();
            foreach (Sessao s in achadas)
            {
                Sessao v; if (sessoes.TryGetValue(s.t, out v) && (js.Serialize(v) == js.Serialize(s) || Linhas(v) > Linhas(s))) continue; // nunca troca por uma com menos pilotos
                sessoes[s.t] = s; mudou = true;
            }
            // O nome mais novo vale: os arquivos antigos só completam quem falta.
            foreach (KeyValuePair<string, string> n in novos) { string x; bool tem = nomes.TryGetValue(n.Key, out x); if (!tem || (x != n.Value && !stats.ContainsKey("h"))) { nomes[n.Key] = n.Value; mudou = true; } }
            if (mudou) { Troca(arq, string.Concat(sessoes.Values.Select(s => js.Serialize(s) + "\n"))); Troca(arqPilotos, js.Serialize(nomes)); Versao++; }
        }
        lidos[arquivo] = d; return true;
    }
    static int Linhas(Sessao s) { return (s.Q == null ? 0 : s.Q.Count) + (s.R == null ? 0 : s.R.Count); }
    /// <summary>Grava ao lado e troca, para o arquivo nunca ficar pela metade.</summary>
    public static void Troca(string arquivo, string texto) { string tmp = arquivo + ".novo"; File.WriteAllText(tmp, texto, new UTF8Encoding(false)); if (File.Exists(arquivo)) File.Replace(tmp, arquivo, null); else File.Move(tmp, arquivo); }

    static List<Sessao> Completo(Dictionary<string, object> stats, Dictionary<string, string> novos)
    {
        List<Sessao> r = new List<Sessao>();
        foreach (Dictionary<string, object> h in Lista(stats, "history"))
        {
            Dictionary<string, string> porRef = new Dictionary<string, string>(), porId = new Dictionary<string, string>(); Dictionary<string, object> membros = D(h, "members");
            foreach (KeyValuePair<string, object> m in membros) { Dictionary<string, object> x = D(m.Value); string st = Txt(x, "steamid"), nome = Nome(Txt(x, "name")); if (st.Length == 0) continue; porRef[m.Key] = st; if (Txt(x, "participantid").Length > 0) porId[Txt(x, "participantid")] = st; if (nome.Length > 0) novos[st] = nome; }
            Sessao s = new Sessao { t = Num(h, "start_time"), tk = Int(D(h, "setup"), "TrackId") }; if (s.t <= 0) continue;
            foreach (KeyValuePair<string, object> e in D(h, "stages"))
            {
                bool q = e.Key.IndexOf("qual", StringComparison.OrdinalIgnoreCase) >= 0, c = e.Key.IndexOf("race", StringComparison.OrdinalIgnoreCase) >= 0; if (!q && !c) continue;
                List<Linha> ls = new List<Linha>();
                foreach (Dictionary<string, object> x in Lista(D(e.Value), "results"))
                {
                    object jogador; if (!x.TryGetValue("is_player", out jogador) || !(jogador is bool) || !(bool)jogador) continue; // carros do computador ficam de fora
                    Dictionary<string, object> a = D(x, "attributes"); string st, nome = Nome(Txt(x, "name"));
                    if (!porRef.TryGetValue(Txt(x, "refid"), out st) && !porId.TryGetValue(Txt(x, "participantid"), out st)) { if (nome.Length == 0) continue; st = "nome:" + nome; novos[st] = nome; }
                    ls.Add(new Linha { s = st, p = Int(a, "RacePosition"), e = Txt(a, "State"), l = Int(a, "FastestLapTime"), v = Int(a, "VehicleId") });
                }
                Poe(s, q, ls);
            }
            if (s.Q != null || s.R != null) r.Add(s);
        }
        return r;
    }

    static List<Sessao> Resumido(Dictionary<string, object> stats, Dictionary<string, string> novos)
    {
        List<Sessao> r = new List<Sessao>(); foreach (KeyValuePair<string, object> p in D(stats, "p")) { string n = Nome(Txt(D(p.Value), "n")); if (n.Length > 0) novos[p.Key] = n; }
        foreach (Dictionary<string, object> h in Lista(stats, "h"))
        {
            Dictionary<string, object> quem = D(h, "p"); Sessao s = new Sessao { t = Num(h, "t"), tk = Int(h, "tk") }; if (s.t <= 0) continue;
            foreach (KeyValuePair<string, object> e in D(h, "s"))
            {
                if (e.Key != "Q" && e.Key != "R") continue; List<Linha> ls = new List<Linha>();
                foreach (Dictionary<string, object> x in Lista(D(e.Value), "r")) { Dictionary<string, object> m = D(quem, Txt(x, "id")); if (Txt(m, "s").Length > 0) ls.Add(new Linha { s = Txt(m, "s"), p = Int(x, "p"), e = Txt(x, "s"), l = Int(x, "l"), v = Int(m, "v") }); }
                Poe(s, e.Key == "Q", ls);
            }
            if (s.Q != null || s.R != null) r.Add(s);
        }
        return r;
    }
    /// <summary>Quem saiu e voltou aparece duas vezes: vale a última linha.</summary>
    static void Poe(Sessao s, bool q, List<Linha> ls)
    {
        if (ls.Count == 0) return; List<Linha> u = ls.GroupBy(x => x.s).Select(g => g.Last()).OrderBy(x => x.p <= 0 ? 999 : x.p).ToList(); foreach (Linha x in u) if (x.l < 0 || x.l > VoltaMaxima) x.l = 0;
        if (q) s.Q = u; else s.R = u;
    }

    // ------------------------------------------------------------------ o que a tela, a rede e o site recebem
    /// <summary>Tudo por número de ordem, sem SteamID: é o mesmo texto que vai para o site.</summary>
    public string Dados(Ajustes a)
    {
        lock (trava)
        {
            List<string> quem = new List<string>(); Dictionary<string, int> iq = new Dictionary<string, int>(); List<object> cs = new List<object>(); Dictionary<int, int> ic = new Dictionary<int, int>(); List<object> corridas = new List<object>();
            Func<string, int> piloto = st => { int i; if (!iq.TryGetValue(st, out i)) { string n; iq[st] = i = quem.Count; quem.Add(nomes.TryGetValue(st, out n) ? n : "Sem nome"); } return i; };
            Func<int, int> carro = v => { int i; if (!ic.TryGetValue(v, out i)) { string[] c; ic[v] = i = cs.Count; cs.Add(carros.TryGetValue(v, out c) ? c : new[] { "Carro " + v, "Sem categoria" }); } return i; };
            foreach (Sessao s in sessoes.Values)
            {
                if (s.R == null) continue; DateTime q = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(s.t).ToLocalTime(); string pista; List<object> ls = new List<object>();
                // piloto, chegada, estado (0 terminou, 1 não terminou, 2 desclassificado, 3 só classificou), carro, largada, melhor volta na corrida, na classificação
                foreach (Linha x in s.R) { Linha y = s.Q == null ? null : s.Q.FirstOrDefault(z => z.s == x.s); ls.Add(new object[] { piloto(x.s), x.p, x.e.StartsWith("Fi") ? 0 : x.e.StartsWith("Disq") ? 2 : 1, carro(x.v), y == null ? 0 : y.p, x.l, y == null ? 0 : y.l }); }
                if (s.Q != null) foreach (Linha y in s.Q) if (y.l > 0 && !s.R.Any(x => x.s == y.s)) ls.Add(new object[] { piloto(y.s), 0, 3, carro(y.v), y.p, 0, y.l });
                corridas.Add(new { d = q.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), h = q.ToString("HH:mm", CultureInfo.InvariantCulture), p = pistas.TryGetValue(s.tk, out pista) ? pista : "Pista " + s.tk, l = ls });
            }
            return Js().Serialize(new { titulo = a.titulo, pontos = a.pontos, pole = a.pole, volta = a.volta, pilotos = quem, carros = cs, corridas = corridas });
        }
    }

    /// <summary>A tabela que está na tela, em CSV para o Excel.</summary>
    public string Planilha(string nome, IEnumerable<object> linhas)
    {
        string p = Path.Combine(pasta, "planilhas"), a = Path.Combine(p, Regex.Replace(nome, "[^\\w ,.-]+", "").Trim(' ', '.') + ".csv"); Directory.CreateDirectory(p);
        // Um nome que começa com = + - @ viraria fórmula no Excel.
        Func<object, string> cel = o => { string t = Convert.ToString(o, CultureInfo.GetCultureInfo("pt-BR")); if (Regex.IsMatch(t, "^[=+\\-@\\t]")) t = "'" + t; return "\"" + t.Replace("\"", "\"\"") + "\""; };
        try { File.WriteAllText(a, string.Join("\r\n", linhas.OfType<object[]>().Select(l => string.Join(";", l.Select(cel)))), new UTF8Encoding(true)); } catch (IOException) { throw new Aviso("A planilha está aberta em outro programa. Feche e tente de novo."); }
        return a;
    }
}
