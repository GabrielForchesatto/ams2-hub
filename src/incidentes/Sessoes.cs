// As sessões que o addon grava: um arquivo .jsonl por sessão, uma linha de JSON por acontecimento.
// O addon só pode gravar na pasta dele; daqui elas são copiadas para dados\incidentes e nunca apagadas.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

class Lance { public DateTime Hora; public string Tipo, Piloto, Steam, Outro, SteamOutro, Motivo, Detalhe; public int Forca, Pontos, Total; }

class Sessao
{
    public string Id, Nome; public long Tamanho; public readonly List<Lance> Lances = new List<Lance>();
    /// <summary>Steam (ou nome, se não houver) e o último nome que o piloto usou.</summary>
    public readonly Dictionary<string, string> Pilotos = new Dictionary<string, string>();
}

class Sessoes
{
    const string Todas = "todas"; const int MaximoNaTela = 300;
    static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");
    static readonly string[] Culpa = { "atras", "mergulho", "fechou", "volta", "tirou", "rodou", "freou" };
    readonly string pasta; readonly object trava = new object(); readonly Dictionary<string, Sessao> lidas = new Dictionary<string, Sessao>();

    public Sessoes(string p) { pasta = p; }

    /// <summary>Copia o que cresceu desde a última vez. Se o arquivo do servidor sumir, a cópia fica.</summary>
    public void Copia(string origem)
    {
        if (!Directory.Exists(origem)) return;
        foreach (FileInfo f in new DirectoryInfo(origem).GetFiles("*.jsonl"))
        {
            FileInfo c = new FileInfo(Path.Combine(pasta, f.Name)); f.Refresh(); if (c.Exists && c.Length >= f.Length) continue;
            byte[] b; using (FileStream s = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { MemoryStream m = new MemoryStream(); s.CopyTo(m); b = m.ToArray(); }
            lock (trava) { string tmp = c.FullName + ".novo"; File.WriteAllBytes(tmp, b); if (c.Exists) File.Replace(tmp, c.FullName, null); else File.Move(tmp, c.FullName); }
        }
    }

    // ------------------------------------------------------------------ leitura
    static string T(Dictionary<string, object> d, string k) { object o; return d.TryGetValue(k, out o) && o != null ? Convert.ToString(o, CultureInfo.InvariantCulture) : ""; }
    static int N(Dictionary<string, object> d, string k) { double x; return double.TryParse(T(d, k), NumberStyles.Float, CultureInfo.InvariantCulture, out x) ? (int)Math.Round(x) : 0; }
    static DateTime H(Dictionary<string, object> d) { DateTime h; return DateTime.TryParseExact(T(d, "hora"), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out h) ? h : DateTime.MinValue; }

    static string NomeDa(string fase, string pista, DateTime h)
    {
        Match m = Regex.Match(fase, "^(race|qualifying|practice)(\\d*)$"); string f = !m.Success ? "sessão" : m.Groups[1].Value == "race" ? "corrida" : m.Groups[1].Value == "qualifying" ? "classificação" : "treino";
        if (m.Success && m.Groups[2].Value != "" && m.Groups[2].Value != "1") f += " " + m.Groups[2].Value;
        return (h == DateTime.MinValue ? "" : h.ToString(h.Year == DateTime.Now.Year ? "dd/MM HH:mm" : "dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture) + ", ") + f + (pista == "" ? "" : " em " + pista);
    }

    static string Arruma(string d) { return Regex.Replace(Regex.Replace(d.Replace(" atras", " atrás"), "(\\d)\\.(\\d)", "$1,$2"), "[+-]0(?= km/h)", "0"); }

    static Sessao Le(FileInfo f)
    {
        Sessao s = new Sessao(); s.Id = Path.GetFileNameWithoutExtension(f.Name); s.Tamanho = f.Length; s.Nome = s.Id; JavaScriptSerializer js = new JavaScriptSerializer(); js.MaxJsonLength = 1 << 26;
        foreach (string l in File.ReadAllLines(f.FullName, Encoding.UTF8))
        {
            Dictionary<string, object> d; try { d = js.Deserialize<Dictionary<string, object>>(l); } catch (Exception) { continue; } // última linha ainda pela metade
            if (d == null) continue; string tipo = T(d, "tipo");
            if (tipo == "sessao") { s.Nome = NomeDa(T(d, "fase"), T(d, "pista"), H(d)); continue; }
            if (tipo == "ajuste") continue;
            if (tipo == "fim")
            {
                object ps; System.Collections.IEnumerable lista = d.TryGetValue("pilotos", out ps) ? ps as System.Collections.IEnumerable : null; if (lista == null) continue;
                foreach (object o in lista) { Dictionary<string, object> p = o as Dictionary<string, object>; if (p != null) Anota(s, T(p, "steam"), T(p, "piloto")); }
                continue;
            }
            Lance x = new Lance(); x.Tipo = tipo; x.Hora = H(d); x.Piloto = T(d, "piloto"); x.Steam = T(d, "steam"); x.Outro = T(d, "outro"); x.SteamOutro = T(d, "steam_outro"); x.Motivo = T(d, "motivo"); x.Detalhe = Arruma(T(d, "detalhe")); x.Forca = N(d, "forca"); x.Pontos = N(d, "pontos"); x.Total = N(d, "total");
            if (tipo == "aviso") x.Detalhe = x.Total + " pontos";
            s.Lances.Add(x); Anota(s, x.Steam, x.Piloto); Anota(s, x.SteamOutro, x.Outro);
        }
        return s;
    }
    /// <summary>Sem o número da Steam é carro da IA, que não entra na lista de pilotos.</summary>
    static void Anota(Sessao s, string steam, string nome) { if (steam != "" && nome != "") s.Pilotos[Chave(steam, nome)] = nome; }
    static string Chave(string steam, string nome) { return steam == "" || steam == "0" ? nome : steam; }

    /// <summary>Todas as sessões guardadas, da mais nova para a mais velha. Só relê o arquivo que cresceu.</summary>
    List<Sessao> Tudo()
    {
        lock (trava)
        {
            List<Sessao> r = new List<Sessao>();
            foreach (FileInfo f in new DirectoryInfo(pasta).GetFiles("*.jsonl").OrderByDescending(x => x.Name, StringComparer.Ordinal))
            {
                Sessao s; if (!lidas.TryGetValue(f.Name, out s) || s.Tamanho != f.Length) lidas[f.Name] = s = Le(f); r.Add(s);
            }
            return r;
        }
    }

    public object[] Lista()
    {
        List<object> r = Tudo().Select(s => (object)new { id = s.Id, nome = s.Nome }).ToList(); if (r.Count > 1) r.Insert(0, new { id = Todas, nome = "Todas as sessões" }); return r.ToArray();
    }

    List<Sessao> Pega(string id) { List<Sessao> t = Tudo(); if (id != Todas) t = t.Where(s => s.Id == id).ToList(); if (t.Count == 0) throw new Aviso("Não achei essa sessão."); return t; }

    // ------------------------------------------------------------------ resultado
    class Conta { public string nome; public int pontos, causou, sofreu, muro, saidas; public bool expulso; }

    public object Mostra(string id)
    {
        List<Sessao> ss = Pega(id); Dictionary<string, Conta> cs = new Dictionary<string, Conta>();
        // Da mais nova para a mais velha: vale o nome mais recente.
        foreach (Sessao s in ss) foreach (KeyValuePair<string, string> p in s.Pilotos) if (!cs.ContainsKey(p.Key)) cs[p.Key] = new Conta { nome = p.Value };
        Conta nada = new Conta(); Func<string, string, Conta> de = delegate(string steam, string nome) { Conta c; return steam != "" && cs.TryGetValue(Chave(steam, nome), out c) ? c : nada; };
        foreach (Lance l in ss.SelectMany(s => s.Lances))
        {
            Conta p = de(l.Steam, l.Piloto); p.pontos += l.Pontos;
            if (l.Tipo == "expulsao") p.expulso = true;
            else if (l.Tipo == "muro") { if (l.Motivo == "muro") p.muro++; }
            else if (l.Tipo == "saida") { if (l.Motivo == "saida") p.saidas++; }
            else if (l.Tipo != "toque" && Culpa.Contains(l.Motivo)) { p.causou++; de(l.SteamOutro, l.Outro).sofreu++; }
        }
        bool todas = id == Todas; IEnumerable<Lance> ls = todas ? ss.SelectMany(s => s.Lances.AsEnumerable().Reverse()) : ss[0].Lances; int quantos = ls.Count();
        ls = todas ? ls.Take(MaximoNaTela) : ls.Skip(Math.Max(0, quantos - MaximoNaTela));
        return new
        {
            pilotos = cs.Values.OrderByDescending(c => c.pontos).ThenByDescending(c => c.causou).ThenBy(c => c.nome, StringComparer.Create(Br, true)).ToArray(),
            lances = ls.Select(l => new { hora = l.Hora.ToString(todas ? "dd/MM HH:mm:ss" : "HH:mm:ss", CultureInfo.InvariantCulture), p = Atual(de(l.Steam, l.Piloto), l.Piloto), o = Atual(de(l.SteamOutro, l.Outro), l.Outro), motivo = l.Motivo, pontos = l.Pontos, detalhe = l.Detalhe }).ToArray(),
            quantos = quantos
        };
    }
    static string Atual(Conta c, string nome) { return c.nome ?? nome; }

    // ------------------------------------------------------------------ planilha
    static readonly Dictionary<string, string> Frases = new Dictionary<string, string>
    {
        { "atras", "Bateu atrás" }, { "mergulho", "Mergulhou" }, { "mergulho_limpo", "Mergulhou e encostou, mas o outro seguiu normal" }, { "fechou", "Fechou" }, { "volta", "Voltou para a pista em cima do outro" },
        { "tirou", "Tirou o outro da pista com um toque" }, { "rodou", "Fez o outro rodar" }, { "freou", "Freou sem motivo" }, { "acidente_frente", "Batida: o da frente freou por um acidente ou carro lento" }, { "perdeu", "Batida: o da frente rodou sozinho" },
        { "disputa", "Toque de disputa" }, { "empurrado", "Foi empurrado para cima do outro" }, { "parado", "Batida em carro parado na pista" }, { "sentidos", "Batida em sentidos diferentes" }, { "sem_dados", "Batida sem a posição dos carros" },
        { "muro", "Bateu no muro" }, { "saida", "Saiu da pista" }, { "consequencia", "Muro ou saída depois de ser batido" }, { "aviso", "Recebeu aviso" }, { "expulso", "Foi expulso" }
    };
    /// <summary>Um nome de piloto que comece com = + - @ seria lido pelo Excel como fórmula.</summary>
    static string Cel(string t) { t = Regex.Replace(t ?? "", "[\\x00-\\x1f]", " "); if (Regex.IsMatch(t, "^[=+\\-@]")) t = "'" + t; return t.IndexOfAny(new[] { ';', '"', '\'' }) >= 0 ? "\"" + t.Replace("\"", "\"\"") + "\"" : t; }
    /// <summary>O número da Steam tem 17 algarismos e o Excel só guarda 15; assim ele fica como texto.</summary>
    static string Num(string steam) { return Regex.IsMatch(steam ?? "", "^\\d{5,}$") ? "=\"" + steam + "\"" : ""; }

    public string Planilha(string id)
    {
        List<Sessao> ss = Pega(id); StringBuilder t = new StringBuilder("Sessão;Data;Hora;Piloto;Outro piloto;O que aconteceu;Pontos;Total do piloto;Força;Detalhe;Steam do piloto;Steam do outro\r\n");
        foreach (Sessao s in ss.AsEnumerable().Reverse()) foreach (Lance l in s.Lances)
        {
            string f; if (!Frases.TryGetValue(l.Motivo, out f)) f = l.Motivo;
            t.Append(string.Join(";", new[] { Cel(s.Nome), l.Hora.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), l.Hora.ToString("HH:mm:ss", CultureInfo.InvariantCulture), Cel(l.Piloto), Cel(l.Outro), Cel(f), l.Pontos.ToString(), l.Total.ToString(), l.Forca.ToString(), Cel(l.Detalhe), Num(l.Steam), Num(l.SteamOutro) })).Append("\r\n");
        }
        string p = Path.Combine(pasta, "planilhas"), nome = id == Todas ? "todas-as-sessoes" : ss[0].Id, a = Path.Combine(p, nome + ".csv"); Directory.CreateDirectory(p);
        // Se a planilha anterior ainda está aberta no Excel, grava ao lado.
        try { File.WriteAllText(a, t.ToString(), new UTF8Encoding(true)); } catch (IOException) { a = Path.Combine(p, nome + DateTime.Now.ToString("_HHmmss") + ".csv"); File.WriteAllText(a, t.ToString(), new UTF8Encoding(true)); }
        return a;
    }
}
