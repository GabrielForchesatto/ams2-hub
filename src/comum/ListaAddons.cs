// A lista luaApiAddons do server.cfg: liga e desliga um addon sem mexer no resto do arquivo.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

class ListaAddons
{
    // Lido byte a byte (Latin-1) para devolver o arquivo exatamente como estava, menos a linha do addon.
    static readonly Encoding L1 = Encoding.GetEncoding(28591);
    readonly string pasta, cfg, nome, comentario, copia; readonly object trava = new object(); bool ativado; DateTime lido;

    /// <param name="final">Final do nome da cópia feita na primeira mudança, como "antes-incidentes".</param>
    public ListaAddons(string pastaServidor, string addon, string comenta, string final) { pasta = pastaServidor; cfg = Path.Combine(pasta, "server.cfg"); nome = addon; comentario = comenta; copia = cfg + "." + final; }

    /// <summary>Onde está cada nome e cada vírgula, sem contar os comentários.</summary>
    class Lista
    {
        public readonly List<Match> Nomes = new List<Match>(); public readonly List<int> Virgulas = new List<int>(); public readonly int Inicio = -1;
        public Lista(string t)
        {
            // Consome comentários e textos inteiros, para um colchete ou nome comentado não enganar.
            bool achou = false, dentro = false;
            foreach (Match m in Regex.Matches(t, "//[^\\r\\n]*|/\\*.*?\\*/|\"[^\"\\r\\n]*\"|\\bluaApiAddons\\s*:\\s*\\[|[\\],]", RegexOptions.Singleline))
            {
                if (m.Value.StartsWith("/")) continue;
                if (!achou) { if (m.Value.StartsWith("luaApiAddons")) { achou = dentro = true; Inicio = m.Index + m.Length; } continue; }
                if (!dentro) continue;
                if (m.Value == "]") dentro = false; else if (m.Value == ",") Virgulas.Add(m.Index); else Nomes.Add(m);
            }
            if (!achou || dentro) Inicio = -1;
        }
        public Match Acha(string nome) { return Nomes.FirstOrDefault(m => m.Value == "\"" + nome + "\""); }
        public string[] Textos { get { return Nomes.Select(m => m.Value).ToArray(); } }
    }

    public bool Ativado
    {
        get
        {
            lock (trava)
            {
                try { DateTime d = File.GetLastWriteTimeUtc(cfg); if (d != lido) { ativado = new Lista(File.ReadAllText(cfg, L1)).Acha(nome) != null; lido = d; } } catch (IOException) { }
                return ativado;
            }
        }
    }
    /// <summary>Quando o server.cfg mudou pela última vez. O servidor só lê o arquivo ao iniciar.</summary>
    public DateTime Mudou { get { return File.GetLastWriteTime(cfg); } }

    public void Ativa(bool on)
    {
        lock (trava)
        {
            if (!File.Exists(cfg)) throw new Aviso("Não achei o server.cfg em " + pasta + ".");
            if (on && !File.Exists(Path.Combine(pasta, @"lua\" + nome + @"\" + nome + ".lua"))) throw new Aviso("Falta o addon " + nome + " na pasta lua do servidor. Nada foi mudado.");
            string t = File.ReadAllText(cfg, L1), n = Troca(t, on); if (n == t) return;
            if (!File.Exists(copia)) File.Copy(cfg, copia);
            string tmp = cfg + ".hub-novo"; File.WriteAllText(tmp, n, L1); File.Replace(tmp, cfg, null); lido = DateTime.MinValue;
        }
    }

    string Troca(string t, bool on)
    {
        Lista l = new Lista(t); if (l.Inicio < 0) throw new Aviso("O server.cfg não tem a lista luaApiAddons como esperado. Nada foi mudado.");
        if (on && !Regex.IsMatch(t, "^[ \\t]*enableLuaApi[ \\t]*:[ \\t]*true\\b", RegexOptions.Multiline)) throw new Aviso("O server.cfg está com enableLuaApi desligado, e sem ele nenhum addon funciona. Nada foi mudado.");
        Match eu = l.Acha(nome); if (on == (eu != null)) return t;
        string nl = t.Contains("\r\n") ? "\r\n" : "\n", bloco = nl + nl + "    " + comentario + nl + "    \"" + nome + "\"", n;
        string[] quero = on ? l.Textos.Concat(new[] { "\"" + nome + "\"" }).ToArray() : l.Textos.Where(x => x != "\"" + nome + "\"").ToArray();
        if (on)
        {
            Match ultimo = l.Nomes.LastOrDefault(); int depois = ultimo == null ? -1 : ultimo.Index + ultimo.Length, sobra = l.Virgulas.Where(v => v >= depois).DefaultIfEmpty(-1).First();
            n = ultimo == null ? t.Insert(l.Inicio, bloco) : sobra >= 0 ? t.Insert(sobra + 1, bloco) : t.Insert(depois, "," + bloco);
        }
        else if (t.Contains("," + bloco)) n = t.Replace("," + bloco, "");
        else
        {
            // Foi posto à mão, ou há outro addon depois: tira o nome e uma vírgula, sem mexer nos comentários dos outros.
            int antes = l.Virgulas.Where(v => v < eu.Index).DefaultIfEmpty(-1).Last(), depois = l.Virgulas.Where(v => v > eu.Index).DefaultIfEmpty(-1).First();
            n = depois >= 0 ? t.Remove(depois, 1).Remove(eu.Index, eu.Length) : t.Remove(eu.Index, eu.Length); if (depois < 0 && antes >= 0) n = n.Remove(antes, 1);
        }
        if (!new Lista(n).Textos.SequenceEqual(quero)) throw new Aviso("Não consegui mudar a lista de addons do server.cfg com segurança. Nada foi mudado.");
        return n;
    }
}
