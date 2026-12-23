// A configuração do servidor dedicado, campo a campo: lê, confere, guarda uma cópia e grava.
// Os campos, com tipos e limites, estão em web\campos.json, o mesmo arquivo que a tela usa.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Mapa = System.Collections.Generic.Dictionary<string, object>;
using Textos = System.Collections.Generic.Dictionary<string, string>;

/// <summary>Um campo de web\campos.json. K: "nome" na raiz, "s.Nome" em sessionAttributes, "f.N" um bit de Flags.</summary>
class Campo
{
    public string K, Nome, Tipo, Un; public object Fora; public long Min, Max, Passo, Minimo; public object[] Opcoes; public string[] Partes;
    public string[] Pai { get { return K.StartsWith("s.") ? new[] { "sessionAttributes" } : new string[0]; } }
    public string Chave { get { return K.StartsWith("s.") ? K.Substring(2) : K; } }
}

class Configuracao
{
    const string Cfg0 = "server.cfg", S = "sessionAttributes"; const uint CampoBits = 2 | 512 | 1024; const long FlagsPadrao = 656106;
    static readonly string[] Raiz = new string[0], Sessao = { S };
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture; static readonly Regex SteamId = new Regex("^\\d{17}$");
    static readonly Dictionary<string, string> Lastros = new Dictionary<string, string> { { "ballastFile", "defaultBallastKg" }, { "powerScalarFile", "defaultPowerScalar" }, { "dragScalarFile", "defaultDragScalar" } };
    readonly string pasta, copias, web, pilotos; readonly object trava = new object();

    public Configuracao(string pastaServidor, string raizDoHub, string pastaWeb) { pasta = pastaServidor; copias = Path.Combine(raizDoHub, @"dados\configuracao"); pilotos = Path.Combine(raizDoHub, @"dados\resultados\pilotos.json"); web = pastaWeb; }

    // ------------------------------------------------------------------ catálogo
    List<Campo> campos; DateTime lidoCampos; List<object[]> pistas;
    static JavaScriptSerializer Js() { JavaScriptSerializer j = new JavaScriptSerializer(); j.MaxJsonLength = 1 << 26; return j; }
    static object[] Lista(object o) { return o is string || !(o is IEnumerable) ? new object[0] : ((IEnumerable)o).Cast<object>().ToArray(); }
    static object V(Mapa d, string k) { object o; return d.TryGetValue(k, out o) ? o : null; }
    static long L(object o) { return o == null ? 0 : Convert.ToInt64(o, Inv); }

    List<Campo> Campos()
    {
        string a = Path.Combine(web, "campos.json"), b = Path.Combine(web, "listas.json"); DateTime d = File.GetLastWriteTimeUtc(a) > File.GetLastWriteTimeUtc(b) ? File.GetLastWriteTimeUtc(a) : File.GetLastWriteTimeUtc(b);
        if (campos != null && d == lidoCampos) return campos;
        Mapa m = Js().Deserialize<Mapa>(File.ReadAllText(a, Encoding.UTF8)), op = (Mapa)m["opcoes"]; List<Campo> r = new List<Campo>();
        foreach (Mapa aba in Lista(m["abas"]))
        {
            foreach (Mapa x in Lista(V(aba, "matriz"))) { object[] ss = Lista(m["sessoes"]), f = Lista(V(x, "f")); for (int i = 0; i < ss.Length; i++) { string s = (string)Lista(ss[i])[0]; Campo c = Novo(x, "s." + s + V(x, "s"), f.Length > i ? f[i] : null, op); r.Add(c); } }
            foreach (Mapa g in Lista(aba["grupos"])) foreach (Mapa c in Lista(g["c"])) r.Add(Novo(c, (string)c["k"], V(c, "f"), op));
        }
        pistas = Lista(Js().Deserialize<Mapa>(File.ReadAllText(b, Encoding.UTF8))["pistas"]).Select(x => Lista(x)).ToList(); lidoCampos = d; return campos = r;
    }
    static Campo Novo(Mapa x, string k, object fora, Mapa op)
    {
        object o = V(x, "o"); if (o is string) o = op[(string)o];
        return new Campo { K = k, Nome = (string)V(x, "n"), Tipo = (string)V(x, "t"), Un = (string)V(x, "un"), Fora = fora, Min = L(V(x, "min")), Max = L(V(x, "max")), Passo = L(V(x, "passo")), Minimo = L(V(x, "minimo")), Opcoes = o == null ? null : Lista(o).Select(y => Lista(y)[0]).ToArray(), Partes = Lista(V(x, "k3")).Cast<string>().ToArray() };
    }

    // ------------------------------------------------------------------ arquivos
    string Caminho(string nome)
    {
        if (nome.Length == 0 || nome.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || nome.IndexOfAny(new[] { '*', '?' }) >= 0) throw new Aviso("O nome de arquivo \"" + nome + "\" não vale. Nada foi salvo.");
        return Path.Combine(pasta, nome);
    }
    string Abre(string nome) { string c = Caminho(nome); return File.Exists(c) ? File.ReadAllText(c, Cfg.L1) : null; }

    /// <summary>O server.cfg e os arquivos que ele cita: bloqueados, liberados, lastro, potência e arrasto. null = citado, mas não existe.</summary>
    Textos LeArquivos() { Textos r = new Textos(); r[Cfg0] = Abre(Cfg0); if (r[Cfg0] == null) throw new Aviso("Não achei o server.cfg em " + pasta + "."); Completa(r); return r; }
    void Completa(Textos a)
    {
        Cfg c = Le(a, Cfg0);
        foreach (string k in Lastros.Keys) { string n = c.Le(c.Em(k)); if (!string.IsNullOrEmpty(n) && !a.ContainsKey(n)) a[n] = Abre(n); }
        foreach (string k in new[] { "blackList", "whiteList" }) Citados(a, c, c.Em(k), 0);
    }
    void Citados(Textos a, Cfg c, No n, int fundo)
    {
        if (n == null || n.Itens == null || fundo > 5) return;
        foreach (Par x in n.Itens.Where(y => y.V.T == 't')) { string f = c.Le(x.V); if (a.ContainsKey(f)) continue; a[f] = Abre(f); if (a[f] != null) try { Cfg d = new Cfg(a[f]); Citados(a, d, d.Raiz, fundo + 1); } catch (FormatException) { } }
    }
    static Cfg Le(Textos a, string nome) { try { return new Cfg(a[nome]); } catch (FormatException x) { throw new Aviso("Não consegui ler o " + nome + ": " + x.Message + "."); } }

    /// <summary>Muda quando algum dos arquivos muda. A senha para entrar fica de fora: ela é gravada na aba Ligar.</summary>
    static string Marca(Textos a)
    {
        Cfg c = Le(a, Cfg0); No s = c.Em("password"); string t = s == null ? c.T : c.T.Remove(s.Ini, s.Fim - s.Ini);
        StringBuilder b = new StringBuilder(t); foreach (string k in a.Keys.Where(x => x != Cfg0).OrderBy(x => x, StringComparer.Ordinal)) b.Append('\0').Append(k).Append('\0').Append(a[k]);
        using (SHA1 h = SHA1.Create()) return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(b.ToString()))).Replace("-", "");
    }

    // ------------------------------------------------------------------ valores para a tela
    static long? Inteiro(Cfg c, No n) { long v; return n != null && n.T == 'n' && long.TryParse(c.Cru(n), NumberStyles.AllowLeadingSign, Inv, out v) ? v : (long?)null; }
    static uint Bits(Cfg c) { return unchecked((uint)(Inteiro(c, c.Em(S, "Flags")) ?? FlagsPadrao)); }

    Mapa Valores(Textos a, bool senhas)
    {
        Cfg c = Le(a, Cfg0); Mapa r = new Mapa(); uint bits = Bits(c);
        foreach (Campo x in Campos())
        {
            No n = x.K.StartsWith("s.") ? c.Em(S, x.Chave) : c.Em(x.K); object v;
            if (x.K.StartsWith("f.")) v = (bits & uint.Parse(x.K.Substring(2))) != 0;
            else if (x.Tipo == "campo") v = (bits & 2) != 0 ? "carro" : (bits & 1024) != 0 ? "multi" : (bits & 512) != 0 ? "classe" : "todos";
            else if (x.Tipo == "classes") { long q = Inteiro(c, c.Em(S, "MultiClassSlots")) ?? 0; v = Enumerable.Range(1, (int)Math.Max(0, Math.Min(9, q))).Select(i => Inteiro(c, c.Em(S, "MultiClassSlot" + i))).Where(i => i.HasValue).Select(i => i.Value).ToArray(); }
            else if (x.Tipo == "data") { long?[] p = x.Partes.Select(k => Inteiro(c, c.Em(S, k.Substring(2)))).ToArray(); v = p.All(i => i.HasValue) ? p[2].Value.ToString("0000") + "-" + p[1].Value.ToString("00") + "-" + p[0].Value.ToString("00") : null; }
            else if (x.Tipo == "pilotos") v = Pilotos(a, x.K).Select(p => p.Id).Distinct().ToArray();
            else if (x.Tipo == "bop") v = Lastro(a, c, x.K);
            else if (x.K == "httpApiUsers") v = Pares(c, n).Select(p => new object[] { p.Key, senhas ? p.Value : null }).ToArray();
            else if (x.K == "httpApiGroups") { Mapa g = new Mapa(); if (n != null && n.Itens != null) foreach (Par p in n.Itens) g[p.Chave] = (p.V.Itens ?? new List<Par>()).Select(y => c.Le(y.V)).ToArray(); v = g; }
            else if (x.Tipo == "filtros") { Mapa g = new Mapa(); if (n != null && n.Itens != null) foreach (Par p in n.Itens) g[p.Chave] = (p.V.Itens ?? new List<Par>()).Select(y => { Mapa f = new Mapa(); if (y.V.Itens != null) foreach (Par z in y.V.Itens) f[z.Chave ?? ""] = c.Le(z.V); return f; }).ToArray(); v = g; }
            else if (x.Tipo == "niveis" || x.Tipo == "pares") v = Pares(c, n).Select(p => new object[] { p.Key, p.Value }).ToArray();
            else if (x.Tipo == "addons") v = n == null || n.Itens == null ? new string[0] : n.Itens.Select(y => c.Le(y.V)).ToArray();
            else if (x.Tipo == "sim") v = n == null ? x.Fora ?? false : (object)(n.T == 'b' ? c.Cru(n) == "true" : c.Le(n) != "0");
            else if (x.Tipo == "texto" || x.Tipo == "iface" || (x.Tipo == "op" && x.Opcoes[0] is string)) v = n == null ? x.Fora ?? "" : c.Le(n);
            else v = n == null ? x.Fora : Inteiro(c, n) ?? (object)c.Le(n);
            r[x.K] = v;
        }
        return r;
    }
    static IEnumerable<KeyValuePair<string, string>> Pares(Cfg c, No n) { return n == null || n.Itens == null ? new KeyValuePair<string, string>[0] : n.Itens.Where(p => p.Chave != null).Select(p => new KeyValuePair<string, string>(p.Chave, c.Le(p.V))); }

    /// <summary>Onde está cada SteamID de uma lista: dentro do server.cfg (Pai = nome da lista) ou num arquivo citado (Pai vazio).</summary>
    class Onde { public string Arquivo, Id; public string[] Pai; public int I; }
    static List<Onde> Pilotos(Textos a, string k) { List<Onde> r = new List<Onde>(); Junta(a, Cfg0, new[] { k }, r, new HashSet<string>()); return r; }
    static void Junta(Textos a, string arq, string[] pai, List<Onde> r, HashSet<string> vistos)
    {
        if (!vistos.Add(arq) || !a.ContainsKey(arq) || a[arq] == null) return;
        Cfg c = Le(a, arq); No n = c.Em(pai); if (n == null || n.Itens == null) return;
        for (int i = 0; i < n.Itens.Count; i++) { No v = n.Itens[i].V; if (v.T == 'n') r.Add(new Onde { Arquivo = arq, Pai = pai, I = i, Id = c.Cru(v) }); else if (v.T == 't') Junta(a, c.Le(v), Raiz, r, vistos); }
    }

    Mapa Lastro(Textos a, Cfg c, string k)
    {
        string nome = c.Le(c.Em(k)) ?? "", t; Mapa r = new Mapa(); r["arq"] = nome; r["on"] = false; r["todos"] = k == "ballastFile" ? 0m : 1m; r["quem"] = new object[0]; r["erro"] = "";
        if (nome.Length == 0 || !a.TryGetValue(nome, out t)) return r;
        if (t == null) { r["erro"] = "O arquivo " + nome + " não existe. Ele é criado quando você salvar uma mudança aqui."; return r; }
        Cfg d; try { d = new Cfg(t); } catch (FormatException x) { r["erro"] = "Não consegui ler o " + nome + ": " + x.Message + "."; r["travado"] = true; return r; }
        No on = d.Em("enabled"); r["on"] = on == null || d.Cru(on) != "false"; decimal z; if (decimal.TryParse(d.Le(d.Em(Lastros[k])), NumberStyles.Float, Inv, out z)) r["todos"] = z;
        r["quem"] = Pares(d, d.Em("drivers")).GroupBy(p => p.Key).Select(g => { decimal y; decimal.TryParse(g.Last().Value, NumberStyles.Float, Inv, out y); return new object[] { g.Key, y }; }).ToArray(); return r;
    }

    public object Tela()
    {
        lock (trava)
        {
            Textos a = LeArquivos(); Mapa v = Valores(a, false);
            return new { marca = Marca(a), config = File.GetLastWriteTimeUtc(Caminho(Cfg0)).Ticks.ToString(), valores = v, gente = Gente(), addons = Addons(Convert.ToString(v["luaAddonRoot"])), copias = Copias() };
        }
    }

    object[] Gente()
    {
        try { return Js().Deserialize<Dictionary<string, string>>(File.ReadAllText(pilotos, Encoding.UTF8)).Where(p => SteamId.IsMatch(p.Key)).OrderBy(p => p.Value, StringComparer.CurrentCultureIgnoreCase).Select(p => (object)new[] { p.Key, p.Value }).ToArray(); }
        catch (Exception) { return new object[0]; } // sem os Resultados, a lista mostra só o SteamID
    }
    string[] Addons(string raiz)
    {
        try { return Directory.GetDirectories(Path.Combine(pasta, raiz)).Select(Path.GetFileName).Where(n => n != "test" && File.Exists(Path.Combine(pasta, raiz, n, n + ".lua"))).OrderBy(n => n).ToArray(); } catch (Exception) { return new string[0]; }
    }

    public bool Ligado(string addon) { lock (trava) { Cfg c = Le(LeArquivos(), Cfg0); No n = c.Em("luaApiAddons"); return n != null && n.Itens != null && n.Itens.Any(x => c.Le(x.V) == addon); } }

    /// <summary>Só quando a pessoa clica em Mostrar.</summary>
    public string SenhaApi(string usuario) { lock (trava) { Cfg c = Le(LeArquivos(), Cfg0); return c.Le(c.Em("httpApiUsers", usuario ?? "")) ?? ""; } }

    // ------------------------------------------------------------------ reiniciar
    DateTime desdeUso, dataMarca; string emUso, marcaAgora = "";
    /// <summary>O servidor lê a configuração só ao iniciar: compara a de agora com a que ele leu.</summary>
    public bool FaltaReiniciar(DateTime desde)
    {
        lock (trava)
        {
            try
            {
                Textos a = null; DateTime d = File.GetLastWriteTime(Caminho(Cfg0)); if (d != dataMarca || (DateTime.Now - conferido).TotalSeconds > 5) { a = LeArquivos(); marcaAgora = Marca(a); dataMarca = d; ultima = a.Keys.Where(k => a[k] != null).Max(k => File.GetLastWriteTime(Caminho(k))); conferido = DateTime.Now; }
                if (desdeUso != desde) { desdeUso = desde; emUso = ultima <= desde.AddSeconds(1) ? marcaAgora : null; }
                return emUso == null || emUso != marcaAgora;
            }
            catch (Exception) { return false; }
        }
    }
    DateTime conferido, ultima;

    // ------------------------------------------------------------------ gravar
    public Mapa Grava(Mapa d)
    {
        lock (trava)
        {
            Textos antes = LeArquivos(); if (Comum.S(d, "marca") != Marca(antes)) return new Mapa { { "mudou", true } };
            Mapa muda = V(d, "muda") as Mapa ?? new Mapa(); Textos depois = new Textos(antes); List<Campo> cs = Campos();
            foreach (string k in muda.Keys) if (!cs.Any(c => c.K == k)) throw new Aviso("Campo desconhecido: " + k + ". Nada foi salvo.");
            try
            {
                foreach (Campo c in cs.Where(x => muda.ContainsKey(x.K))) Aplica(depois, c, muda[c.K]);
                Completa(depois); Confere(antes, depois, cs, muda);
            }
            catch (FormatException x) { throw new Aviso("Não consegui mudar o arquivo com segurança (" + x.Message + "). Nada foi salvo."); }
            if (antes.Keys.All(k => antes[k] == depois[k]) && depois.Keys.All(k => antes.ContainsKey(k) || depois[k] == Abre(k))) return new Mapa { { "copia", "" } };
            string id = Guarda(antes, Lista(V(d, "frases")).Select(x => Convert.ToString(x)).ToArray()); Escreve(antes, depois);
            return new Mapa { { "copia", id } };
        }
    }

    static Aviso Ruim(Campo c, string m) { return new Aviso(c.Nome + ": " + m + " Nada foi salvo."); }
    static string Frase(object o, Campo c, int max) { string s = (o as string ?? "").Trim(); if (s.Length > max) throw Ruim(c, "use até " + max + " letras."); Cfg.Aspa(s); return s; }

    /// <summary>Confere um número contra os limites ou as opções do catálogo.</summary>
    long Numero(Campo c, object v)
    {
        long n; try { if (v == null || v is bool || v is string) throw new FormatException(); decimal z = Convert.ToDecimal(v, Inv); if (z != Math.Floor(z)) throw new FormatException(); n = (long)z; } catch (Exception) { throw Ruim(c, "use um número inteiro."); }
        if (c.Opcoes != null) { if (!c.Opcoes.Any(o => o is bool ? false : Convert.ToInt64(o, Inv) == n)) throw Ruim(c, "opção desconhecida."); }
        else if (c.Tipo == "01") { if (n != 0 && n != 1) throw Ruim(c, "use sim ou não."); }
        else if (c.Tipo == "num") { if (n < c.Min || n > c.Max) throw Ruim(c, "use de " + c.Min + " a " + c.Max + "."); if (c.Minimo > 0 && n != 0 && n < c.Minimo) throw Ruim(c, "use zero ou a partir de " + c.Minimo + "."); if (c.Passo > 0 && n % c.Passo != 0) throw Ruim(c, "use de " + c.Passo + " em " + c.Passo + "."); }
        else if (n < int.MinValue || n > int.MaxValue) throw Ruim(c, "número grande demais.");
        return n;
    }

    static void PoeSessao(Textos a, string k, long v)
    {
        string t = a[Cfg0]; if (new Cfg(t).Em(S) == null) t = Cfg.Junta(t, Raiz, S + " : {\r\n}");
        a[Cfg0] = Cfg.Poe(t, Sessao, k, v.ToString(Inv));
    }
    static void PoeBits(Textos a, uint tira, uint poe) { uint b = Bits(new Cfg(a[Cfg0])), n = (b & ~tira) | poe; if (n != b) PoeSessao(a, "Flags", unchecked((int)n)); } // o servidor guarda Flags como inteiro com sinal
    static void Garante(Textos a, string k, string vazio) { if (new Cfg(a[Cfg0]).Em(k) == null) a[Cfg0] = Cfg.Junta(a[Cfg0], Raiz, k + " : " + vazio); }

    void Aplica(Textos a, Campo c, object v)
    {
        if (c.K.StartsWith("f.")) { if (!(v is bool)) throw Ruim(c, "use sim ou não."); uint b = uint.Parse(c.K.Substring(2)); PoeBits(a, b, (bool)v ? b : 0); }
        else if (c.Tipo == "campo") { string s = v as string; if (s != "todos" && s != "classe" && s != "carro" && s != "multi") throw Ruim(c, "opção desconhecida."); PoeBits(a, CampoBits, s == "carro" ? 2u : s == "classe" ? 512u : s == "multi" ? 1024u : 0u); }
        else if (c.Tipo == "classes")
        {
            long[] ids = Lista(v).Select(x => Convert.ToInt64(x, Inv)).ToArray(); if (ids.Length > 9 || ids.Distinct().Count() != ids.Length) throw Ruim(c, "use até 9 classes, sem repetir.");
            PoeSessao(a, "MultiClassSlots", ids.Length); for (int i = 0; i < ids.Length; i++) PoeSessao(a, "MultiClassSlot" + (i + 1), ids[i]);
        }
        else if (c.Tipo == "data")
        {
            if (v == null) { foreach (string k in c.Partes) a[Cfg0] = Cfg.Tira(a[Cfg0], Sessao, k.Substring(2)); return; }
            DateTime d; if (!DateTime.TryParseExact(v as string, "yyyy-MM-dd", Inv, DateTimeStyles.None, out d) || d.Year < 1900 || d.Year > 2100) throw Ruim(c, "escolha uma data entre 1900 e 2100.");
            PoeSessao(a, "RaceDateDay", d.Day); PoeSessao(a, "RaceDateMonth", d.Month); PoeSessao(a, "RaceDateYear", d.Year);
        }
        else if (c.Tipo == "pilotos") PoePilotos(a, c, Lista(v).Select(x => Convert.ToString(x, Inv)).ToArray());
        else if (c.Tipo == "bop") PoeLastro(a, c, v as Mapa);
        else if (c.K == "httpApiUsers") PoeUsuarios(a, c, Lista(v));
        else if (c.K == "httpApiGroups") PoeGrupos(a, c, v as Mapa);
        else if (c.Tipo == "filtros") PoeFiltros(a, c, v as Mapa);
        else if (c.Tipo == "niveis" || c.Tipo == "pares") PoePares(a, c, Lista(v).Select(x => Lista(x)).ToArray());
        else if (c.Tipo == "addons") { string[] n = Lista(v).Select(x => Frase(x, c, 100)).ToArray(); if (n.Any(x => !Regex.IsMatch(x, "^[\\w.-]+$")) || n.Distinct().Count() != n.Length) throw Ruim(c, "nome de addon repetido ou desconhecido."); Garante(a, c.K, "[\r\n]"); a[Cfg0] = Textual(a[Cfg0], new[] { c.K }, n); }
        else if (c.Tipo == "sim") { if (!(v is bool)) throw Ruim(c, "use sim ou não."); a[Cfg0] = Cfg.Poe(a[Cfg0], Raiz, c.K, (bool)v ? "true" : "false"); }
        else if (c.Tipo == "texto" || c.Tipo == "iface")
        {
            string s = Frase(v, c, c.Max > 0 ? (int)c.Max : 200); if (s.Length == 0 && c.K != "bindIP" && c.K != "httpApiInterface") throw Ruim(c, "preencha este campo.");
            if (c.K == "bindIP" && s.Length > 0 && !Regex.IsMatch(s, "^\\d{1,3}(\\.\\d{1,3}){3}$")) throw Ruim(c, "use um endereço como 192.168.0.10, ou deixe vazio.");
            a[Cfg0] = Cfg.Poe(a[Cfg0], Raiz, c.K, Cfg.Aspa(s));
        }
        else if (c.Opcoes != null && c.Opcoes[0] is string) { if (!c.Opcoes.Contains(v)) throw Ruim(c, "opção desconhecida."); a[Cfg0] = Cfg.Poe(a[Cfg0], Raiz, c.K, Cfg.Aspa((string)v)); }
        else if (v == null && c.K.StartsWith("s.") && c.Fora == null) a[Cfg0] = Cfg.Tira(a[Cfg0], c.Pai, c.Chave);
        else { long n = Numero(c, v); if (c.K.StartsWith("s.")) PoeSessao(a, c.Chave, n); else a[Cfg0] = Cfg.Poe(a[Cfg0], Raiz, c.K, n.ToString(Inv)); }
    }

    /// <summary>Lista de nomes: tira os que saíram e acrescenta os novos no fim, sem mexer nos comentários dos outros.</summary>
    static string Textual(string t, string[] pai, string[] novos)
    {
        while (true) { Cfg c = new Cfg(t); int i = c.Em(pai).Itens.FindIndex(x => !novos.Contains(c.Le(x.V))); if (i < 0) break; t = Cfg.TiraItem(t, pai, i); }
        Cfg f = new Cfg(t); string[] tem = f.Em(pai).Itens.Select(x => f.Le(x.V)).ToArray(); foreach (string n in novos.Where(x => !tem.Contains(x))) t = Cfg.Junta(t, pai, Cfg.Aspa(n)); return t;
    }

    void PoePilotos(Textos a, Campo c, string[] ids)
    {
        if (ids.Any(x => !SteamId.IsMatch(x))) throw Ruim(c, "o SteamID tem 17 números.");
        while (true) { Onde o = Pilotos(a, c.K).FirstOrDefault(x => !ids.Contains(x.Id)); if (o == null) break; a[o.Arquivo] = Cfg.TiraItem(a[o.Arquivo], o.Pai, o.I); }
        HashSet<string> tem = new HashSet<string>(Pilotos(a, c.K).Select(x => x.Id)); string[] novos = ids.Where(x => !tem.Contains(x)).Distinct().ToArray(); if (novos.Length == 0) return;
        Garante(a, c.K, "[\r\n]"); Cfg f = new Cfg(a[Cfg0]); No n = f.Em(c.K); if (n.Itens == null) throw Ruim(c, "o server.cfg não tem uma lista aqui.");
        Par citado = n.Itens.FirstOrDefault(x => x.V.T == 't'); string arq = citado == null ? Cfg0 : f.Le(citado.V); string[] pai = citado == null ? new[] { c.K } : Raiz;
        if (!a.ContainsKey(arq) || a[arq] == null) a[arq] = "[\r\n]\r\n";
        foreach (string id in novos) a[arq] = Cfg.Junta(a[arq], pai, new Cfg(a[arq]).Em(pai).T == 'o' ? Cfg.Aspa(id) + " : " + id : id);
    }

    void PoeLastro(Textos a, Campo c, Mapa v)
    {
        if (v == null) throw Ruim(c, "valor desconhecido."); string nome = Frase(V(v, "arq"), c, 200), agora = new Cfg(a[Cfg0]).Le(new Cfg(a[Cfg0]).Em(c.K)) ?? "", campo = Lastros[c.K]; bool peso = c.K == "ballastFile";
        if (nome != agora && agora.Length > 0) { if (nome.Length == 0) throw Ruim(c, "preencha o nome do arquivo."); Caminho(nome); a[Cfg0] = Cfg.Poe(a[Cfg0], Raiz, c.K, Cfg.Aspa(nome)); return; } // outro arquivo: a lista dele aparece depois de salvar
        if (nome.Length == 0) nome = (string)c.Fora; if (agora.Length == 0) { a[Cfg0] = Cfg.Poe(a[Cfg0], Raiz, c.K, Cfg.Aspa(nome)); if (!a.ContainsKey(nome)) a[nome] = Abre(nome); }
        string t; a.TryGetValue(nome, out t); if (t == null) t = "{\r\n  \"enabled\": false,\r\n  \"" + campo + "\": " + (peso ? "0" : "1.0") + ",\r\n  \"drivers\": {\r\n  }\r\n}\r\n";
        if (Le(new Textos { { nome, t } }, nome).Raiz.T != 'o') throw Ruim(c, "o arquivo " + nome + " não está no formato esperado.");
        Func<object, string> valor = x => { decimal z; try { z = Convert.ToDecimal(x, Inv); } catch (Exception) { throw Ruim(c, "há um valor que não é número."); } if (peso ? z < 0 || z > 100000 : z < 0.9m || z > 1.1m) throw Ruim(c, peso ? "o peso vai de zero para cima." : "use de 0,9 a 1,1."); return Cfg.Num(z); };
        Func<string, decimal?> le = x => { decimal z; return decimal.TryParse(x, NumberStyles.Float, Inv, out z) ? z : (decimal?)null; };
        Cfg d = new Cfg(t); string on = Comum.B(v, "on") ? "true" : "false"; if (d.Em("enabled") == null ? on == "false" : d.Cru(d.Em("enabled")) != on) t = Cfg.Poe(t, Raiz, "enabled", on);
        string todos = valor(V(v, "todos")); if (le(d.Le(d.Em(campo))) != le(todos)) t = Cfg.Poe(t, Raiz, campo, todos);
        Dictionary<string, string> quem = new Dictionary<string, string>(); foreach (object o in Lista(V(v, "quem"))) { object[] p = Lista(o); string id = Convert.ToString(p[0], Inv); if (!SteamId.IsMatch(id)) throw Ruim(c, "o SteamID tem 17 números."); quem[id] = valor(p[1]); }
        string[] dr = { "drivers" }; if (new Cfg(t).Em(dr) == null) t = Cfg.Junta(t, Raiz, "\"drivers\": {\r\n  }");
        foreach (string id in Pares(new Cfg(t), new Cfg(t).Em(dr)).Select(p => p.Key).Distinct().ToArray()) if (!quem.ContainsKey(id)) t = Cfg.Tira(t, dr, id); else if (le(new Cfg(t).Le(new Cfg(t).Em("drivers", id))) == le(quem[id])) quem.Remove(id);
        foreach (KeyValuePair<string, string> p in quem) t = new Cfg(t).Em("drivers", p.Key) != null ? Cfg.Poe(t, dr, p.Key, p.Value) : Cfg.Junta(t, dr, "\"" + p.Key + "\": " + p.Value);
        a[nome] = t;
    }

    void PoeUsuarios(Textos a, Campo c, object[] v)
    {
        string[] pai = { c.K }; Garante(a, c.K, "{\r\n}"); Dictionary<string, string> n = new Dictionary<string, string>();
        foreach (object o in v)
        {
            object[] p = Lista(o); string u = Frase(p[0], c, 64), s = p.Length > 1 ? p[1] as string : null; if (u.Length == 0 || u.Contains(":")) throw Ruim(c, "o nome do usuário não pode ficar vazio nem ter dois-pontos."); if (n.ContainsKey(u)) throw Ruim(c, "o usuário " + u + " está repetido.");
            if (s != null && (s.Length == 0 || s.Length > 64 || s.Any(x => x < 32 || x > 126 || x == '"' || x == '\\'))) throw Ruim(c, "a senha de " + u + " precisa ter de 1 a 64 letras sem acento, números ou símbolos, sem aspas nem barra invertida."); n[u] = s;
        }
        string t = a[Cfg0]; string[] tem = Pares(new Cfg(t), new Cfg(t).Em(pai)).Select(p => p.Key).Distinct().ToArray();
        foreach (string u in tem.Where(x => !n.ContainsKey(x))) t = Cfg.Tira(t, pai, u);
        foreach (KeyValuePair<string, string> p in n) if (p.Value != null) t = Cfg.Poe(t, pai, p.Key, Cfg.Aspa(p.Value)); else if (!tem.Contains(p.Key)) throw Ruim(c, "falta a senha de " + p.Key + ".");
        a[Cfg0] = t;
    }
    void PoeGrupos(Textos a, Campo c, Mapa v)
    {
        if (v == null) throw Ruim(c, "valor desconhecido."); string[] pai = { c.K }; Garante(a, c.K, "{\r\n}"); string t = a[Cfg0];
        foreach (string g in Pares0(t, pai)) if (!v.ContainsKey(g)) t = Cfg.Tira(t, pai, g);
        foreach (string g in v.Keys)
        {
            if (Frase(g, c, 64).Length == 0) throw Ruim(c, "o grupo precisa de um nome."); string[] us = Lista(v[g]).Select(x => Frase(x, c, 64)).ToArray();
            t = new Cfg(t).Em(c.K, g) == null ? Cfg.Junta(t, pai, Cfg.Aspa(g) + " : [ " + string.Join(", ", us.Select(Cfg.Aspa)) + " ]") : Textual(t, new[] { c.K, g }, us);
        }
        a[Cfg0] = t;
    }
    static string[] Pares0(string t, string[] pai) { return new Cfg(t).Em(pai).Itens.Select(x => x.Chave).Distinct().ToArray(); }

    static readonly Dictionary<string, string> Regras = new Dictionary<string, string> { { "accept", null }, { "reject", null }, { "reject-password", null }, { "ip-accept", "ip" }, { "ip-reject", "ip" }, { "user", "user" }, { "group", "group" } };
    void PoeFiltros(Textos a, Campo c, Mapa v)
    {
        if (v == null) throw Ruim(c, "valor desconhecido."); string t = a[Cfg0]; Garante(a, c.K, "{\r\n}"); t = a[Cfg0];
        foreach (string nivel in v.Keys)
        {
            List<string> novas = new List<string>();
            foreach (object o in Lista(v[nivel]))
            {
                Mapa r = o as Mapa; string tipo = r == null ? null : V(r, "type") as string, q; if (tipo == null || !Regras.TryGetValue(tipo, out q)) throw Ruim(c, "tipo de regra desconhecido no nível " + nivel + ".");
                string x = q == null ? "" : Frase(V(r, q), c, 64); if (q == "ip" && !Regex.IsMatch(x, "^\\d{1,3}(\\.\\d{1,3}){3}/([12]?\\d|3[0-2])$")) throw Ruim(c, "no nível " + nivel + ", escreva o endereço como 192.168.0.0/24."); if (q != null && x.Length == 0) throw Ruim(c, "no nível " + nivel + ", falta o nome em uma regra.");
                novas.Add("{ \"type\" : \"" + tipo + "\"" + (q == null ? "" : ", \"" + q + "\" : " + Cfg.Aspa(x)) + " }");
            }
            if (novas.Count == 0) throw Ruim(c, "o nível " + nivel + " precisa de pelo menos uma regra; sem nenhuma, ninguém entra."); string[] pai = { c.K, nivel };
            if (new Cfg(t).Em(pai) == null) t = Cfg.Junta(t, new[] { c.K }, Cfg.Aspa(nivel) + " : [\r\n    ]");
            // Posição por posição, para os comentários ficarem no lugar.
            for (int i = 0; i < novas.Count; i++) { Cfg f = new Cfg(t); No l = f.Em(pai); if (i >= l.Itens.Count) t = Cfg.Junta(t, pai, novas[i]); else if (!Igual(Regra(f, l.Itens[i].V), Regra(new Cfg(novas[i]), new Cfg(novas[i]).Raiz))) t = Cfg.TrocaItem(t, pai, i, novas[i]); }
            while (new Cfg(t).Em(pai).Itens.Count > novas.Count) t = Cfg.TiraItem(t, pai, novas.Count);
        }
        a[Cfg0] = t;
    }
    static Mapa Regra(Cfg c, No n) { Mapa r = new Mapa(); foreach (KeyValuePair<string, string> p in Pares(c, n)) r[p.Key] = p.Value; return r; }

    void PoePares(Textos a, Campo c, object[][] v)
    {
        string[] pai = { c.K }; Garante(a, c.K, "{\r\n}"); string t = a[Cfg0]; List<string[]> n = v.Select(p => new[] { Frase(p[0], c, 200), Frase(p[1], c, 500) }).ToList();
        if (n.Any(p => p[0].Length == 0 || p[1].Length == 0)) throw Ruim(c, "há uma linha sem preencher."); if (n.Select(p => p[0]).Distinct().Count() != n.Count) throw Ruim(c, "há uma linha repetida.");
        // Se só saíram linhas, tira essas; senão, troca posição por posição.
        Func<List<string[]>> agora = () => { Cfg f = new Cfg(t); return Pares(f, f.Em(pai)).Select(p => new[] { p.Key, p.Value }).ToList(); };
        List<string[]> tem = agora(); int k = 0; foreach (string[] p in tem) if (k < n.Count && p.SequenceEqual(n[k])) k++;
        if (k == n.Count) for (int i = tem.Count - 1, j = n.Count - 1; i >= 0; i--) { if (j >= 0 && tem[i].SequenceEqual(n[j])) j--; else t = Cfg.TiraItem(t, pai, i); }
        else { for (int i = 0; i < n.Count; i++) { if (i >= tem.Count) t = Cfg.Junta(t, pai, Cfg.Aspa(n[i][0]) + " : " + Cfg.Aspa(n[i][1])); else { if (tem[i][1] != n[i][1]) t = Cfg.TrocaItem(t, pai, i, Cfg.Aspa(n[i][1])); if (tem[i][0] != n[i][0]) t = Cfg.TrocaChave(t, pai, i, n[i][0]); } } for (int i = tem.Count - 1; i >= n.Count; i--) t = Cfg.TiraItem(t, pai, i); }
        a[Cfg0] = t;
    }

    // ------------------------------------------------------------------ conferir antes de gravar
    /// <summary>Forma única de um valor, para comparar o pedido com o que foi relido do texto novo.</summary>
    static string Forma(object o)
    {
        if (o == null) return "nada"; if (o is string) return "'" + o + "'"; if (o is bool) return (bool)o ? "sim" : "nao";
        Mapa m = o as Mapa; if (m != null) return "{" + string.Join(",", m.Keys.OrderBy(k => k, StringComparer.Ordinal).Select(k => k + ":" + Forma(m[k]))) + "}";
        if (o is IEnumerable) return "[" + string.Join(",", ((IEnumerable)o).Cast<object>().Select(Forma)) + "]"; return Convert.ToDecimal(o, Inv).ToString("0.######", Inv);
    }
    static bool Igual(object a, object b) { return Forma(a) == Forma(b); }

    void Confere(Textos antes, Textos depois, List<Campo> cs, Mapa muda)
    {
        foreach (string k in antes.Keys) if (antes[k] != null && antes[k] != depois[k] && !new Cfg(antes[k]).Comentarios().SequenceEqual(new Cfg(depois[k]).Comentarios())) throw new FormatException("um comentário do " + k + " mudaria");
        Mapa va = Valores(antes, true), vd = Valores(depois, true); HashSet<string> mexe = new HashSet<string>();
        foreach (Campo c in cs)
        {
            if (!muda.ContainsKey(c.K)) { bool outro = c.Tipo == "bop" && muda.Keys.Any(k => Lastros.ContainsKey(k)); if (!outro && !Igual(va[c.K], vd[c.K])) throw new FormatException(c.Nome + " mudaria sem ter sido pedido"); continue; }
            object q = muda[c.K], r = vd[c.K]; bool ok;
            if (c.Tipo == "pilotos") ok = Igual(Lista(q).Select(x => Convert.ToString(x, Inv)).Distinct().OrderBy(x => x, StringComparer.Ordinal), Lista(r).Cast<string>().OrderBy(x => x, StringComparer.Ordinal));
            else if (c.Tipo == "bop") { Mapa x = (Mapa)q, y = (Mapa)r; string era = (string)((Mapa)va[c.K])["arq"]; ok = era != "" && (string)V(x, "arq") != era ? Igual(V(x, "arq"), y["arq"]) : Igual(Comum.B(x, "on"), y["on"]) && Igual(V(x, "todos"), y["todos"]) && Igual(Lista(V(x, "quem")).OrderBy(z => Convert.ToString(Lista(z)[0])).ToArray(), Lista(y["quem"]).OrderBy(z => Convert.ToString(Lista(z)[0])).ToArray()); }
            else if (c.K == "httpApiUsers") { Dictionary<string, object> velhas = Lista(va[c.K]).ToDictionary(x => (string)Lista(x)[0], x => Lista(x)[1]); ok = Igual(Lista(q).Select(x => { string u = ((string)Lista(x)[0]).Trim(); return new[] { u, Lista(x)[1] ?? V(velhas, u) }; }).OrderBy(x => (string)x[0]).ToArray(), Lista(r).OrderBy(x => (string)Lista(x)[0]).ToArray()); }
            else if (c.K == "httpApiGroups" || c.Tipo == "addons") ok = c.Tipo == "addons" ? Igual(Lista(q).OrderBy(x => x), Lista(r).OrderBy(x => x)) : ((Mapa)q).Keys.OrderBy(x => x).SequenceEqual(((Mapa)r).Keys.OrderBy(x => x)) && ((Mapa)q).Keys.All(g => Igual(Lista(((Mapa)q)[g]).OrderBy(x => x), Lista(((Mapa)r)[g]).OrderBy(x => x)));
            else if (c.Tipo == "filtros" || c.Tipo == "niveis" || c.Tipo == "pares") ok = Igual(q, r);
            else ok = Igual(q is string ? ((string)q).Trim() : q, r);
            if (!ok) throw new FormatException(c.Nome + " não ficou como pedido");
            if (c.K.StartsWith("f.") || c.Tipo == "campo") mexe.Add("s.Flags"); else if (c.Partes.Length > 0) foreach (string p in c.Partes) mexe.Add(p); else mexe.Add(c.K);
        }
        // Tudo que não foi pedido, inclusive o que o hub não conhece, precisa estar letra por letra como antes.
        if (!Resto(antes[Cfg0], mexe).SequenceEqual(Resto(depois[Cfg0], mexe))) throw new FormatException("outra linha do server.cfg mudaria");
        Textos ea = Erros(va), ed = Erros(vd); foreach (string k in ed.Keys) if (!ea.ContainsKey(k) || ea[k] != ed[k]) throw new Aviso(ed[k] + " Nada foi salvo.");
    }
    static List<string> Resto(string t, HashSet<string> mexe)
    {
        Cfg c = new Cfg(t); List<string> r = new List<string>();
        foreach (Par p in c.Raiz.Itens) if (p.Chave == S && p.V.Itens != null) r.AddRange(p.V.Itens.Where(x => !mexe.Contains("s." + x.Chave)).Select(x => "s." + x.Chave + "=" + c.Cru(x.V))); else if (!mexe.Contains(p.Chave)) r.Add(p.Chave + "=" + c.Cru(p.V));
        return r;
    }

    /// <summary>Campos que dependem um do outro. A tela mostra o mesmo embaixo do campo.</summary>
    Textos Erros(Mapa v)
    {
        Textos r = new Textos(); Func<string, long> n = k => { try { return L(v[k]); } catch (FormatException) { return 0; } }; long g = n("s.GridSize"), m = n("s.MaxPlayers"), lim = n("maxPlayerCount"); object[] p = pistas.FirstOrDefault(x => L(x[0]) == n("s.TrackId"));
        if (p != null && g > L(p[2])) r["pista"] = p[1] + " tem lugar para " + p[2] + " carros, e o grid está com " + g + "."; if (g > lim) r["limite"] = "O grid (" + g + ") passa do limite de pilotos do servidor (" + lim + ")."; if (m > g) r["vagas"] = "As vagas para pilotos (" + m + ") passam do grid (" + g + ").";
        if ((string)v["campo"] == "multi") { object[] cl = Lista(v["classes"]); if (cl.Length == 0) r["classes"] = "Com várias classes, adicione pelo menos uma além da principal."; else if (cl.Any(x => L(x) == n("s.VehicleClassId"))) r["classes"] = "A classe principal está repetida em Outras classes."; }
        string[] pt = { "hostPort", "queryPort", "steamPort", "httpApiPort" }; if (pt.Select(n).Distinct().Count() < pt.Length) r["portas"] = "Duas portas do servidor estão com o mesmo número."; return r;
    }

    // ------------------------------------------------------------------ cópias
    static readonly Regex Id = new Regex("^\\d{4}-\\d\\d-\\d\\d_\\d{6}(-\\d+)?$");
    /// <summary>Guarda os arquivos como estão, com a lista do que vai mudar. Têm as senhas: ficam só neste PC.</summary>
    string Guarda(Textos a, string[] frases)
    {
        string b = DateTime.Now.ToString("yyyy-MM-dd_HHmmss"), id = b; for (int i = 2; Directory.Exists(Path.Combine(copias, id)); i++) id = b + "-" + i;
        string d = Path.Combine(copias, id); Directory.CreateDirectory(d); Textos nomes = new Textos(); int n = 0;
        foreach (string k in a.Keys.Where(x => a[x] != null)) { string f = k == Cfg0 ? Cfg0 : (++n) + "_" + Path.GetFileName(k); File.WriteAllText(Path.Combine(d, f), a[k], Cfg.L1); nomes[f] = k; }
        File.WriteAllText(Path.Combine(d, "copia.json"), Js().Serialize(new { arquivos = nomes, mudancas = frases }), new UTF8Encoding(false)); return id;
    }
    object[] Copias()
    {
        if (!Directory.Exists(copias)) return new object[0];
        return Directory.GetDirectories(copias).Select(Path.GetFileName).Where(x => Id.IsMatch(x) && File.Exists(Path.Combine(copias, x, "copia.json"))).OrderByDescending(x => x, StringComparer.Ordinal).Take(20).Select(x => (object)new { id = x, quando = DateTime.ParseExact(x.Substring(0, 17), "yyyy-MM-dd_HHmmss", Inv).ToString("dd/MM/yyyy, HH:mm"), mudancas = Lista(V(Info(x), "mudancas")) }).ToArray();
    }
    Mapa Info(string id) { if (!Id.IsMatch(id ?? "") || !File.Exists(Path.Combine(copias, id, "copia.json"))) throw new Aviso("Não achei essa cópia."); return Js().Deserialize<Mapa>(File.ReadAllText(Path.Combine(copias, id, "copia.json"), Encoding.UTF8)); }

    /// <summary>A cópia, com a senha para entrar de agora: ela é da aba Ligar e não volta atrás junto.</summary>
    Textos DaCopia(string id, Textos agora)
    {
        Mapa nomes = (Mapa)Info(id)["arquivos"]; Textos r = new Textos(); foreach (string f in nomes.Keys) r[(string)nomes[f]] = File.ReadAllText(Path.Combine(copias, id, f), Cfg.L1);
        Cfg c = Le(agora, Cfg0); No s = c.Em("password"); r[Cfg0] = s == null ? Cfg.Tira(r[Cfg0], Raiz, "password") : Cfg.Poe(r[Cfg0], Raiz, "password", c.Cru(s)); return r;
    }

    /// <summary>O que mudaria ao voltar a uma cópia. Os valores vão para a tela, que escreve as frases.</summary>
    public object Compara(string id)
    {
        lock (trava)
        {
            Textos a = LeArquivos(), c = DaCopia(id, a); bool senhas = !Igual(Valores(a, true)["httpApiUsers"], Valores(c, true)["httpApiUsers"]) && Igual(Valores(a, false)["httpApiUsers"], Valores(c, false)["httpApiUsers"]);
            return new { valores = Valores(c, false), senhas = senhas, igual = c.Keys.All(k => a.ContainsKey(k) && a[k] == c[k]) };
        }
    }
    public object Volta(string id)
    {
        lock (trava)
        {
            Textos a = LeArquivos(), c = DaCopia(id, a); foreach (string k in c.Keys) if (!a.ContainsKey(k)) a[k] = Abre(k); // um arquivo que o server.cfg de agora não cita mais
            string nova = Guarda(a, new[] { "Volta à cópia de " + DateTime.ParseExact(id.Substring(0, 17), "yyyy-MM-dd_HHmmss", Inv).ToString("dd/MM/yyyy, HH:mm") }); Escreve(a, c); return new { copia = nova };
        }
    }

    /// <summary>Troca os arquivos que mudaram, o server.cfg por último. Se um falhar, os outros voltam.</summary>
    void Escreve(Textos antes, Textos depois)
    {
        List<string> feitos = new List<string>();
        try { foreach (string k in depois.Keys.Where(x => depois[x] != null && (antes.ContainsKey(x) ? antes[x] : Abre(x)) != depois[x]).OrderBy(x => x == Cfg0 ? 1 : 0).ToArray()) { Troca(Caminho(k), depois[k]); feitos.Add(k); } }
        catch (Exception) { foreach (string k in feitos) if (antes.ContainsKey(k) && antes[k] != null) try { Troca(Caminho(k), antes[k]); } catch (Exception) { } throw; }
    }
    static void Troca(string arq, string t) { string tmp = arq + ".hub-novo"; File.WriteAllText(tmp, t, Cfg.L1); if (File.Exists(arq)) File.Replace(tmp, arq, null); else File.Move(tmp, arq); }
}
