// AMS2 Hub: reúne numa janela só o servidor dedicado e os apps (Resultados, Expulsar por voz, Incidentes, monitores).
// Cada app é um programa próprio, na pasta partes. O hub abre, liga junto e repassa os pedidos da tela.
// Fechar ou trocar o hub não mexe no servidor dedicado nem nos apps. Só atende este PC (localhost).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: AssemblyTitle("AMS2 Hub")]
[assembly: AssemblyProduct("AMS2 Hub")]
[assembly: AssemblyVersion("2.0.0.0")]

class Junto { public bool voz = true, monitor = true, rede = true; }

class Hub : ApplicationContext
{
    readonly string raiz, chave, url, arqJunto; readonly int porta; readonly byte[] icone; readonly Control sync = new Control();
    readonly HttpListener http = new HttpListener(); readonly NotifyIcon bandeja; readonly System.Windows.Forms.Timer relogio;
    readonly Dedicado dedicado; readonly Configuracao config; readonly Dictionary<string, Filho> apps = new Dictionary<string, Filho>(); readonly object travaServ = new object(), travaItens = new object();
    Junto junto = new Junto(); volatile string erroItens = "", situacao = "desligado"; DateTime visita; volatile bool saindo;

    public Hub(string pastaDoHub, int portaDoHub, string pastaServidor, string exeServidor, string[] a)
    {
        raiz = pastaDoHub; porta = portaDoHub; url = "http://localhost:" + porta + "/"; IntPtr alca = sync.Handle; arqJunto = Path.Combine(raiz, "hub.json"); chave = Comum.Chave(porta); ServicePointManager.DefaultConnectionLimit = 50;
        try { if (File.Exists(arqJunto)) junto = new JavaScriptSerializer().Deserialize<Junto>(File.ReadAllText(arqJunto)) ?? junto; } catch (Exception) { }
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("icone.ico")) { MemoryStream m = new MemoryStream(); s.CopyTo(m); icone = m.ToArray(); }

        // Os apps recebem as mesmas opções do hub.
        string args = string.Join(" ", new[] { "--pasta", raiz.TrimEnd('\\'), "--porta", porta.ToString(), "--servidor", pastaServidor.TrimEnd('\\'), "--exe-servidor", exeServidor }.Select(x => x.Contains(" ") ? "\"" + x + "\"" : x));
        string partes = Comum.Arg(a, "--partes") ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "partes");
        Poe("voz", "O Expulsar por voz", "Voz", 2, partes, args); Poe("monitor", "O Monitor do servidor", "MonitorServidor", 3, partes, args); Poe("rede", "O Monitor de rede", "MonitorRede", 4, partes, args); Poe("incidentes", "O app Incidentes", "Incidentes", 5, partes, args); Poe("resultados", "O app Resultados", "Resultados", 6, partes, args);
        dedicado = new Dedicado(pastaServidor, exeServidor, Path.Combine(raiz, @"dados\registros")); dedicado.Fechou = delegate { NoFundo(Desligou); }; if (a.Contains("--continua")) dedicado.Tick(); dedicado.Achou = delegate { NoFundo(LigaJunto); }; // --continua: o hub foi trocado, e o que estava desligado fica desligado

        config = new Configuracao(pastaServidor, raiz, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "web"));

        ContextMenuStrip menu = new ContextMenuStrip(); menu.Items.Add("Abrir AMS2 Hub", null, delegate { Abre(); }); menu.Items.Add(new ToolStripSeparator()); menu.Items.Add("Sair", null, delegate { Sai(); });
        bandeja = new NotifyIcon(); bandeja.Icon = new Icon(new MemoryStream(icone), 16, 16); bandeja.Text = "AMS2 Hub"; bandeja.ContextMenuStrip = menu; bandeja.Visible = true; bandeja.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) Abre(); };
        relogio = new System.Windows.Forms.Timer(); relogio.Interval = 1000; relogio.Tick += delegate { string t = "AMS2 Hub: servidor " + situacao; if (bandeja.Text != t) bandeja.Text = t; }; relogio.Start();

        // Quem já estava ouvindo ou gravando antes de o hub abrir continua como está.
        foreach (Filho f in apps.Values) f.Olha(true);
        http.Prefixes.Add(url); http.Start(); Thread o = new Thread(Ouve); o.IsBackground = true; o.Start();
        Thread b = new Thread(Bate); b.IsBackground = true; b.Start(); NoFundo(delegate { Acorda("incidentes"); Acorda("resultados"); });
    }
    void Poe(string nome, string rotulo, string exe, int desvio, string partes, string args) { apps[nome] = new Filho(nome, rotulo, Path.Combine(partes, "AMS2Hub-" + exe + ".exe"), porta, desvio, args, chave); }
    void Acorda(string k) { try { apps[k].Garante(); } catch (Exception) { } }
    static void NoFundo(Action a) { ThreadPool.QueueUserWorkItem(delegate { a(); }); }

    // ------------------------------------------------------------------ o que roda sozinho
    void Bate()
    {
        for (int n = 0; !saindo; n++)
        {
            Thread.Sleep(1000); if (saindo) return;
            try
            {
                lock (travaServ) { dedicado.Tick(); string e = dedicado.Estado; situacao = e == "on" ? "ligado" : e == "ini" ? "iniciando" : e == "parando" ? "parando" : "desligado"; }
                bool perto = (DateTime.UtcNow - visita).TotalSeconds < 5; foreach (Filho f in apps.Values) if (!saindo) f.Olha(perto || n % 5 == 0);
            }
            catch (Exception) { }
        }
    }

    IEnumerable<string> Marcados() { if (junto.monitor) yield return "monitor"; if (junto.rede) yield return "rede"; if (junto.voz) yield return "voz"; }
    void LigaJunto()
    {
        lock (travaItens)
        {
            erroItens = ""; Acorda("incidentes"); Acorda("resultados"); List<string> erros = new List<string>(); // abertos, eles guardam as sessões e as corridas enquanto o servidor grava
            foreach (string k in Marcados().ToList()) { if (dedicado.Estado == "off") return; try { apps[k].Muda(true); } catch (Exception x) { erros.Add(x.Message); } }
            if (erros.Count > 0) erroItens = "O servidor está ligado, mas nem tudo ligou junto. " + string.Join(" ", erros);
        }
    }
    void Desligou() { lock (travaItens) { erroItens = ""; foreach (string k in Marcados().ToList()) try { apps[k].Muda(false); } catch (Exception) { } } }

    // ------------------------------------------------------------------ janela e saída
    delegate bool Olhada(IntPtr h, IntPtr p);
    [DllImport("user32.dll")] static extern bool EnumWindows(Olhada f, IntPtr p);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int c);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    static IntPtr Janela()
    {
        IntPtr r = IntPtr.Zero;
        EnumWindows(delegate(IntPtr h, IntPtr p) { if (!IsWindowVisible(h)) return true; StringBuilder s = new StringBuilder(64), c = new StringBuilder(64); GetWindowText(h, s, 64); if (s.ToString() != "AMS2 Hub") return true; GetClassName(h, c, 64); if (!c.ToString().StartsWith("Chrome_WidgetWin")) return true; r = h; return false; }, IntPtr.Zero);
        return r;
    }
    public void Abre() { AbreTela(url); }
    public static void AbreTela(string url)
    {
        IntPtr h = Janela(); if (h != IntPtr.Zero) { if (IsIconic(h)) ShowWindow(h, 9); SetForegroundWindow(h); return; }
        Dedicado.Normal(delegate
        {
            foreach (Environment.SpecialFolder f in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles }) { string e = Path.Combine(Environment.GetFolderPath(f), @"Microsoft\Edge\Application\msedge.exe"); if (File.Exists(e)) { Process.Start(e, "--app=" + url + " --window-size=1320,940"); return; } }
            Process.Start(url);
        });
    }

    /// <summary>Sair pelo ícone fecha também os apps. O servidor dedicado continua.</summary>
    void Sai()
    {
        if (dedicado.Estado != "off" && MessageBox.Show("O servidor está ligado e vai continuar ligado. A voz e os monitores vão parar.", "Sair do AMS2 Hub", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return;
        saindo = true; bandeja.Visible = false; Thread[] ts = apps.Values.Select(f => { Thread t = new Thread(f.Fecha); t.Start(); return t; }).ToArray(); foreach (Thread t in ts) t.Join(6000); Encerra();
    }
    void Encerra() { saindo = true; relogio.Stop(); bandeja.Visible = false; try { http.Stop(); } catch (Exception) { } ExitThread(); }

    // ------------------------------------------------------------------ pedidos da tela
    void Ouve() { while (http.IsListening) { HttpListenerContext c; try { c = http.GetContext(); } catch (Exception) { return; } ThreadPool.QueueUserWorkItem(delegate { Atende(c); }); } }

    /// <summary>Monta a página com as telas da pasta web. Cada app tem o próprio arquivo: um erro numa tela não para as outras.</summary>
    string Pagina()
    {
        string web = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "web"), t = File.ReadAllText(Path.Combine(web, "hub.html"), Encoding.UTF8), telas = "", scripts = "";
        foreach (string k in new[] { "configuracao", "resultados", "voz", "incidentes", "monitor", "rede" })
        {
            string a = Path.Combine(web, k + ".html"); if (!File.Exists(a)) continue; string f = File.ReadAllText(a, Encoding.UTF8); int i = f.IndexOf("<script>", StringComparison.Ordinal);
            telas += i < 0 ? f : f.Substring(0, i); if (i >= 0) scripts += f.Substring(i);
        }
        string res = Path.Combine(web, "resultados.js"); if (File.Exists(res)) scripts = scripts.Replace("/*resultados.js*/", File.ReadAllText(res, Encoding.UTF8)); // o mesmo código vai para a página da rede e do site
        foreach (string j in new[] { "campos.json", "listas.json" }) { string a = Path.Combine(web, j); if (File.Exists(a)) scripts = scripts.Replace("/*" + j + "*/null", File.ReadAllText(a, Encoding.UTF8)); }
        return t.Replace("<!--telas-->", telas).Replace("<!--scripts-->", scripts).Replace("%CHAVE%", chave).Replace("%VERSAO%", Versao());
    }
    /// <summary>Muda quando uma tela é trocada, para a janela aberta oferecer o recarregar.</summary>
    string Versao()
    {
        string b = AppDomain.CurrentDomain.BaseDirectory; long n = 0;
        foreach (string a in Directory.GetFiles(Path.Combine(b, "web")).Where(x => x.EndsWith(".html") || x.EndsWith(".js") || x.EndsWith(".json"))) n = Math.Max(n, File.GetLastWriteTimeUtc(a).Ticks);
        return n.ToString();
    }

    void Atende(HttpListenerContext c)
    {
        try
        {
            string p = c.Request.Url.AbsolutePath; if ((c.Request.Headers["Host"] ?? "") != "localhost:" + porta) { Comum.Json(c, 403, new { erro = "Endereço recusado." }); return; }
            if (p == "/") { Comum.Envia(c, 200, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(Pagina())); return; }
            if (p == "/favicon.ico") { Comum.Envia(c, 200, "image/x-icon", icone); return; }
            if (c.Request.Headers["X-Hub"] != chave) { Comum.Json(c, 403, new { erro = "Recarregue a tela do AMS2 Hub." }); return; }
            int i = p.IndexOf('/', 1); Filho f; if (i > 0 && apps.TryGetValue(p.Substring(1, i - 1), out f)) { f.Repassa(c, c.Request.Url.PathAndQuery.Substring(i)); return; }
            if (!p.StartsWith("/hub/")) { Comum.Json(c, 404, new { erro = "Não encontrado." }); return; }
            Comum.Json(c, 200, c.Request.HttpMethod == "POST" ? Faz(p.Substring(5), Comum.Corpo(c)) : Mostra(p.Substring(5)));
        }
        catch (Exception x) { Comum.Json(c, 400, new { erro = x is Aviso ? x.Message : x is UnauthorizedAccessException ? "O Windows não deixou gravar na pasta do servidor. Nada foi mudado." : "Não deu certo: " + x.Message }); }
    }

    object Mostra(string p)
    {
        if (p == "estado") return Estado();
        if (p == "senha") return new { senha = dedicado.Instalado ? dedicado.Senha() : "" };
        if (p == "registro") return new { texto = dedicado.LeRegistro() };
        if (p == "config") return config.Tela();
        throw new Aviso("Não encontrado.");
    }

    /// <summary>Os Resultados preparam o addon deles ao ativar (menos sessões no arquivo do servidor). Ligado pela aba Addons, vale o mesmo.</summary>
    object SalvaConfig(Dictionary<string, object> d)
    {
        bool antes = config.Ligado("sms_stats"); Dictionary<string, object> r = config.Grava(d);
        if (!antes && config.Ligado("sms_stats")) try { apps["resultados"].Garante(); apps["resultados"].Pede("/ativar", "{\"on\":true}", 30000); } catch (Exception x) { r["aviso"] = "Os Resultados não prepararam a gravação: " + x.Message; }
        return r;
    }

    object Faz(string p, Dictionary<string, object> d)
    {
        if (p == "ligar") { lock (travaServ) dedicado.Liga(Comum.S(d, "senha")); NoFundo(LigaJunto); }
        else if (p == "parar") { lock (travaServ) dedicado.Para(); }
        else if (p == "junto")
        {
            string k = Comum.S(d, "item"); bool on = Comum.B(d, "on"); if (k == "voz") junto.voz = on; else if (k == "monitor") junto.monitor = on; else if (k == "rede") junto.rede = on;
            File.WriteAllText(arqJunto, new JavaScriptSerializer().Serialize(junto));
        }
        else if (p == "item") { Filho f; if (!apps.TryGetValue(Comum.S(d, "item") ?? "", out f)) throw new Aviso("Não encontrado."); f.Muda(Comum.B(d, "on")); erroItens = ""; }
        else if (p == "config-salvar") return SalvaConfig(d);
        else if (p == "config-comparar") return config.Compara(Comum.S(d, "id"));
        else if (p == "config-voltar") return config.Volta(Comum.S(d, "id"));
        else if (p == "config-senha") return new { senha = config.SenhaApi(Comum.S(d, "usuario")) };
        else if (p == "fechar") NoFundo(delegate { Thread.Sleep(300); sync.Invoke((Action)Encerra); }); // só o hub, para trocar de versão
        else throw new Aviso("Não encontrado.");
        return Comum.Ok;
    }

    object Item(string k)
    {
        Filho f = apps[k]; Dictionary<string, object> u = f.Ultimo; string desligado = k == "voz" ? "Desligada" : Filho.Sozinho(k) ? "Abrindo" : "Desligado";
        if (f.Ligado && !f.Vivo && !Filho.Sozinho(k)) return new { on = true, texto = "Reabrindo", erro = "" };
        return new { on = f.Ligado, texto = Comum.S(u, "texto") ?? desligado, erro = f.Erro.Length > 0 ? f.Erro : Comum.S(u, "erro") ?? "" };
    }
    object Estado()
    {
        visita = DateTime.UtcNow;
        bool on = dedicado.Estado == "on";
        return new
        {
            versao = Versao(),
            servidor = new { estado = dedicado.Estado, erro = dedicado.Erro.Length > 0 ? dedicado.Erro : dedicado.Instalado ? "" : "Não achei o servidor dedicado neste PC.", instalado = dedicado.Instalado, nome = Cfg("name"), segundos = on ? (int)(DateTime.Now - dedicado.Desde).TotalSeconds : 0, pilotos = on ? dedicado.Pilotos() : -1, vagas = Cfg("maxPlayerCount"), reiniciar = on && config.FaltaReiniciar(dedicado.Desde), config = dedicado.Instalado ? File.GetLastWriteTimeUtc(Path.Combine(dedicado.Pasta, "server.cfg")).Ticks.ToString() : "" },
            junto = junto, erroItens = erroItens,
            itens = new { voz = Item("voz"), monitor = Item("monitor"), rede = Item("rede"), incidentes = Item("incidentes"), resultados = Item("resultados") }
        };
    }
    readonly Dictionary<string, string> lido = new Dictionary<string, string>(); DateTime dataCfg;
    string Cfg(string k)
    {
        lock (lido) { DateTime d = File.GetLastWriteTime(Path.Combine(dedicado.Pasta, "server.cfg")); if (d != dataCfg) { dataCfg = d; lido.Clear(); } string v; if (!lido.TryGetValue(k, out v)) lido[k] = v = dedicado.Instalado ? Comum.Campo(dedicado.Pasta, k) : ""; return v; }
    }
}

static class Principal
{
    /// <summary>Opções para teste: --pasta, --porta, --servidor (pasta), --exe-servidor (nome, sem .exe), --partes, --sem-janela, --continua.</summary>
    [STAThread]
    static void Main(string[] a)
    {
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        string raiz = Comum.Arg(a, "--pasta") ?? AppDomain.CurrentDomain.BaseDirectory; int porta = int.Parse(Comum.Arg(a, "--porta") ?? "8793"); bool meu; Comum.AnotaErros(raiz, "hub");
        try
        {
            using (Mutex m = new Mutex(true, "AMS2Hub-" + porta, out meu))
            {
                if (!meu) { if (!a.Contains("--sem-janela")) Hub.AbreTela("http://localhost:" + porta + "/"); return; }
                try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception) { }
                Hub h = new Hub(raiz, porta, Comum.Arg(a, "--servidor") ?? @"C:\Program Files (x86)\Steam\steamapps\common\Automobilista 2 - Dedicated Server", Comum.Arg(a, "--exe-servidor") ?? "DedicatedServerCmd", a);
                if (!a.Contains("--sem-janela")) h.Abre();
                Application.Run(h);
            }
        }
        catch (Exception x) { MessageBox.Show(x is Aviso ? x.Message : "O AMS2 Hub não abriu: " + x.Message, "AMS2 Hub", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }
}
