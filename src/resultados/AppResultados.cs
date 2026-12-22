// Os resultados como app do AMS2 Hub: ativa o addon sms_stats, guarda as corridas e mostra o campeonato.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("AMS2 Hub: Resultados")]
[assembly: AssemblyProduct("AMS2 Hub")]
[assembly: AssemblyVersion("1.0.0.0")]

class AppResultados : App
{
    /// <summary>Sessões que ficam no servidor. O sms_stats regrava o arquivo inteiro a cada 2 minutos de corrida e o servidor espera: arquivo grande trava.</summary>
    const int NoServidor = 20;
    readonly Parte parte; readonly ListaAddons addon; readonly Corridas corridas; readonly Pagina pagina; readonly string pasta, arqAjustes, luaConfig; readonly object trava = new object();
    Ajustes ajustes; int feita = -1; DateTime gravado; volatile string erro = ""; string erroAjustes = "";

    public AppResultados(Parte p)
    {
        parte = p; pasta = Path.Combine(p.Raiz, @"dados\resultados"); arqAjustes = Path.Combine(p.Raiz, "resultados.json"); luaConfig = Path.Combine(p.PastaServidor, "lua_config");
        addon = new ListaAddons(p.PastaServidor, "sms_stats", "// Grava os resultados (AMS2 Hub, tela Resultados)", "antes-resultados"); corridas = new Corridas(pasta);
        pagina = new Pagina(Path.Combine(Path.GetDirectoryName(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\')), "web"));
        try { ajustes = Ajustes.Le(arqAjustes); } catch (Aviso x) { ajustes = new Ajustes(); erroAjustes = x.Message; }
        Thread t = new Thread(Olha); t.IsBackground = true; t.Start();
    }

    string Arquivo { get { return ajustes.arquivo.Length > 0 ? ajustes.arquivo : Path.Combine(luaConfig, "sms_stats_data.json"); } }

    /// <summary>De 10 em 10 segundos: guarda o que o servidor gravou de novo e atualiza a página de fora, se houver.</summary>
    void Olha()
    {
        for (; ; Thread.Sleep(10000)) try { Atualiza(); } catch (Exception x) { erro = x is Aviso ? x.Message : "Não consegui ler os resultados. " + x.Message; }
    }
    void Atualiza()
    {
        lock (trava)
        {
            string antigos = Path.Combine(pasta, "antigos"); if (Directory.Exists(antigos)) foreach (string a in Directory.GetFiles(antigos, "*.json").OrderBy(x => x)) corridas.Le(a);
            FileInfo f = new FileInfo(Arquivo); if (f.Exists && (DateTime.UtcNow - f.LastWriteTimeUtc).TotalSeconds > 2) corridas.Le(f.FullName);
            Fora(); erro = erroAjustes;
        }
    }
    void Fora()
    {
        if (ajustes.ver == "rede") { if (feita != corridas.Versao) pagina.Monta(corridas.Dados(ajustes), ajustes.titulo); pagina.Ouve(ajustes.endereco, ajustes.porta); } else pagina.Para();
        if (ajustes.ver == "site" && feita != corridas.Versao) { pagina.Monta(corridas.Dados(ajustes), ajustes.titulo); pagina.Grava(ajustes.pasta_site); gravado = DateTime.Now; }
        feita = corridas.Versao;
    }

    /// <summary>Com o servidor gravando ou com a página na rede, o programa não pode fechar.</summary>
    public override bool Ativo { get { return pagina.NaRede || (addon.Ativado && Comum.Rodando(parte.ExeServidor)); } }
    public override object Estado() { int n = corridas.Quantas; return new { on = Ativo, texto = n == 0 ? "Nenhuma corrida" : n == 1 ? "1 corrida" : n + " corridas", erro = erro }; }
    public override void Desliga() { pagina.Para(); }

    /// <summary>O servidor só lê o server.cfg ao iniciar.</summary>
    bool FaltaReiniciar()
    {
        Process[] ps = Process.GetProcessesByName(parte.ExeServidor);
        try { return ps.Length > 0 && ps[0].StartTime < addon.Mudou; } catch (InvalidOperationException) { return false; } catch (System.ComponentModel.Win32Exception) { return false; } finally { foreach (Process p in ps) p.Dispose(); }
    }

    /// <summary>Os dados já vêm prontos em texto: vão direto, sem passar pelo Pede.</summary>
    public override bool Bruto(HttpListenerContext c, string p)
    {
        if (p != "/dados" || c.Request.Headers["X-Hub"] != parte.Chave) return false;
        string t; lock (trava) t = corridas.Dados(ajustes); Comum.Envia(c, 200, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(t)); return true;
    }

    public override object Pede(string p, bool post, Dictionary<string, object> d)
    {
        if (!post && p == "tela")
        {
            bool ligado = Comum.Rodando(parte.ExeServidor), ativo = addon.Ativado;
            return new { ativo = ativo, ligado = ligado, reiniciar = ativo && ligado && FaltaReiniciar(), versao = corridas.Versao + "-" + Ajuste(), ajustes = ajustes, padrao = new Ajustes(), endereco = Pagina.Endereco(ajustes.endereco, ajustes.porta), gravado = gravado == DateTime.MinValue ? "" : gravado.ToString("dd/MM, HH:mm"), arquivo = arqAjustes };
        }
        if (post && p == "ajustes") { Salva(d); return Comum.Ok; }
        if (post && p == "ativar")
        {
            try { lock (trava) { if (Comum.B(d, "on")) { Encolhe(); addon.Ativa(true); } else addon.Ativa(false); } return Comum.Ok; }
            catch (UnauthorizedAccessException) { throw new Aviso("O Windows não deixou gravar na pasta do servidor. Nada foi mudado."); }
        }
        if (post && p == "planilha") { object l; d.TryGetValue("linhas", out l); string a = corridas.Planilha(Comum.S(d, "nome") ?? "Resultados", ((System.Collections.IEnumerable)l ?? new object[0]).Cast<object>().Select(x => ((System.Collections.IEnumerable)x).Cast<object>().ToArray())); Abre(a, "Nenhum programa deste PC abre a planilha. Ela está em " + a + "."); return new { arquivo = a }; }
        if (post && p == "pasta") { if (!Directory.Exists(ajustes.pasta_site)) throw new Aviso("A pasta do site ainda não existe. Salve os ajustes primeiro."); Abre(ajustes.pasta_site, "Não consegui abrir a pasta."); return Comum.Ok; }
        if (post && p == "escolher") return new { pasta = Escolhe(Comum.S(d, "pasta")) };
        throw new Aviso("Não encontrado.");
    }
    int Ajuste() { return ajustes.Texto().GetHashCode(); }

    void Salva(Dictionary<string, object> d)
    {
        lock (trava)
        {
            Ajustes n = Ajustes.Le(File.Exists(arqAjustes) && erroAjustes.Length == 0 ? arqAjustes : ""); // o que a tela não mostra (porta, endereço, arquivo) fica como está
            object o; Func<string, int, int> num = (k, v) => d.TryGetValue(k, out o) && o is int ? (int)o : v;
            n.ver = Comum.S(d, "ver") ?? n.ver; n.titulo = Comum.S(d, "titulo") ?? n.titulo; n.pasta_site = Comum.S(d, "pasta_site") ?? n.pasta_site; n.pole = num("pole", n.pole); n.volta = num("volta", n.volta);
            if (d.TryGetValue("pontos", out o)) { object[] l = ((System.Collections.IEnumerable)o).Cast<object>().ToArray(); if (l.Any(x => !(x is int))) throw new Aviso("Os pontos precisam ser números inteiros."); n.pontos = l.Cast<int>().ToArray(); }
            n.Confere(); Ajustes antes = ajustes; ajustes = n; feita = -1;
            try { Fora(); } catch (Aviso) { ajustes = antes; feita = -1; try { Fora(); } catch (Aviso) { } throw; } // o endereço ou a pasta não serviu: fica como estava
            if (erroAjustes.Length > 0) File.Copy(arqAjustes, arqAjustes + ".com-erro", true); // guarda o que não deu para ler
            Corridas.Troca(arqAjustes, n.Texto()); erroAjustes = erro = "";
        }
    }

    /// <summary>Guarda tudo aqui e deixa o servidor com poucas sessões. O arquivo grande fica copiado ao lado.</summary>
    void Encolhe()
    {
        string dadosServ = Path.Combine(luaConfig, "sms_stats_data.json"), cfg = Path.Combine(luaConfig, "sms_stats_config.json"), padrao = Path.Combine(parte.PastaServidor, @"lua\sms_stats\sms_stats_default_config.json");
        if (!corridas.Le(dadosServ)) throw new Aviso("O servidor está gravando os resultados agora. Tente de novo em alguns segundos.");
        string origem = File.Exists(cfg) ? cfg : padrao; if (!File.Exists(origem)) return; // addon diferente do que vem com o servidor: não mexe
        string t = File.ReadAllText(origem, Encoding.UTF8); Match m = Regex.Match(t, "(\"?history_length\"?\\s*:\\s*)(-?\\d+)"); if (!m.Success) return;
        int n = int.Parse(m.Groups[2].Value); if (n >= 1 && n <= NoServidor && origem == cfg) return;
        if (File.Exists(dadosServ) && !File.Exists(dadosServ + ".antes-resultados")) File.Copy(dadosServ, dadosServ + ".antes-resultados");
        if (origem == cfg && !File.Exists(cfg + ".antes-resultados")) File.Copy(cfg, cfg + ".antes-resultados");
        Directory.CreateDirectory(luaConfig); Corridas.Troca(cfg, t.Remove(m.Groups[2].Index, m.Groups[2].Length).Insert(m.Groups[2].Index, NoServidor.ToString()));
    }

    string Escolhe(string atual)
    {
        if (parte.PortaHub != 8793) return atual ?? ""; // em teste, não abre janelas
        string r = ""; Thread t = new Thread(delegate() { using (Form f = new Form { TopMost = true, ShowInTaskbar = false, Opacity = 0, StartPosition = FormStartPosition.CenterScreen }) using (FolderBrowserDialog b = new FolderBrowserDialog()) { f.Show(); f.Activate(); b.Description = "Pasta do site. Escolha uma vazia ou crie uma nova."; if (Directory.Exists(atual)) b.SelectedPath = atual; if (b.ShowDialog(f) == DialogResult.OK) r = b.SelectedPath; } });
        t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join(); return r;
    }
    void Abre(string o, string falha)
    {
        if (parte.PortaHub != 8793) return;
        try { using (Process.Start(new ProcessStartInfo(o) { UseShellExecute = true })) { } } catch (System.ComponentModel.Win32Exception) { throw new Aviso(falha); }
    }

    [STAThread]
    static void Main(string[] a) { Parte.Roda("resultados", 6, a, delegate(Parte p) { return new AppResultados(p); }); }
}
