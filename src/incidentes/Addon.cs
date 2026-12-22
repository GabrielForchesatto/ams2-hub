// O addon sms_incidents visto pelo hub: ligado no server.cfg ou não, e os ajustes que ele relê a cada 3 s.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

class Addon
{
    const string Nome = "sms_incidents";
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    public readonly string Saida; readonly string arqAjustes; readonly ListaAddons lista; readonly object trava = new object();

    public Addon(string pastaServidor) { lista = new ListaAddons(pastaServidor, Nome, "// Conta incidentes (AMS2 Hub, tela Incidentes)", "antes-incidentes"); Saida = Path.Combine(pastaServidor, @"lua_output\" + Nome); arqAjustes = Path.Combine(Saida, "ajustes.txt"); }

    public bool Ativado { get { return lista.Ativado; } }
    public void Ativa(bool on) { lista.Ativa(on); }

    /// <summary>O servidor que está rodando agora carregou o addon? O addon regrava carregado.txt ao iniciar.</summary>
    public bool Carregado(string exeServidor)
    {
        Process[] ps = Process.GetProcessesByName(exeServidor);
        try { FileInfo f = new FileInfo(Path.Combine(Saida, "carregado.txt")); return ps.Length > 0 && f.Exists && f.LastWriteTime >= ps[0].StartTime; }
        catch (InvalidOperationException) { return false; } // fechou neste instante
        catch (System.ComponentModel.Win32Exception) { return false; } // aberto como administrador: o Windows não diz desde quando
        finally { foreach (Process p in ps) p.Dispose(); }
    }

    // ------------------------------------------------------------------ ajustes
    static readonly string[] Modos = { "registrar", "avisar", "punir" };
    static readonly Dictionary<string, double> Numeros = new Dictionary<string, double>
    {
        { "pontos_contato", 2 }, { "pontos_forte", 4 }, { "pontos_muro", 3 }, { "pontos_saida", 1 }, { "pontos_disputa", 0 },
        { "conta_treino", 0 }, { "conta_classificacao", 1 }, { "conta_corrida", 1 }, { "saida_so_com_vantagem", 0 }, { "mergulho_so_prejuizo", 1 },
        { "chegando", 3 }, { "mergulho_distancia", 8 }, { "mergulho_velocidade", 20 }, { "freada_forte", 22 }, { "freada_antes", 80 }, { "mudanca_linha", 5 }, { "velocidade_parado", 30 },
        { "volta_pista_s", 3 }, { "consequencia_s", 4 }, { "empurrado_s", 2.5 }, { "intervalo_s", 6 }, { "forca_contato", 300 }, { "forca_forte", 800 }, { "forca_muro", 550 }
    };
    static readonly string[][] Degraus =
    {
        new[] { "7", "aviso", "AVISO {piloto}: {total}/{limite} pontos de incidente" },
        new[] { "13", "aviso", "ULTIMO AVISO {piloto}: {total}/{limite} pontos, faltam {faltam} para ser expulso" },
        new[] { "19", "expulsar", "{piloto} chegou a {total} pontos de incidente e sera expulso" }
    };

    public static Dictionary<string, object> Padrao()
    {
        Dictionary<string, object> r = Numeros.ToDictionary(x => x.Key, x => (object)x.Value); r["modo"] = "registrar";
        for (int i = 0; i < 3; i++) r["degrau" + i] = int.Parse(Degraus[i][0]); return r;
    }

    /// <summary>Lê o arquivo de ajustes. O que a tela não conhece (textos do chat, por exemplo) vai para "outros" e volta igual ao gravar.</summary>
    Dictionary<string, object> Le(List<string> outros, string[][] degraus)
    {
        Dictionary<string, object> r = Padrao(); for (int i = 0; i < 3; i++) degraus[i] = (string[])Degraus[i].Clone();
        if (!File.Exists(arqAjustes)) return r;
        List<string[]> ds = new List<string[]>();
        foreach (string l in Texto().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            int i = l.IndexOf('='); string k = i > 0 ? l.Substring(0, i) : "", v = l.Substring(i + 1); double x;
            if (k == "degrau") { string[] p = v.Split(new[] { '|' }, 3); int em; if (p.Length == 3 && int.TryParse(p[0], out em)) ds.Add(p); }
            else if (k == "modo") { if (Modos.Contains(v)) r[k] = v; }
            else if (Numeros.ContainsKey(k)) { if (double.TryParse(v, NumberStyles.Float, Inv, out x)) r[k] = x; }
            else if (k.Length > 0 && k != "degraus") outros.Add(l);
        }
        ds = ds.OrderBy(p => int.Parse(p[0])).ToList(); string[] fora = ds.LastOrDefault(p => p[1] == "expulsar"); List<string[]> avisos = ds.Where(p => p[1] != "expulsar").ToList();
        for (int i = 0; i < 2 && i < avisos.Count; i++) degraus[i] = avisos[i]; if (fora != null) degraus[2] = fora;
        for (int i = 0; i < 3; i++) r["degrau" + i] = int.Parse(degraus[i][0]);
        return r;
    }
    string Texto() { using (FileStream f = new FileStream(arqAjustes, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) return new StreamReader(f, Encoding.UTF8).ReadToEnd(); }

    public Dictionary<string, object> Ajustes() { lock (trava) return Le(new List<string>(), new string[3][]); }

    /// <summary>Muda só o que veio da tela.</summary>
    public void Grava(Dictionary<string, object> d)
    {
        lock (trava)
        {
            List<string> outros = new List<string>(); string[][] g = new string[3][]; Dictionary<string, object> a = Le(outros, g);
            foreach (string k in d.Keys)
            {
                if (k == "modo") { string m = Comum.S(d, k); if (!Modos.Contains(m)) throw new Aviso("Modo desconhecido. Nada foi salvo."); a[k] = m; continue; }
                if (!a.ContainsKey(k)) continue;
                double x; try { x = Convert.ToDouble(d[k], Inv); } catch (Exception) { throw new Aviso("Há um campo sem número. Nada foi salvo."); }
                if (double.IsNaN(x) || x < 0 || x > 10000) throw new Aviso("Use números de 0 a 10000. Nada foi salvo.");
                if ((k.StartsWith("pontos_") || k.StartsWith("degrau")) && x != Math.Floor(x)) throw new Aviso("Os pontos precisam ser números inteiros. Nada foi salvo.");
                a[k] = x;
            }
            int[] em = Enumerable.Range(0, 3).Select(i => Convert.ToInt32(a["degrau" + i])).ToArray();
            if (em[0] < 1 || em[0] >= em[1] || em[1] >= em[2]) throw new Aviso("Os avisos precisam vir antes da expulsão: aumente os pontos em ordem. Nada foi salvo.");
            StringBuilder s = new StringBuilder("modo=" + a["modo"] + "\n");
            foreach (string k in Numeros.Keys) s.Append(k + "=" + Convert.ToDouble(a[k]).ToString("0.###", Inv) + "\n");
            foreach (string l in outros) s.Append(l + "\n");
            s.Append("degraus=\n"); for (int i = 0; i < 3; i++) s.Append("degrau=" + em[i] + "|" + g[i][1] + "|" + g[i][2] + "\n");
            Directory.CreateDirectory(Saida); string tmp = arqAjustes + ".novo"; File.WriteAllText(tmp, s + "#fim\n", new UTF8Encoding(false));
            // O addon pode estar lendo neste instante; ele leva menos de 1 ms.
            for (int i = 0; ; i++) try { if (File.Exists(arqAjustes)) File.Replace(tmp, arqAjustes, null); else File.Move(tmp, arqAjustes); return; } catch (IOException) { if (i > 20) throw; Thread.Sleep(50); }
        }
    }
}
