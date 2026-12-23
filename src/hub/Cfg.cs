// O formato dos arquivos do servidor dedicado: parecido com JSON, com comentários, vírgulas opcionais e chaves sem aspas.
// Cada mudança troca só o pedaço do valor; comentários, ordem, espaços e o que o hub não conhece ficam como estavam.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>Um valor do arquivo e onde ele está. T: 'o' objeto, 'l' lista, 't' texto, 'n' número, 'b' true, false ou null.</summary>
class No
{
    public char T; public int Ini, Fim; public bool Solto; public List<Par> Itens; // Solto: a raiz sem { }
    public Par Acha(string chave) { return Itens == null ? null : Itens.LastOrDefault(p => p.Chave == chave); } // repetido: vale o último
}
class Par { public string Chave; public int Ini, FimChave; public No V; }

class Cfg
{
    // Lido byte a byte (Latin-1) para devolver o arquivo exatamente como estava.
    public static readonly Encoding L1 = Encoding.GetEncoding(28591); static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    public readonly string T; public readonly No Raiz; int p;

    public Cfg(string texto)
    {
        T = texto; if (T.StartsWith("\u00EF\u00BB\u00BF", StringComparison.Ordinal)) p = 3; // marca de UTF-8
        Pula(false);
        if (p < T.Length && (T[p] == '{' || T[p] == '[')) { Raiz = Valor(); Pula(true); if (p < T.Length) throw Erro("sobrou texto depois do fim"); }
        else { Raiz = new No { T = 'o', Solto = true, Ini = p }; Raiz.Itens = Pares('\0'); Raiz.Fim = T.Length; }
    }

    // ------------------------------------------------------------------ leitura
    FormatException Erro(string m) { return new FormatException("linha " + (T.Take(Math.Min(p, T.Length)).Count(c => c == '\n') + 1) + ": " + m); }

    /// <summary>Passa por espaços e comentários; com virgulas, também pelas vírgulas, que são opcionais.</summary>
    void Pula(bool virgulas)
    {
        while (p < T.Length)
        {
            char c = T[p];
            if (char.IsWhiteSpace(c) || (virgulas && c == ',')) p++;
            else if (c == '/' && p + 1 < T.Length && T[p + 1] == '/') { while (p < T.Length && T[p] != '\n') p++; }
            else if (c == '/' && p + 1 < T.Length && T[p + 1] == '*') { int f = T.IndexOf("*/", p + 2, StringComparison.Ordinal); if (f < 0) throw Erro("comentário sem fim"); p = f + 2; }
            else return;
        }
    }

    List<Par> Pares(char fim)
    {
        List<Par> r = new List<Par>();
        while (true)
        {
            Pula(true); if (p >= T.Length) { if (fim == '\0') return r; throw Erro("falta fechar com " + fim); }
            if (T[p] == fim) { p++; return r; }
            Par x = new Par { Ini = p };
            if (fim != ']')
            {
                if (T[p] == '"') x.Chave = Texto(Aspas());
                else { int i = p; while (p < T.Length && (char.IsLetterOrDigit(T[p]) || T[p] == '_')) p++; if (p == i) throw Erro("esperava o nome de um campo"); x.Chave = T.Substring(i, p - i); }
                x.FimChave = p; Pula(false); if (p >= T.Length || T[p] != ':') throw Erro("falta : depois de " + x.Chave); p++; Pula(false);
            }
            x.V = Valor(); r.Add(x);
        }
    }

    No Valor()
    {
        if (p >= T.Length) throw Erro("falta um valor");
        No n = new No { Ini = p }; char c = T[p];
        if (c == '{' || c == '[') { p++; n.T = c == '{' ? 'o' : 'l'; n.Itens = Pares(c == '{' ? '}' : ']'); }
        else if (c == '"') { n.T = 't'; Aspas(); }
        else
        {
            Match m = Regex.Match(T.Substring(p, Math.Min(64, T.Length - p)), "^(?:(-?\\d+(?:\\.\\d+)?(?:[eE][-+]?\\d+)?)|true|false|null)(?![\\w.])"); if (!m.Success) throw Erro("valor desconhecido");
            n.T = m.Groups[1].Success ? 'n' : 'b'; p += m.Length;
        }
        n.Fim = p; return n;
    }
    string Aspas() { int i = p++; while (p < T.Length && T[p] != '"') { if (T[p] == '\n') throw Erro("texto sem aspas no fim"); p += T[p] == '\\' ? 2 : 1; } if (p >= T.Length) throw Erro("texto sem aspas no fim"); p++; return T.Substring(i + 1, p - i - 2); }

    /// <summary>Os acentos do arquivo estão em UTF-8; se não estiverem, fica como foi lido.</summary>
    static string Texto(string l1) { try { return Utf8.GetString(L1.GetBytes(l1)); } catch (ArgumentException) { return l1; } }

    public string Cru(No n) { return T.Substring(n.Ini, n.Fim - n.Ini); }
    public string Le(No n) { return n == null ? null : n.T == 't' ? Texto(T.Substring(n.Ini + 1, n.Fim - n.Ini - 2)) : Cru(n); }
    public No Em(params string[] caminho) { No n = Raiz; foreach (string k in caminho) { Par x = n.Acha(k); if (x == null) return null; n = x.V; } return n; }

    /// <summary>Os comentários, na ordem. Serve para conferir que nenhum se perdeu.</summary>
    public List<string> Comentarios() { return Regex.Matches(T, "\"(?:\\\\.|[^\"\\\\\\r\\n])*\"|(//[^\\r\\n]*|/\\*.*?\\*/)", RegexOptions.Singleline).Cast<Match>().Where(m => m.Groups[1].Success).Select(m => m.Value).ToList(); }

    // ------------------------------------------------------------------ como escrever um valor
    public static string Aspa(string s)
    {
        if (s.Any(c => c < 32 || c == 127 || c == '"' || c == '\\')) throw new Aviso("Não use aspas nem barra invertida em \"" + s.Replace("\"", "'") + "\". Nada foi salvo.");
        return "\"" + L1.GetString(Utf8.GetBytes(s)) + "\"";
    }
    public static string Num(decimal n) { return n.ToString("0.######", CultureInfo.InvariantCulture); }

    // ------------------------------------------------------------------ mudanças: cada uma devolve o texto novo, que é lido de novo na seguinte
    static string Corta(string t, int ini, int fim, string novo) { return t.Substring(0, ini) + novo + t.Substring(fim); }
    string Quebra { get { return T.Contains("\r\n") || !T.Contains("\n") ? "\r\n" : "\n"; } }
    int InicioLinha(int i) { int k = i > 0 ? T.LastIndexOf('\n', i - 1) : -1; return k + 1; }
    int FimLinha(int i) { int k = T.IndexOf('\n', i); if (k < 0) return T.Length; return k > 0 && T[k - 1] == '\r' && k - 1 >= i ? k - 1 : k; }
    string Recuo(int i) { int a = InicioLinha(i), b = a; while (b < T.Length && (T[b] == ' ' || T[b] == '\t')) b++; return T.Substring(a, b - a); }
    /// <summary>Posição da vírgula logo depois de um valor, ou -1.</summary>
    int Virgula(int i) { while (i < T.Length && char.IsWhiteSpace(T[i])) i++; return i < T.Length && T[i] == ',' ? i : -1; }

    public static string TrocaItem(string t, string[] pai, int i, string valor) { No n = new Cfg(t).Em(pai).Itens[i].V; return Corta(t, n.Ini, n.Fim, valor); }
    public static string TrocaChave(string t, string[] pai, int i, string chave) { Par x = new Cfg(t).Em(pai).Itens[i]; return Corta(t, x.Ini, x.FimChave, Aspa(chave)); }

    /// <summary>Muda o valor de um campo. Se ele estiver repetido, muda todos; se não existir, acrescenta no fim do objeto.</summary>
    public static string Poe(string t, string[] pai, string chave, string valor)
    {
        Cfg c = new Cfg(t); No o = c.Em(pai); if (o == null || o.T != 'o') throw new FormatException("falta " + string.Join(".", pai));
        List<Par> xs = o.Itens.Where(x => x.Chave == chave).ToList(); if (xs.Count == 0) return Junta(t, pai, (o.Solto ? chave : Aspa(chave)) + " : " + valor);
        foreach (Par x in Enumerable.Reverse(xs)) if (c.Cru(x.V) != valor) t = Corta(t, x.V.Ini, x.V.Fim, valor);
        return t;
    }

    public static string Tira(string t, string[] pai, string chave)
    {
        while (true) { No o = new Cfg(t).Em(pai); int i = o == null ? -1 : o.Itens.FindIndex(x => x.Chave == chave); if (i < 0) return t; t = TiraItem(t, pai, i); }
    }

    /// <summary>Acrescenta um item no fim de uma lista ou objeto, no mesmo jeito de escrever dos vizinhos.</summary>
    public static string Junta(string t, string[] pai, string item)
    {
        Cfg c = new Cfg(t); No o = c.Em(pai); string nl = c.Quebra;
        if (o.Solto) return t.TrimEnd(' ', '\t', '\r', '\n') + nl + nl + item + nl;
        int fecha = o.Fim - 1;
        if (o.Itens.Count == 0)
        {
            string dentro = t.Substring(o.Ini + 1, fecha - o.Ini - 1); if (!dentro.Contains("\n")) return Corta(t, o.Ini + 1, fecha, " " + item + " ");
            int lin = c.InicioLinha(fecha); return Corta(t, lin, lin, c.Recuo(fecha) + "    " + item + nl);
        }
        Par ultimo = o.Itens[o.Itens.Count - 1]; int v = c.Virgula(ultimo.V.Fim), depois = v >= 0 ? v + 1 : ultimo.V.Fim, eol = c.FimLinha(depois); string resto = t.Substring(depois, eol - depois).Trim();
        if (fecha < eol || (resto.Length > 0 && !resto.StartsWith("//"))) return Corta(t, depois, depois, (v >= 0 ? " " : ", ") + item);
        t = Corta(t, eol, eol, nl + c.Recuo(ultimo.Ini) + item + (v >= 0 ? "," : ""));
        return v >= 0 ? t : Corta(t, ultimo.V.Fim, ultimo.V.Fim, ",");
    }

    /// <summary>Tira um item e uma vírgula. A linha que ficar vazia sai junto; comentário fica.</summary>
    public static string TiraItem(string t, string[] pai, int i)
    {
        Cfg c = new Cfg(t); No o = c.Em(pai); Par x = o.Itens[i]; int v = c.Virgula(x.V.Fim), ini = x.Ini, fim = v >= 0 ? v + 1 : x.V.Fim, antes = -1;
        if (v < 0 && i == o.Itens.Count - 1 && i > 0) antes = c.Virgula(o.Itens[i - 1].V.Fim); // era o último, sem vírgula: a do anterior sobra
        if (antes >= 0 && t.Substring(antes + 1, ini - antes - 1).Trim(' ').Length == 0) { ini = antes; antes = -1; } // na mesma linha: a vírgula do anterior sai junto
        int a = c.InicioLinha(ini), b = c.FimLinha(fim);
        if (t.Substring(a, ini - a).Trim().Length == 0 && t.Substring(fim, b - fim).Trim().Length == 0 && a > o.Ini && b < o.Fim) { ini = a; fim = b < t.Length && t[b] == '\r' ? b + 2 : Math.Min(b + 1, t.Length); }
        else if (v >= 0) while (fim < b && t[fim] == ' ' && ini > 0 && t[ini - 1] == ' ') fim++;
        t = Corta(t, ini, fim, ""); return antes >= 0 && antes < ini ? Corta(t, antes, antes + 1, "") : t;
    }
}
